using NUnit.Framework;
using UnityEngine;

namespace FishNet.Transporting.FishPunch.Tests
{
    public class FishPunchTransportTests
    {
        private GameObject _gameObject;
        private FishPunchTransport _transport;

        [SetUp]
        public void SetUp()
        {
            _gameObject = new GameObject(nameof(FishPunchTransportTests));
            _transport = _gameObject.AddComponent<FishPunchTransport>();
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_gameObject);

        [Test]
        public void SetClientAddress_BySteamId_SetsTheRemoteSteamId()
        {
            _transport.Addressing = FishPunchAddressing.SteamId;

            _transport.SetClientAddress(" 76561198012345678 ");

            Assert.That(_transport.RemoteSteamId, Is.EqualTo(76561198012345678UL));
            Assert.That(_transport.GetClientAddress(), Is.EqualTo("76561198012345678"));
        }

        [Test]
        public void SetClientAddress_BySteamIdEmpty_JoinsOwnServer()
        {
            _transport.Addressing = FishPunchAddressing.SteamId;
            _transport.RemoteSteamId = 76561198012345678UL;

            _transport.SetClientAddress(string.Empty);

            Assert.That(_transport.RemoteSteamId, Is.EqualTo(FishPunchTransport.UnsetSteamId));
        }

        [TestCase(FishPunchAddressing.IpAddress, "[2001:db8::7]:27015")]
        [TestCase(FishPunchAddressing.FakeIp, "169.254.12.34:27015")]
        public void SetClientAddress_ByAddress_SetsTheRemoteAddress(FishPunchAddressing addressing, string address)
        {
            _transport.Addressing = addressing;

            _transport.SetClientAddress(address);

            Assert.That(_transport.RemoteAddress, Is.EqualTo(address));
            Assert.That(_transport.GetClientAddress(), Is.EqualTo(address));
        }

        [Test]
        public void GetMTU_LeavesRoomForTheHeader()
        {
            Assert.That(_transport.GetMTU((byte)Channel.Reliable), Is.EqualTo(16 * 1024 - FishPunchTransport.HeaderBytes));
            Assert.That(_transport.GetMTU((byte)Channel.Unreliable), Is.EqualTo(1200 - FishPunchTransport.HeaderBytes));
        }

        [Test]
        public void StoppedTransport_ReportsStoppedWithOrWithoutFacepunch()
        {
            Assert.That(_transport.GetConnectionState(server: true), Is.EqualTo(LocalConnectionState.Stopped));
            Assert.That(_transport.GetConnectionState(server: false), Is.EqualTo(LocalConnectionState.Stopped));
        }

        [Test]
        public void SetFakeAddress_RaisesOnlyOnChange()
        {
            System.Collections.Generic.List<string> raised = new();
            _transport.OnFakeAddressChanged += raised.Add;

            _transport.SetFakeAddress("169.254.12.34:27015");
            _transport.SetFakeAddress("169.254.12.34:27015");
            _transport.SetFakeAddress(null);

            Assert.That(raised, Is.EqualTo(new[] { "169.254.12.34:27015", string.Empty }));
            Assert.That(_transport.FakeAddress, Is.Empty);
        }

        [Test]
        public void SetNetworkConditions_ClampsItsValues()
        {
            _transport.SetNetworkConditions(-5, 1.5f);

            Assert.That(_transport.SimulatedLatencyMilliseconds, Is.EqualTo(0));
            Assert.That(_transport.SimulatedPacketLoss, Is.EqualTo(1f));
        }

        [Test]
        public void SendSettings_NeverGoNegative()
        {
            _transport.SendRateMinimumBytesPerSecond = -1;
            _transport.SendRateMaximumBytesPerSecond = -1;
            _transport.SendBufferBytes = -1;

            Assert.That(_transport.SendRateMinimumBytesPerSecond, Is.EqualTo(FishPunchTransport.UnsetSendSetting));
            Assert.That(_transport.SendRateMaximumBytesPerSecond, Is.EqualTo(FishPunchTransport.UnsetSendSetting));
            Assert.That(_transport.SendBufferBytes, Is.EqualTo(FishPunchTransport.UnsetSendSetting));
        }
    }
}
