using NUnit.Framework;
using PainterIO.Runtime;

public sealed class PowerHelpContentTests
{
    [Test]
    public void EveryPowerHasAnExplanationInBothLanguages()
    {
        int previous = Strings.Language;
        bool previousMemoryOnly = SaveData.MemoryOnly;
        SaveData.MemoryOnly = true;
        try
        {
            foreach (var def in PowerSettings.All)
            {
                Strings.Language = Strings.French;
                string fr = PowerHelpContent.Description(def.Id);
                Strings.Language = Strings.English;
                string en = PowerHelpContent.Description(def.Id);
                Assert.That(fr, Is.Not.Empty, def.Id + " FR");
                Assert.That(en, Is.Not.Empty, def.Id + " EN");
                Assert.That(fr, Is.Not.EqualTo("Description indisponible."), def.Id + " FR missing");
                Assert.That(en, Is.Not.EqualTo("Description unavailable."), def.Id + " EN missing");
                Assert.That(en, Is.Not.EqualTo(fr), def.Id + " untranslated");
            }
        }
        finally
        {
            Strings.Language = previous;
            SaveData.MemoryOnly = previousMemoryOnly;
        }
    }
}
