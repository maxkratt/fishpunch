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
        public void TearDown() => Object.DestroyImmediate(_gameObject);

        [Test]
        public void SetClientAddress_BySteamId_SetsTheServerSteamId()
        {
            _transport.Addressing = FishPunchAddressing.SteamId;

            _transport.SetClientAddress(" 76561198012345678 ");

            Assert.That(_transport.ServerSteamId, Is.EqualTo(76561198012345678UL));
            Assert.That(_transport.GetClientAddress(), Is.EqualTo("76561198012345678"));
        }

        [Test]
        public void SetClientAddress_BySteamIdEmpty_JoinsOwnServer()
        {
            _transport.Addressing = FishPunchAddressing.SteamId;
            _transport.ServerSteamId = 76561198012345678UL;

            _transport.SetClientAddress(string.Empty);

            Assert.That(_transport.ServerSteamId, Is.EqualTo(FishPunchTransport.UnsetSteamId));
        }

        [TestCase(FishPunchAddressing.IpAddress, "[2001:db8::7]:27015")]
        [TestCase(FishPunchAddressing.FakeIp, "169.254.12.34:27015")]
        public void SetClientAddress_ByAddress_SetsTheServerAddress(FishPunchAddressing addressing, string address)
        {
            _transport.Addressing = addressing;

            _transport.SetClientAddress(address);

            Assert.That(_transport.ServerAddress, Is.EqualTo(address));
            Assert.That(_transport.GetClientAddress(), Is.EqualTo(address));
        }

        [Test]
        public void GetMTU_LeavesRoomForTheHeader()
        {
            Assert.That(_transport.GetMTU((byte)Channel.Reliable), Is.EqualTo(512 * 1024 - FishPunchTransport.HeaderBytes));
            Assert.That(_transport.GetMTU((byte)Channel.Unreliable), Is.EqualTo(1200 - FishPunchTransport.HeaderBytes));
        }

        [Test]
        public void StoppedTransport_ReportsStoppedWithOrWithoutFacepunch()
        {
            Assert.That(_transport.GetConnectionState(server: true), Is.EqualTo(LocalConnectionState.Stopped));
            Assert.That(_transport.GetConnectionState(server: false), Is.EqualTo(LocalConnectionState.Stopped));
        }
    }
}
