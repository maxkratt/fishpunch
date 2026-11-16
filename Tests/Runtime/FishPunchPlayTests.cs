using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using FishNet.Transporting;
using NUnit.Framework;
using Steamworks;
using UnityEngine;
using UnityEngine.TestTools;

namespace FishNet.Transporting.FishPunch.Tests
{
    /// <summary>
    /// Play mode coverage of <see cref="FishPunchTransport"/> on a running Steam, driven directly rather than through a NetworkManager.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cases cover:
    /// </para>
    /// <list type="bullet">
    /// <item><description>A host's own client, and the host kicking it.</description></item>
    /// <item><description>A remote client joining by either address family.</description></item>
    /// <item><description>A kick that sends a final message first.</description></item>
    /// <item><description>A client that leaves and joins again, and two clients where one leaves.</description></item>
    /// <item><description>Messages at each channel's MTU.</description></item>
    /// <item><description>Reliable and unreliable messages sent both ways, each arriving on its channel and the reliable ones in order.</description></item>
    /// </list>
    /// <para>
    /// FishNet keeps one NetworkManager per process, so each peer here is a bare transport, pumped every frame in the order a NetworkManager
    /// would pump it. Every log is routed to Unity's console, since no NetworkManager is set.
    /// </para>
    /// <para>
    /// The cases are skipped unless the Steam client is running, since there is no mock of Steam. Every peer runs in this process on one
    /// account. A remote client therefore dials the server by <see cref="FishPunchAddressing.IpAddress"/> on the loopback, because a client
    /// targeting its own SteamID would be read as joining its own server.
    /// </para>
    /// <para>
    /// Steam is initialized when nothing else has, with its callbacks pumped by every wait. It is never shut down, because
    /// that <c>SteamAPI_Shutdown</c> a frame after a case closed its sockets can deadlock inside steamclient64. The editor's exit releases it.
    /// </para>
    /// </remarks>
    public class FishPunchPlayTests
    {
        /// <summary>
        /// The longest any wait runs before it gives up, in seconds.
        /// </summary>
        private const float MaximumWaitSeconds = 15f;
        /// <summary>
        /// The Steam application the tests run as, Spacewar.
        /// </summary>
        private const uint AppId = 480;
        /// <summary>
        /// How many reliable and how many unreliable messages the channel case sends in each direction.
        /// </summary>
        private const int SequencedMessageCount = 500;
        /// <summary>
        /// How many sequenced messages go out each frame, so the unreliable ones stay well under Steam's send rate.
        /// </summary>
        private const int SequencedMessagesPerFrame = 50;
        /// <summary>
        /// The first byte of a sequenced message's payload, so it can be told apart from other traffic.
        /// </summary>
        private const byte SequencedMarker = 0x5A;
        /// <summary>
        /// The first byte of the farewell a server sends before it kicks a client.
        /// </summary>
        private const byte FarewellMarker = 0xFA;
        /// <summary>
        /// The first byte of a bulk piece's payload.
        /// </summary>
        private const byte BulkMarker = 0xB0;
        /// <summary>
        /// The first byte of a tick's payload.
        /// </summary>
        private const byte TickMarker = 0x71;
        /// <summary>
        /// The size of the world state the bulk case sends, in bytes: four times the default send buffer, so the send queue has to hold most
        /// of it back.
        /// </summary>
        private const int BulkBytes = 8 * 1024 * 1024;
        /// <summary>
        /// The longest the bulk case waits for its world state, in seconds.
        /// </summary>
        private const float BulkWaitSeconds = 45f;

        /// <summary>
        /// Every peer the case created, destroyed at teardown.
        /// </summary>
        private readonly List<TestPeer> _peers = new();

        /// <summary>
        /// Skips the case unless Steam is running, and initializes Steam unless something already has.
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            Assume.That(FishPunchTransport.IsFacepunchInstalled, "FishPunch.Steam is not registered.");

            if (SteamClient.IsValid)
                return;

            try
            {
                SteamClient.Init(AppId, asyncCallbacks: false);
            }
            catch (Exception exception)
            {
                Assert.Ignore($"Steam would not initialize, and must be running: [{exception.Message}].");
            }
        }

        /// <summary>
        /// Stops and destroys every peer the case created, and leaves Steam running.
        /// </summary>
        /// <returns>The coroutine driving the teardown.</returns>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (TestPeer peer in _peers)
                peer.Destroy();

            _peers.Clear();

            // Lets Steam send the closes while it can.
            yield return null;
            SteamClient.RunCallbacks();
        }

        /// <summary>
        /// A host's own client joins its server in process, through the loopback rather than Steam.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_OwnClient_JoinsThroughTheLoopback()
        {
            TestPeer host = NewPeer("FishPunchHost");

            yield return StartHost(host);

            int ownClientId = host.LastStartedRemoteId;
            Assert.IsTrue(host.Transport.IsLocalTransport(ownClientId), "The server does not report the host's client as local.");
            Assert.IsTrue(host.Transport.TryGetSteamId(ownClientId, out ulong steamId), "The server does not know its own client's SteamID.");
            Assert.AreEqual(SteamClient.SteamId.Value, steamId, "The host's client was not given the account's SteamID.");
            Assert.AreEqual(SteamClient.SteamId.Value.ToString(), host.Transport.GetConnectionAddress(ownClientId), "The host's client reports the wrong address.");
            Assert.IsTrue(host.Transport.TryGetConnectionId(SteamClient.SteamId.Value, out int foundId), "The server cannot find its own client by SteamID.");
            Assert.AreEqual(ownClientId, foundId, "Finding the host's client by SteamID gave the wrong connection id.");
            Assert.That(host.ClientStateIndexOf(LocalConnectionState.Started), Is.LessThan(host.RemoteStartedIndex), "The server admitted its own client before FishNet saw the client start.");
        }

        /// <summary>
        /// A host that kicks its own client after a final message delivers the message first, keeps its server running, and admits its
        /// client again when it rejoins.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_KicksOwnClientAfterAMessage_ClientReceivesItAndRejoins()
        {
            TestPeer host = NewPeer("FishPunchHost");

            yield return StartHost(host);

            int ownClientId = host.LastStartedRemoteId;
            host.Transport.SendToClient((byte)Channel.Reliable, new ArraySegment<byte>(new[] { FarewellMarker }), ownClientId);
            Assert.IsTrue(host.Transport.StopConnection(ownClientId, false), "The server refused to kick its own client.");

            yield return WaitUntil(() => host.Transport.GetConnectionState(false) == LocalConnectionState.Stopped && !host.ConnectedIds.Contains(ownClientId));

            Assert.AreEqual(LocalConnectionState.Stopped, host.Transport.GetConnectionState(false), "The kicked own client never stopped.");
            Assert.IsFalse(host.ConnectedIds.Contains(ownClientId), "The server never reported its own client as gone.");
            Assert.IsTrue(host.ClientReceived.Exists(message => message.Bytes.Length == 1 && message.Bytes[0] == FarewellMarker), "The message sent before the kick never reached the host's own client.");
            Assert.AreEqual(LocalConnectionState.Started, host.Transport.GetConnectionState(true), "The server stopped when it kicked its own client.");

            Assert.IsTrue(host.Transport.StartConnection(false), "The host's client would not start again.");

            yield return WaitUntil(() => host.Transport.GetConnectionState(false) == LocalConnectionState.Started && host.ConnectedIds.Count == 1);

            Assert.AreEqual(LocalConnectionState.Started, host.Transport.GetConnectionState(false), "The host's client never started again.");
            Assert.AreEqual(1, host.ConnectedIds.Count, "The server did not admit its own client again.");
            Assert.IsTrue(host.Transport.IsLocalTransport(host.LastStartedRemoteId), "The rejoined client is not reported as local.");
        }

        /// <summary>
        /// A host that stops its server stops its own client with it.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_StopsItsServer_OwnClientStopsToo()
        {
            TestPeer host = NewPeer("FishPunchHost");

            yield return StartHost(host);

            Assert.IsTrue(host.Transport.StopConnection(true), "The server would not stop.");

            yield return WaitUntil(() => host.Transport.GetConnectionState(false) == LocalConnectionState.Stopped);

            Assert.AreEqual(LocalConnectionState.Stopped, host.Transport.GetConnectionState(true), "The server did not stop.");
            Assert.AreEqual(LocalConnectionState.Stopped, host.Transport.GetConnectionState(false), "The host's client outlived its server.");
        }

        /// <summary>
        /// A client in another transport joins the server through Steam and is admitted under the account's SteamID.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator RemoteClient_JoinsByAddress_IsAdmittedUnderItsSteamId()
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");

            yield return StartServerAndRemoteClient(server, client);

            int clientId = server.LastStartedRemoteId;
            Assert.IsFalse(server.Transport.IsLocalTransport(clientId), "The server reports a remote client as local.");
            Assert.IsTrue(server.Transport.TryGetSteamId(clientId, out ulong steamId), "The server does not know its client's SteamID.");
            Assert.AreEqual(SteamClient.SteamId.Value, steamId, "The remote client was not admitted under the account's SteamID.");
            Assert.AreEqual(SteamClient.SteamId.Value.ToString(), server.Transport.GetConnectionAddress(clientId), "The remote client reports the wrong address.");
            Assert.IsTrue(server.Transport.TryGetConnectionId(SteamClient.SteamId.Value, out int foundId), "The server cannot find its client by SteamID.");
            Assert.AreEqual(clientId, foundId, "Finding the remote client by SteamID gave the wrong connection id.");
            Assert.IsFalse(server.Transport.TryGetConnectionId(SteamClient.SteamId.Value + 1, out _), "The server found a client under a SteamID nobody joined as.");
        }

        /// <summary>
        /// A client joins by IPv6, both to a server bound to the IPv6 loopback and to one listening on every interface, and by IPv4 to the
        /// latter, so one server serves both families.
        /// </summary>
        /// <param name="addressPair">The server's bind address, then the host the client dials.</param>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator RemoteClient_JoinsByEitherAddressFamily_IsAdmitted([ValueSource(nameof(GetAddressPairs))] string[] addressPair)
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");

            yield return StartServerAndRemoteClient(server, client, addressPair[0], addressPair[1]);

            Assert.AreEqual(1, server.ConnectedIds.Count, $"The client dialling [{addressPair[1]}] was not admitted by a server bound to [{addressPair[0]}].");
        }

        /// <summary>
        /// A client kicked after a final reliable message receives it before its link drops, as FishNet's kick with a reason relies on.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator RemoteClient_KickedAfterAMessage_ReceivesItBeforeTheDrop()
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");

            yield return StartServerAndRemoteClient(server, client);

            int clientId = server.LastStartedRemoteId;
            server.Transport.SendToClient((byte)Channel.Reliable, new ArraySegment<byte>(new[] { FarewellMarker }), clientId);
            Assert.IsTrue(server.Transport.StopConnection(clientId, false), "The server refused to kick its client.");

            yield return WaitUntil(() => client.Transport.GetConnectionState(false) == LocalConnectionState.Stopped);

            Assert.AreEqual(LocalConnectionState.Stopped, client.Transport.GetConnectionState(false), "The kicked client's link never dropped.");
            Assert.IsTrue(client.ClientReceived.Exists(message => message.Bytes.Length == 1 && message.Bytes[0] == FarewellMarker), "The message sent before the kick never arrived.");
            Assert.IsFalse(server.ConnectedIds.Contains(clientId), "The server still holds the client it kicked.");
            Assert.AreEqual(LocalConnectionState.Started, server.Transport.GetConnectionState(true), "The server stopped when it kicked a client.");
        }

        /// <summary>
        /// A client that disconnects is reported gone by the server, and is admitted again when it rejoins.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator RemoteClient_DisconnectsAndRejoins_IsAdmittedAgain()
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");

            yield return StartServerAndRemoteClient(server, client);

            int firstId = server.LastStartedRemoteId;
            Assert.IsTrue(client.Transport.StopConnection(false), "The client would not stop.");

            yield return WaitUntil(() => !server.ConnectedIds.Contains(firstId));

            Assert.IsFalse(server.ConnectedIds.Contains(firstId), "The server never reported the client as gone.");
            Assert.AreEqual(LocalConnectionState.Stopped, client.Transport.GetConnectionState(false), "The client did not stop.");

            Assert.IsTrue(client.Transport.StartConnection(false), "The client would not start again.");

            yield return WaitUntil(() => client.Transport.GetConnectionState(false) == LocalConnectionState.Started && server.ConnectedIds.Count == 1);

            Assert.AreEqual(LocalConnectionState.Started, client.Transport.GetConnectionState(false), "The client never connected again.");
            Assert.AreEqual(1, server.ConnectedIds.Count, "The server did not admit the client again.");
            Assert.AreNotEqual(firstId, server.LastStartedRemoteId, "The rejoined client was given the id of the one that just left, which FishNet may still hold.");
        }

        /// <summary>
        /// Two clients both reach the server, and the one that stays keeps its link and its messages when the other leaves.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator TwoClients_OneLeaves_TheOtherKeepsItsLink([Values(false, true)] bool isPerConnectionReceive)
        {
            TestPeer server = NewPeer("FishPunchServer");
            server.Transport.PerConnectionReceive = isPerConnectionReceive;
            TestPeer firstClient = NewPeer("FishPunchFirstClient");
            TestPeer secondClient = NewPeer("FishPunchSecondClient");

            yield return StartServerAndRemoteClient(server, firstClient);

            int firstId = server.LastStartedRemoteId;
            secondClient.Transport.Addressing = FishPunchAddressing.IpAddress;
            secondClient.Transport.RemoteAddress = firstClient.Transport.RemoteAddress;
            Assert.IsTrue(secondClient.Transport.StartConnection(false), "The second client would not start.");

            yield return WaitUntil(() => secondClient.Transport.GetConnectionState(false) == LocalConnectionState.Started && server.ConnectedIds.Count == 2);

            Assert.AreEqual(2, server.ConnectedIds.Count, "The server did not admit both clients.");

            int secondId = server.LastStartedRemoteId;
            Assert.IsTrue(secondClient.Transport.StopConnection(false), "The second client would not stop.");

            yield return WaitUntil(() => !server.ConnectedIds.Contains(secondId));

            Assert.IsFalse(server.ConnectedIds.Contains(secondId), "The server never reported the second client as gone.");
            Assert.IsTrue(server.ConnectedIds.Contains(firstId), "The server dropped the first client when the second left.");

            firstClient.Transport.SendToServer((byte)Channel.Reliable, new ArraySegment<byte>(new byte[] { 1, 2, 3 }));

            yield return WaitUntil(() => server.ServerReceived.Exists(message => message.ConnectionId == firstId && message.Bytes.Length == 3));

            Assert.IsTrue(server.ServerReceived.Exists(message => message.ConnectionId == firstId && message.Bytes.Length == 3), "The first client's message stopped arriving after the second client left.");
            Assert.AreEqual(LocalConnectionState.Started, firstClient.Transport.GetConnectionState(false), "The first client's link dropped when the second client left.");
        }

        /// <summary>
        /// A message exactly at each channel's MTU arrives whole in both directions, so FishNet's splitting never needs to go smaller.
        /// </summary>
        /// <param name="isHostOwnClient">Whether the client is the host's own, joined through the loopback, rather than a remote one.</param>
        /// <param name="channel">The channel sent on.</param>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator MessageAtTheMtu_SentBothWays_ArrivesWhole([Values(false, true)] bool isHostOwnClient, [Values(Channel.Reliable, Channel.Unreliable)] Channel channel)
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = server;

            if (isHostOwnClient)
            {
                yield return StartHost(server);
            }
            else
            {
                client = NewPeer("FishPunchClient");

                yield return StartServerAndRemoteClient(server, client);
            }

            int clientId = server.LastStartedRemoteId;
            int mtu = server.Transport.GetMTU((byte)channel);
            byte[] payload = new byte[mtu];

            for (int i = 0; i < payload.Length; i++)
                payload[i] = (byte)(i * 31 + 7);

            server.Transport.SendToClient((byte)channel, new ArraySegment<byte>(payload), clientId);
            client.Transport.SendToServer((byte)channel, new ArraySegment<byte>(payload));

            yield return WaitUntil(() => client.ClientReceived.Exists(message => message.Bytes.Length == mtu) && server.ServerReceived.Exists(message => message.Bytes.Length == mtu));

            TestMessage toClient = client.ClientReceived.Find(message => message.Bytes.Length == mtu);
            TestMessage toServer = server.ServerReceived.Find(message => message.Bytes.Length == mtu);

            Assert.IsNotNull(toClient.Bytes, $"The server's {channel} message at the MTU of [{mtu}] bytes never reached the client.");
            Assert.IsNotNull(toServer.Bytes, $"The client's {channel} message at the MTU of [{mtu}] bytes never reached the server.");
            CollectionAssert.AreEqual(payload, toClient.Bytes, "The message to the client arrived changed.");
            CollectionAssert.AreEqual(payload, toServer.Bytes, "The message to the server arrived changed.");
            Assert.AreEqual(channel, toClient.Channel, "The message to the client arrived on the wrong channel.");
            Assert.AreEqual(channel, toServer.Channel, "The message to the server arrived on the wrong channel.");
        }

        /// <summary>
        /// Reliable and unreliable messages sent both ways arrive on the channel they were sent on, the reliable ones all in the order sent and
        /// the unreliable ones each once, for both a remote client and the host's own.
        /// </summary>
        /// <param name="isHostOwnClient">Whether the client is the host's own, joined through the loopback, rather than a remote one.</param>
        /// <returns>The coroutine driving the case.</returns>
        /// <remarks>Every unreliable message is expected to arrive, which holds on the loopback the case runs on, not on a real network.</remarks>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Channels_SentBothWays_EachArrivesOnItsChannelAndReliableInOrder([Values(false, true)] bool isHostOwnClient, [Values(false, true)] bool isPerConnectionReceive)
        {
            TestPeer server = NewPeer("FishPunchServer");
            server.Transport.PerConnectionReceive = isPerConnectionReceive;
            TestPeer client = server;

            if (isHostOwnClient)
            {
                yield return StartHost(server);
            }
            else
            {
                client = NewPeer("FishPunchClient");

                yield return StartServerAndRemoteClient(server, client);
            }

            int clientId = server.LastStartedRemoteId;

            for (int sent = 0; sent < SequencedMessageCount; sent += SequencedMessagesPerFrame)
            {
                for (int index = sent; index < sent + SequencedMessagesPerFrame && index < SequencedMessageCount; index++)
                {
                    foreach (Channel channel in new[] { Channel.Reliable, Channel.Unreliable })
                    {
                        server.Transport.SendToClient((byte)channel, NewSequencedMessage(index, channel), clientId);
                        client.Transport.SendToServer((byte)channel, NewSequencedMessage(index, channel));
                    }
                }

                yield return PumpFrame();
            }

            yield return WaitUntil(() => CountSequenced(server.ServerReceived) == 2 * SequencedMessageCount && CountSequenced(client.ClientReceived) == 2 * SequencedMessageCount);

            AssertSequencedDelivery(server.ServerReceived, "client to server");
            AssertSequencedDelivery(client.ClientReceived, "server to client");
        }

        /// <summary>
        /// A world state far larger than Steam's send buffer, sent in one frame as FishNet would split it, arrives whole and in order while
        /// unreliable ticks keep flowing both ways, and Steam refuses nothing.
        /// </summary>
        /// <param name="isPerConnectionReceive">Whether the server receives each client through its own call.</param>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator BulkWorldState_SentInOneFrame_ArrivesWholeWhileTicksFlow([Values(false, true)] bool isPerConnectionReceive)
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");
            server.Transport.PerConnectionReceive = isPerConnectionReceive;

            yield return StartServerAndRemoteClient(server, client);

            int clientId = server.LastStartedRemoteId;
            int pieceBytes = server.Transport.GetMTU((byte)Channel.Reliable);
            int pieceCount = (BulkBytes + pieceBytes - 1) / pieceBytes;

            for (int index = 0; index < pieceCount; index++)
            {
                byte[] piece = new byte[pieceBytes];
                piece[0] = BulkMarker;
                BitConverter.TryWriteBytes(new Span<byte>(piece, 1, 4), index);
                server.Transport.SendToClient((byte)Channel.Reliable, new ArraySegment<byte>(piece), clientId);
            }

            Assert.IsTrue(server.Transport.TryGetLinkStatus(clientId, out SteamLinkStatus queuedStatus), "The server could not read its client's link status.");
            Assert.That(queuedStatus.QueuedReliableBytes, Is.GreaterThan(0), "The whole world state went to Steam at once, past its send buffer.");

            int ticksSent = 0;
            int ticksReceivedDuringBulk = 0;
            float deadlineSeconds = Time.realtimeSinceStartup + BulkWaitSeconds;

            while (CountBulk(client.ClientReceived) < pieceCount && Time.realtimeSinceStartup < deadlineSeconds)
            {
                byte[] tick = { TickMarker, (byte)ticksSent };
                server.Transport.SendToClient((byte)Channel.Unreliable, new ArraySegment<byte>(tick), clientId);
                client.Transport.SendToServer((byte)Channel.Unreliable, new ArraySegment<byte>(tick));
                ticksSent++;

                yield return PumpFrame();

                if (CountBulk(client.ClientReceived) < pieceCount)
                    ticksReceivedDuringBulk = client.ClientReceived.FindAll(message => message.Bytes.Length == 2 && message.Bytes[0] == TickMarker).Count;
            }

            List<TestMessage> pieces = client.ClientReceived.FindAll(IsBulk);
            Assert.AreEqual(pieceCount, pieces.Count, $"Only [{pieces.Count}] of [{pieceCount}] world state pieces arrived within {BulkWaitSeconds} s.");

            for (int i = 0; i < pieces.Count; i++)
                Assert.AreEqual(i, BitConverter.ToInt32(pieces[i].Bytes, 1), $"The world state piece at position [{i}] arrived out of order.");

            Assert.That(ticksReceivedDuringBulk, Is.GreaterThan(0), "No unreliable tick reached the client while the world state was in flight.");
            Assert.AreEqual(0, server.Transport.RefusedReliableSendCount, "Steam refused a reliable message.");
            Assert.AreEqual(LocalConnectionState.Started, client.Transport.GetConnectionState(false), "The client's link dropped during the world state.");
        }

        /// <summary>
        /// A server whose ConnectingClientFilter refuses a SteamID never admits that client, and the client's start ends stopped.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ConnectingClientFilter_RefusesAClient_ItIsNeverAdmitted()
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");
            ulong askedSteamId = FishPunchTransport.UnsetSteamId;
            server.Transport.ConnectingClientFilter = steamId =>
            {
                askedSteamId = steamId;

                return false;
            };

            ushort port = ProbeFreeUdpPort();
            server.Transport.Addressing = FishPunchAddressing.IpAddress;
            server.Transport.BindAddress = "localhost";
            server.Transport.SetPort(port);
            Assert.IsTrue(server.Transport.StartConnection(true), "The server would not start.");

            client.Transport.Addressing = FishPunchAddressing.IpAddress;
            client.Transport.RemoteAddress = $"127.0.0.1:{port}";
            Assert.IsTrue(client.Transport.StartConnection(false), "The client would not start.");

            yield return WaitUntil(() => client.Transport.GetConnectionState(false) == LocalConnectionState.Stopped);

            Assert.AreEqual(SteamClient.SteamId.Value, askedSteamId, "The filter was not asked about the client's SteamID.");
            Assert.AreEqual(LocalConnectionState.Stopped, client.Transport.GetConnectionState(false), "The refused client never stopped.");
            Assert.AreEqual(0, server.ConnectedIds.Count, "The server admitted a client its filter refused.");
            Assert.AreEqual(-1, server.LastStartedRemoteId, "FishNet heard of a client the filter refused.");
        }

        /// <summary>
        /// A remote client's link has a Steam status on both sides, and the host's own client, paired in process, has none.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator LinkStatus_RemoteClientHasOne_HostOwnClientHasNone()
        {
            TestPeer server = NewPeer("FishPunchServer");
            TestPeer client = NewPeer("FishPunchClient");

            yield return StartServerAndRemoteClient(server, client);

            Assert.IsTrue(server.Transport.TryGetLinkStatus(server.LastStartedRemoteId, out SteamLinkStatus serverView), "The server has no status for its remote client.");
            Assert.IsTrue(client.Transport.TryGetServerLinkStatus(out SteamLinkStatus clientView), "The client has no status for its link to the server.");
            Assert.That(serverView.PingMilliseconds, Is.GreaterThanOrEqualTo(0), "The server's view reports a negative ping.");
            Assert.That(clientView.PingMilliseconds, Is.GreaterThanOrEqualTo(0), "The client's view reports a negative ping.");
            Assert.That(client.Transport.GetPacketLoss(false), Is.InRange(0f, 1f), "The client's packet loss is outside 0 to 1.");

            TestPeer host = NewPeer("FishPunchHost");

            yield return StartHost(host);

            Assert.IsFalse(host.Transport.TryGetLinkStatus(host.LastStartedRemoteId, out SteamLinkStatus _), "The host's own client reported a Steam link.");
            Assert.IsFalse(host.Transport.TryGetServerLinkStatus(out SteamLinkStatus _), "The host's own client reported a Steam link to its server.");
        }

        /// <summary>
        /// A Fake IP server is granted a fake address by Steam, reports it through the transport, and clears it when it stops.
        /// </summary>
        /// <returns>The coroutine driving the case.</returns>
        /// <remarks>Inconclusive when Steam grants no address within the wait, since that depends on the account and App ID rather than FishPunch.</remarks>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator FakeIpServer_Starts_IsGrantedAFakeAddressAndClearsItOnStop()
        {
            TestPeer server = NewPeer("FishPunchFakeIpServer");
            List<string> raisedAddresses = new();
            server.Transport.OnFakeAddressChanged += raisedAddresses.Add;
            server.Transport.Addressing = FishPunchAddressing.FakeIp;

            Assert.IsTrue(server.Transport.StartConnection(true), "The Fake IP server would not start.");

            yield return WaitUntil(() => !string.IsNullOrEmpty(server.Transport.FakeAddress));

            if (string.IsNullOrEmpty(server.Transport.FakeAddress))
                Assert.Inconclusive($"Steam granted no fake address within {MaximumWaitSeconds} s.");

            string fakeAddress = server.Transport.FakeAddress;
            // Steam's fake addresses sit in 169.254.0.0/16 and carry the fake port.
            StringAssert.StartsWith("169.254.", fakeAddress, $"The address [{fakeAddress}] is not a fake IP.");
            StringAssert.Contains(":", fakeAddress, $"The address [{fakeAddress}] carries no port for a client to dial.");
            CollectionAssert.AreEqual(new[] { fakeAddress }, raisedAddresses, "The grant was not raised exactly once.");

            Assert.IsTrue(server.Transport.StopConnection(true), "The Fake IP server would not stop.");
            Assert.IsEmpty(server.Transport.FakeAddress, "The fake address outlived the server.");
            CollectionAssert.AreEqual(new[] { fakeAddress, string.Empty }, raisedAddresses, "The stop did not clear the address.");
        }

        /// <summary>
        /// Starts a host: a server listening by IP address on a free loopback port, then its own client, and waits until the client is admitted.
        /// </summary>
        /// <param name="host">The peer to start.</param>
        /// <returns>The coroutine driving the start.</returns>
        /// <remarks>The server listens by IP address so the case does not wait on Steam's relay network, which the loopback never uses.</remarks>
        private IEnumerator StartHost(TestPeer host)
        {
            host.Transport.Addressing = FishPunchAddressing.IpAddress;
            host.Transport.BindAddress = "localhost";
            host.Transport.SetPort(ProbeFreeUdpPort());

            Assert.IsTrue(host.Transport.StartConnection(true), "The server would not start.");
            Assert.IsTrue(host.Transport.StartConnection(false), "The host's client would not start.");

            yield return WaitUntil(() => host.Transport.GetConnectionState(false) == LocalConnectionState.Started && host.ConnectedIds.Count == 1);

            Assert.AreEqual(LocalConnectionState.Started, host.Transport.GetConnectionState(true), "The server never started.");
            Assert.AreEqual(LocalConnectionState.Started, host.Transport.GetConnectionState(false), "The host's client never started.");
            Assert.AreEqual(1, host.ConnectedIds.Count, "The server never admitted its own client.");
        }

        /// <summary>
        /// Starts <paramref name="server"/> by IP address on a free port, then <paramref name="client"/> dialling it, and waits until the
        /// client is admitted.
        /// </summary>
        /// <param name="server">The server peer.</param>
        /// <param name="client">The client peer.</param>
        /// <param name="bindAddress">The address the server listens on.</param>
        /// <param name="clientHost">The host the client dials, with the port added; an IPv6 one is written in brackets.</param>
        /// <returns>The coroutine driving the start.</returns>
        private IEnumerator StartServerAndRemoteClient(TestPeer server, TestPeer client, string bindAddress = "localhost", string clientHost = "127.0.0.1")
        {
            ushort port = ProbeFreeUdpPort();

            server.Transport.Addressing = FishPunchAddressing.IpAddress;
            server.Transport.BindAddress = bindAddress;
            server.Transport.SetPort(port);

            Assert.IsTrue(server.Transport.StartConnection(true), "The server would not start.");
            Assert.AreEqual(LocalConnectionState.Started, server.Transport.GetConnectionState(true), "The server never started.");

            client.Transport.Addressing = FishPunchAddressing.IpAddress;
            client.Transport.RemoteAddress = $"{clientHost}:{port}";

            Assert.IsTrue(client.Transport.StartConnection(false), "The client would not start.");

            yield return WaitUntil(() => client.Transport.GetConnectionState(false) == LocalConnectionState.Started && server.ConnectedIds.Count == 1);

            Assert.AreEqual(LocalConnectionState.Started, client.Transport.GetConnectionState(false), "The client never connected.");
            Assert.AreEqual(1, server.ConnectedIds.Count, "The server never admitted the client.");
        }

        /// <summary>
        /// Creates a peer carrying one <see cref="FishPunchTransport"/>, owned by the case.
        /// </summary>
        /// <param name="objectName">The name of the object.</param>
        /// <returns>The peer.</returns>
        private TestPeer NewPeer(string objectName)
        {
            TestPeer peer = new(objectName, _peers.Count);
            _peers.Add(peer);

            return peer;
        }

        /// <summary>
        /// Pumps every peer once, as a NetworkManager's tick would: incoming for the server then the client, then outgoing for both.
        /// </summary>
        private void PumpPeers()
        {
            SteamClient.RunCallbacks();

            foreach (TestPeer peer in _peers)
                peer.IterateIncoming();

            foreach (TestPeer peer in _peers)
                peer.IterateOutgoing();
        }

        /// <summary>
        /// Pumps every peer, then waits a frame.
        /// </summary>
        /// <returns>The coroutine driving the frame.</returns>
        private IEnumerator PumpFrame()
        {
            PumpPeers();

            yield return null;
        }

        /// <summary>
        /// Pumps every peer each frame until a condition holds or the wait runs out.
        /// </summary>
        /// <param name="condition">The condition waited for.</param>
        /// <returns>The coroutine driving the wait.</returns>
        private IEnumerator WaitUntil(Func<bool> condition, float maximumWaitSeconds = MaximumWaitSeconds)
        {
            float deadlineSeconds = Time.realtimeSinceStartup + maximumWaitSeconds;

            while (!condition() && Time.realtimeSinceStartup < deadlineSeconds)
            {
                PumpPeers();

                yield return null;
            }
        }

        /// <summary>
        /// Builds a sequenced message: the marker, whether it was sent reliably, then its index.
        /// </summary>
        /// <param name="index">The message's position among those sent in its direction and channel.</param>
        /// <param name="channel">The channel it is sent on.</param>
        /// <returns>The payload.</returns>
        private static ArraySegment<byte> NewSequencedMessage(int index, Channel channel)
        {
            byte[] payload = new byte[6];
            payload[0] = SequencedMarker;
            payload[1] = (byte)channel;
            BitConverter.TryWriteBytes(new Span<byte>(payload, 2, 4), index);

            return new ArraySegment<byte>(payload);
        }

        /// <summary>
        /// Returns whether <paramref name="message"/> is a sequenced message.
        /// </summary>
        /// <param name="message">The message received.</param>
        /// <returns>True for a sequenced message.</returns>
        private static bool IsSequenced(TestMessage message) => message.Bytes.Length == 6 && message.Bytes[0] == SequencedMarker;

        /// <summary>
        /// Returns whether <paramref name="message"/> is a piece of the bulk world state.
        /// </summary>
        private static bool IsBulk(TestMessage message) => message.Bytes.Length > 5 && message.Bytes[0] == BulkMarker;

        /// <summary>
        /// Counts the bulk pieces in <paramref name="messages"/>.
        /// </summary>
        private static int CountBulk(List<TestMessage> messages) => messages.FindAll(IsBulk).Count;

        /// <summary>
        /// Counts the sequenced messages in <paramref name="messages"/>.
        /// </summary>
        /// <param name="messages">The messages received.</param>
        /// <returns>The count.</returns>
        private static int CountSequenced(List<TestMessage> messages) => messages.FindAll(IsSequenced).Count;

        /// <summary>
        /// Asserts that one direction's sequenced messages each arrived on their channel, the reliable ones in the order sent and the unreliable
        /// ones each once.
        /// </summary>
        /// <param name="messages">The messages received in that direction, in arrival order.</param>
        /// <param name="direction">The name of the direction, for the failure messages.</param>
        private static void AssertSequencedDelivery(List<TestMessage> messages, string direction)
        {
            List<int> reliableIndices = new();
            HashSet<int> unreliableIndices = new();
            int unreliableCount = 0;

            foreach (TestMessage message in messages)
            {
                if (!IsSequenced(message))
                    continue;

                Channel sentChannel = (Channel)message.Bytes[1];
                int index = BitConverter.ToInt32(message.Bytes, 2);

                Assert.AreEqual(sentChannel, message.Channel, $"A {direction} message sent on [{sentChannel}] arrived on [{message.Channel}].");

                if (sentChannel == Channel.Reliable)
                {
                    reliableIndices.Add(index);
                }
                else
                {
                    unreliableIndices.Add(index);
                    unreliableCount++;
                }
            }

            Assert.AreEqual(SequencedMessageCount, reliableIndices.Count, $"The {direction} reliable messages did not all arrive.");

            for (int i = 0; i < reliableIndices.Count; i++)
                Assert.AreEqual(i, reliableIndices[i], $"The {direction} reliable message at position [{i}] arrived out of order.");

            Assert.AreEqual(SequencedMessageCount, unreliableCount, $"The {direction} unreliable messages did not all arrive exactly once.");
            Assert.AreEqual(SequencedMessageCount, unreliableIndices.Count, $"A {direction} unreliable message arrived more than once.");
        }

        /// <summary>
        /// Lists the address pairs the family case runs: the server's bind address, then the host the client dials.
        /// </summary>
        /// <returns>The pairs.</returns>
        private static IEnumerable<string[]> GetAddressPairs()
        {
            yield return new[] { "::1", "[::1]" };
            yield return new[] { string.Empty, "[::1]" };
            yield return new[] { string.Empty, "127.0.0.1" };
        }

        /// <summary>
        /// Returns a free loopback UDP port for a server to listen on.
        /// </summary>
        /// <returns>The port.</returns>
        /// <remarks>The probe is closed before the port is used, so the server races anything else on the machine for it.</remarks>
        private static ushort ProbeFreeUdpPort()
        {
            using UdpClient probe = new(new IPEndPoint(IPAddress.Loopback, 0));

            return (ushort)((IPEndPoint)probe.Client.LocalEndPoint).Port;
        }

        /// <summary>
        /// A message a peer received, copied out of the transport's buffer.
        /// </summary>
        private readonly struct TestMessage
        {
            public readonly byte[] Bytes;
            public readonly Channel Channel;
            public readonly int ConnectionId;

            public TestMessage(ArraySegment<byte> segment, Channel channel, int connectionId)
            {
                Bytes = segment.AsSpan().ToArray();
                Channel = channel;
                ConnectionId = connectionId;
            }
        }

        /// <summary>
        /// One bare transport on its own GameObject, recording every event it raises.
        /// </summary>
        private sealed class TestPeer
        {
            public readonly FishPunchTransport Transport;
            public readonly HashSet<int> ConnectedIds = new();
            public readonly List<TestMessage> ServerReceived = new();
            public readonly List<TestMessage> ClientReceived = new();

            /// <summary>
            /// The id of the client the server admitted last, or -1 before one.
            /// </summary>
            public int LastStartedRemoteId { get; private set; } = -1;
            /// <summary>
            /// Where the last remote start fell among every connection event this peer raised, to check the order FishNet sees them in.
            /// </summary>
            public int RemoteStartedIndex { get; private set; } = -1;

            private readonly GameObject _gameObject;
            /// <summary>
            /// Each client state raised, with where it fell among every connection event.
            /// </summary>
            private readonly List<(LocalConnectionState State, int EventIndex)> _clientStates = new();
            private int _eventCount;

            public TestPeer(string objectName, int transportIndex)
            {
                _gameObject = new GameObject(objectName);
                Transport = _gameObject.AddComponent<FishPunchTransport>();
                Transport.Initialize(null, transportIndex);

                Transport.OnClientConnectionState += args => _clientStates.Add((args.ConnectionState, _eventCount++));
                Transport.OnServerConnectionState += _ => _eventCount++;
                Transport.OnRemoteConnectionState += args =>
                {
                    if (args.ConnectionState == RemoteConnectionState.Started)
                    {
                        ConnectedIds.Add(args.ConnectionId);
                        LastStartedRemoteId = args.ConnectionId;
                        RemoteStartedIndex = _eventCount;
                    }
                    else
                    {
                        ConnectedIds.Remove(args.ConnectionId);
                    }

                    _eventCount++;
                };
                Transport.OnServerReceivedData += args => ServerReceived.Add(new TestMessage(args.Data, args.Channel, args.ConnectionId));
                Transport.OnClientReceivedData += args => ClientReceived.Add(new TestMessage(args.Data, args.Channel, -1));
            }

            /// <summary>
            /// Returns where the last client state of <paramref name="state"/> fell among every connection event this peer raised, or -1 when
            /// none did.
            /// </summary>
            public int ClientStateIndexOf(LocalConnectionState state)
            {
                int position = _clientStates.FindLastIndex(entry => entry.State == state);

                return position < 0 ? -1 : _clientStates[position].EventIndex;
            }

            public void IterateIncoming()
            {
                Transport.IterateIncoming(true);
                Transport.IterateIncoming(false);
            }

            public void IterateOutgoing()
            {
                Transport.IterateOutgoing(true);
                Transport.IterateOutgoing(false);
            }

            /// <summary>
            /// Stops both sides and destroys the object.
            /// </summary>
            public void Destroy()
            {
                if (_gameObject == null)
                    return;

                Transport.Shutdown();
                UnityEngine.Object.Destroy(_gameObject);
            }
        }
    }
}
