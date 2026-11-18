using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FishNet.Managing;
using FishNet.Managing.Object;
using NUnit.Framework;
using Steamworks;
using UnityEngine;
using UnityEngine.TestTools;

namespace FishNet.Transporting.FishPunch.Tests
{
    /// <summary>
    /// Play mode coverage of <see cref="SteamTicketAuthenticator"/> and <see cref="SharedSteamIds"/> through a real NetworkManager hosting
    /// on FishPunch.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FishNet keeps one NetworkManager per process and every peer here runs on one Steam account, so these cases cover the host's own
    /// client only: approved at once with no Steam session, shared under the account's SteamID, and forgotten when it leaves. A remote
    /// client's ticket needs a second account, so it is checked in a build run on two accounts instead.
    /// </para>
    /// <para>
    /// The cases are skipped unless the Steam client is running. Steam is never shut down, for the reason <see cref="FishPunchPlayTests"/> gives.
    /// </para>
    /// </remarks>
    public class FishPunchIdentityTests
    {
        private const float MaximumWaitSeconds = 15f;
        private const uint AppId = 480;

        private GameObject _networkManagerObject;
        private NetworkManager _networkManager;
        private SteamTicketAuthenticator _authenticator;
        private SharedSteamIds _sharing;
        private readonly List<(int ClientId, ulong SteamId)> _steamIdChanges = new();

        [SetUp]
        public void SetUp()
        {
            Assume.That(FishPunchTransport.IsFacepunchInstalled, "FishPunch.Steam is not registered.");

            if (!SteamClient.IsValid)
            {
                try
                {
                    SteamClient.Init(AppId, asyncCallbacks: false);
                }
                catch (Exception exception)
                {
                    Assert.Ignore($"Steam would not initialize, and must be running: [{exception.Message}].");
                }
            }

            // Built inactive, so the NetworkManager wakes with its transport, authenticator and prefabs already in place.
            _networkManagerObject = new GameObject("FishPunchIdentityNetworkManager");
            _networkManagerObject.SetActive(false);
            FishPunchTransport transport = _networkManagerObject.AddComponent<FishPunchTransport>();
            transport.ShareSteamIds = true;
            _sharing = transport.SharedSteamIds;
            _authenticator = _networkManagerObject.AddComponent<SteamTicketAuthenticator>();
#if UNITY_EDITOR
            // In the editor, adding a NetworkManager runs its OnValidate, which logs that it has no prefabs before any can be assigned.
            LogAssert.Expect(LogType.Error, new Regex("SpawnablePrefabs is null"));
#endif
            _networkManager = _networkManagerObject.AddComponent<NetworkManager>();
            _networkManager.SpawnablePrefabs = ScriptableObject.CreateInstance<DefaultPrefabObjects>();
            _networkManagerObject.SetActive(true);

            _sharing.SteamIdChanged += OnSteamIdChanged;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_networkManager != null)
            {
                _networkManager.ClientManager.StopConnection();
                _networkManager.ServerManager.StopConnection(true);
            }

            yield return null;

            if (_networkManagerObject != null)
                UnityEngine.Object.Destroy(_networkManagerObject);

            _steamIdChanges.Clear();

            yield return null;
            SteamClient.RunCallbacks();
        }

        /// <summary>
        /// The host's own client is approved without a Steam session, and every peer's sharing knows it by the account's SteamID.
        /// </summary>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_OwnClient_IsApprovedAtOnceAndSharedUnderItsSteamId()
        {
            yield return StartHost();

            ulong ownSteamId = SteamClient.SteamId.Value;
            int ownClientId = _networkManager.ClientManager.Connection.ClientId;

            Assert.IsTrue(_networkManager.ClientManager.Connection.IsAuthenticated, "The host's own client was never approved.");
            Assert.AreEqual(0, _authenticator.SessionCount, "The host's own client was given a Steam auth session it does not need.");
            Assert.IsTrue(_sharing.TryGetSteamId(ownClientId, out ulong sharedSteamId), "Sharing does not know the host's own client.");
            Assert.AreEqual(ownSteamId, sharedSteamId, "Sharing knows the host's own client under the wrong SteamID.");
            Assert.IsTrue(_sharing.TryGetConnection(ownSteamId, out FishNet.Connection.NetworkConnection connection), "Sharing cannot find the host's own client by SteamID.");
            Assert.AreEqual(ownClientId, connection.ClientId, "Sharing found the wrong connection for the account's SteamID.");
            Assert.Contains((ownClientId, ownSteamId), _steamIdChanges, "SteamIdChanged was not raised for the host's own client.");
        }

        /// <summary>
        /// A host's own client that leaves is forgotten, and is approved and shared again when it rejoins.
        /// </summary>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_OwnClientLeavesAndRejoins_IsForgottenThenApprovedAgain()
        {
            yield return StartHost();

            ulong ownSteamId = SteamClient.SteamId.Value;
            int firstClientId = _networkManager.ClientManager.Connection.ClientId;

            Assert.IsTrue(_networkManager.ClientManager.StopConnection(), "The host's client would not stop.");

            yield return WaitUntil(() => !_sharing.TryGetSteamId(firstClientId, out _));

            Assert.IsFalse(_sharing.TryGetSteamId(firstClientId, out _), "Sharing still knows a client that left.");
            Assert.Contains((firstClientId, FishPunchTransport.UnsetSteamId), _steamIdChanges, "SteamIdChanged was not raised for the client leaving.");

            Assert.IsTrue(_networkManager.ClientManager.StartConnection(), "The host's client would not start again.");

            yield return WaitUntil(() => _networkManager.ClientManager.Connection.IsAuthenticated);

            Assert.IsTrue(_networkManager.ClientManager.Connection.IsAuthenticated, "The rejoined client was never approved.");
            Assert.IsTrue(_sharing.TryGetClientId(ownSteamId, out int sharedClientId), "Sharing does not know the rejoined client.");
            Assert.AreEqual(_networkManager.ClientManager.Connection.ClientId, sharedClientId, "Sharing knows the rejoined client under a stale id.");
        }

        /// <summary>
        /// A host that stops its server forgets every shared SteamID.
        /// </summary>
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Host_StopsItsServer_SharingForgetsEveryone()
        {
            yield return StartHost();

            int ownClientId = _networkManager.ClientManager.Connection.ClientId;
            Assert.IsTrue(_networkManager.ServerManager.StopConnection(true), "The server would not stop.");

            yield return WaitUntil(() => !_networkManager.IsServerStarted && !_networkManager.IsClientStarted);

            Assert.AreEqual(0, _sharing.SteamIds.Count, "Sharing kept SteamIDs after the server stopped.");
            Assert.Contains((ownClientId, FishPunchTransport.UnsetSteamId), _steamIdChanges, "SteamIdChanged was not raised for the client dropped when the server stopped.");
            Assert.AreEqual(0, _authenticator.SessionCount, "The authenticator kept sessions after the server stopped.");
        }

        private IEnumerator StartHost()
        {
            Assert.IsTrue(_networkManager.ServerManager.StartConnection(), "The server would not start.");

            yield return WaitUntil(() => _networkManager.IsServerStarted);

            Assert.IsTrue(_networkManager.IsServerStarted, "The server never started.");
            Assert.IsTrue(_networkManager.ClientManager.StartConnection(), "The host's client would not start.");

            yield return WaitUntil(() => _networkManager.ClientManager.Connection.IsAuthenticated);

            Assert.IsTrue(_networkManager.ClientManager.Connection.IsAuthenticated, "The host's client was never authenticated.");
        }

        private static IEnumerator WaitUntil(Func<bool> condition)
        {
            float deadlineSeconds = Time.realtimeSinceStartup + MaximumWaitSeconds;

            while (!condition() && Time.realtimeSinceStartup < deadlineSeconds)
            {
                SteamClient.RunCallbacks();

                yield return null;
            }
        }

        private void OnSteamIdChanged(int clientId, ulong steamId) => _steamIdChanges.Add((clientId, steamId));
    }
}
