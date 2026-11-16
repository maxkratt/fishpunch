using FishNet.Transporting.FishPunch.Editing;
using NUnit.Framework;

namespace FishNet.Transporting.FishPunch.Tests
{
    public class FacepunchDetectorTests
    {
        [TestCase("Facepunch.Steamworks.Win64", ExpectedResult = true)]
        [TestCase("Facepunch.Steamworks.Win32", ExpectedResult = true)]
        [TestCase("Facepunch.Steamworks.Posix", ExpectedResult = true)]
        [TestCase("com.rlabrecque.steamworks.net", ExpectedResult = false)]
        [TestCase("FishPunch.Steam", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool IsFacepunchAssemblyName_MatchesOnlyFacepunchAssemblies(string assemblyName) => FacepunchDetector.IsFacepunchAssemblyName(assemblyName);

        [Test]
        public void WithDefine_Absent_AddsItOnce()
        {
            string[] defines = { "UNITY_POST_PROCESSING_STACK_V2" };

            string[] updated = FacepunchDetector.WithDefine(defines, FacepunchDetector.Define, isPresent: true);

            Assert.That(updated, Is.EqualTo(new[] { "UNITY_POST_PROCESSING_STACK_V2", FacepunchDetector.Define }));
        }

        [Test]
        public void WithDefine_Present_RemovesItAndKeepsTheRest()
        {
            string[] defines = { "A", FacepunchDetector.Define, "B" };

            string[] updated = FacepunchDetector.WithDefine(defines, FacepunchDetector.Define, isPresent: false);

            Assert.That(updated, Is.EqualTo(new[] { "A", "B" }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithDefine_AlreadyInState_ReturnsTheSameArray(bool isPresent)
        {
            string[] defines = isPresent ? new[] { FacepunchDetector.Define } : new[] { "A" };

            string[] updated = FacepunchDetector.WithDefine(defines, FacepunchDetector.Define, isPresent);

            Assert.That(updated, Is.SameAs(defines), "An unchanged list must not be written back, since every write recompiles scripts.");
        }
    }
}
