using System.Text.Json.Serialization;
using OneApp.Settings;

namespace OneApp.Core.Tests;

public sealed record Prefs
{
    public bool Dark { get; set; }

    public string Language { get; set; } = "en";

    public int Retries { get; set; } = 3;
}

[JsonSerializable(typeof(Prefs))]
internal sealed partial class PrefsContext : JsonSerializerContext
{
}

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void StartsWithDefaultsAndPersistsAcrossRestarts()
    {
        var first = new SettingsStore<Prefs>(new FileSettingsStorage(_dir), PrefsContext.Default.Prefs);
        Assert.Equal("en", first.Value.Language);
        first.Update(p => p with { Dark = true, Language = "ar" });

        var second = new SettingsStore<Prefs>(new FileSettingsStorage(_dir), PrefsContext.Default.Prefs);
        Assert.True(second.Value.Dark);
        Assert.Equal("ar", second.Value.Language);
        Assert.Equal(3, second.Value.Retries);
        Assert.Null(second.LoadError);
    }

    [Fact]
    public void ChangedIsRaisedOnlyForRealChanges()
    {
        var store = new SettingsStore<Prefs>(new MemorySettingsStorage(), PrefsContext.Default.Prefs);
        var seen = new List<Prefs>();
        store.Changed += seen.Add;
        store.Update(p => p with { Dark = true });
        store.Update(p => p with { Dark = true });
        store.Update(p => p with { Retries = 5 });
        Assert.Equal(2, seen.Count);
        Assert.Equal(5, store.Value.Retries);
    }

    [Fact]
    public void ABrokenFileFallsBackToDefaultsAndIsKept()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ not json");
        var store = new SettingsStore<Prefs>(new FileSettingsStorage(_dir), PrefsContext.Default.Prefs);
        Assert.False(store.Value.Dark);
        Assert.NotNull(store.LoadError);
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(_dir, "settings.bad.json")));
    }

    [Fact]
    public void UnknownAndMissingPropertiesAreTolerated()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), """{"Dark":true,"Removed":"x"}""");
        var store = new SettingsStore<Prefs>(new FileSettingsStorage(_dir), PrefsContext.Default.Prefs);
        Assert.True(store.Value.Dark);
        Assert.Equal(3, store.Value.Retries);
    }

    [Fact]
    public void AWriteLeavesNoTemporaryFilesAndReplacesWholeFiles()
    {
        var storage = new FileSettingsStorage(_dir);
        for (var i = 0; i < 20; i++)
        {
            storage.Write("settings", new string('x', 1000 + i));
        }

        Assert.Equal(new string('x', 1019), storage.Read("settings"));
        Assert.Equal(["settings.json"], Directory.GetFiles(_dir).Select(Path.GetFileName));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_dir, "settings.json")));
        }
    }

    [Fact]
    public void AFailedWriteKeepsTheOldFileAndReportsTheFailure()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var storage = new FileSettingsStorage(_dir);
        var store = new SettingsStore<Prefs>(storage, PrefsContext.Default.Prefs);
        store.Update(p => p with { Retries = 9 });
        File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            if (Environment.UserName == "root")
            {
                return;
            }

            Exception? failure = null;
            store.SaveFailed += e => failure = e;
            store.Update(p => p with { Retries = 10 });
            Assert.NotNull(failure);
            Assert.Equal(10, store.Value.Retries);
            Assert.Contains("\"Retries\":9", File.ReadAllText(Path.Combine(_dir, "settings.json")));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        }
        finally
        {
            File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("a b")]
    public void NamesThatCouldEscapeTheFolderAreRefused(string name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new FileSettingsStorage(_dir).Write(name, "x"));
        Assert.ThrowsAny<ArgumentException>(() => new FileSettingsStorage(_dir).Read(name));
    }

    [Fact]
    public void ReloadSeesAnotherCopysChange()
    {
        var storage = new FileSettingsStorage(_dir);
        var a = new SettingsStore<Prefs>(storage, PrefsContext.Default.Prefs);
        var b = new SettingsStore<Prefs>(storage, PrefsContext.Default.Prefs);
        var seen = 0;
        a.Changed += _ => seen++;
        b.Update(p => p with { Language = "de" });
        a.Reload();
        Assert.Equal("de", a.Value.Language);
        Assert.Equal(1, seen);
        a.Reload();
        Assert.Equal(1, seen);
    }

    [Fact]
    public void DefaultDirectoryUsesTheAppIdAsAPlainName()
    {
        var d = SettingsLocation.DefaultDirectory("com.example/notes app");
        Assert.Equal("com.example_notes_app", Path.GetFileName(d));
    }
}
