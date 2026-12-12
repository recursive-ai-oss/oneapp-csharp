using OneApp.Settings;

namespace OneApp.Core.Tests;

public sealed class DataDirectoryTests
{
    [Fact]
    public void TheDataFolderIsNamedAfterTheAppAndIsNotTheSettingsFolder()
    {
        var data = SettingsLocation.DataDirectory("com.example.notes");
        Assert.Equal("com.example.notes", Path.GetFileName(data));
        Assert.True(Path.IsPathRooted(data));
        if (OperatingSystem.IsLinux())
        {
            Assert.NotEqual(SettingsLocation.DefaultDirectory("com.example.notes"), data);
        }
    }

    [Fact]
    public void AnIdWithOddCharactersBecomesAPlainName()
    {
        Assert.Equal("a_b_c", Path.GetFileName(SettingsLocation.DataDirectory("a/b c")));
        Assert.Throws<ArgumentException>(() => SettingsLocation.DataDirectory(""));
    }
}
