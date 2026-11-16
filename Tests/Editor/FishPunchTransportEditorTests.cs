using FishNet.Transporting.FishPunch.Editing;
using NUnit.Framework;

namespace FishNet.Transporting.FishPunch.Tests
{
    public class FishPunchTransportEditorTests
    {
        [TestCase("Remote Steam Id", "Remote Steam ID")]
        [TestCase("Ip Address", "IP Address")]
        [TestCase("Fake Ip", "Fake IP")]
        [TestCase("Remote Address", "Remote Address")]
        [TestCase("Identity", "Identity")]
        public void FixAcronyms_SpellsAcronymsInCapitals(string label, string expected) => Assert.That(FishPunchTransportEditor.FixAcronyms(label), Is.EqualTo(expected));
    }
}
