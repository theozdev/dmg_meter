using System.Text.Json;
using DamageMeter.App;
using Xunit;

namespace DamageMeter.Core.Tests;

public class MeterPreferencesTests
{
    [Fact]
    public void PreferencesRoundTripIncludingLockAndPosition()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DamageMeterTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new MeterPreferencesStore(Path.Combine(directory, "settings.json"));
            Assert.Equal(new MeterPreferences(), store.Load());
            var expected = new MeterPreferences { Left = -350.5, Top = 124.25, IsLocked = false };
            store.Save(expected);
            Assert.Equal(expected, store.Load());
            store.Save(expected with { IsLocked = true });
            Assert.True(store.Load().IsLocked);
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void InvalidSettingsReportAnErrorAndDoNotAlterTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "DamageMeterTests-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "invalid json");
            Assert.Throws<JsonException>(() => new MeterPreferencesStore(path).Load());
            Assert.Equal("invalid json", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }
}
