using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace OneApp.Cli.Tests;

// What `oneapp install` and `uninstall` do to registrations of other programs. Everything is written under HKCU with names made up for the run:
// a key of its own stands for the user's and the machine's hive, except for the uninstall script, which only knows the real HKCU.
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistrationTests : IDisposable
{
    private const string Classes = @"Software\Classes\";
    private readonly string _run = "oneapptest" + Guid.NewGuid().ToString("N")[..12];
    private readonly RegistryKey? _root, _user, _machine;

    public WindowsRegistrationTests()
    {
        if (OperatingSystem.IsWindows())
        {
            _root = Registry.CurrentUser.CreateSubKey(@"Software\" + _run);
            _user = _root.CreateSubKey("user");
            _machine = _root.CreateSubKey("machine");
        }
    }

    private RegistryKey User => _user!;

    private RegistryKey Machine => _machine!;

    private string AppId => "org.example." + _run;

    private string Dir => @"C:\Users\someone\AppData\Local\Programs\" + AppId;

    private string Exe => Dir + @"\app.exe";

    private const string Theirs = "\"C:\\Other\\other.exe\" \"%1\"";

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            _root!.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\" + _run, throwOnMissingSubKey: false);
        }
    }

    private static void Windows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "the registry is Windows'");

    private static void Set(RegistryKey hive, string key, string name, string value)
    {
        using var k = hive.CreateSubKey(key);
        k.SetValue(name, value);
    }

    private static string? Get(RegistryKey hive, string key, string name)
    {
        using var k = hive.OpenSubKey(key);
        return k?.GetValue(name) as string;
    }

    private static string Dump(RegistryKey hive, string path)
    {
        using var k = hive.OpenSubKey(path);
        return k is null ? "" : string.Concat(k.GetValueNames().Order().Select(n => $"{path}|{n}|{k.GetValue(n)}\n"))
            + string.Concat(k.GetSubKeyNames().Order().Select(n => Dump(hive, path + @"\" + n)));
    }

    // Returns what the install warned about.
    private List<string> Install(string exeDir, params Declarations.DocType[] documents)
    {
        var exe = exeDir + @"\app.exe";
        var warnings = new List<string>();
        var hiding = new List<string>();
        var schemes = WindowsInstaller.SchemesToWrite(User, Machine, AppId, [_run], exeDir, "app.exe", warnings.Add, hiding);
        WindowsInstaller.WriteSchemes(User, AppId, "App", exe, schemes);
        WindowsInstaller.GiveUpSchemes(User, AppId, exeDir, "app.exe", hiding);
        WindowsInstaller.WriteDocumentTypes(User, Machine, AppId, "App", exe, documents);
        return warnings;
    }

    private void Uninstall()
    {
        WindowsInstaller.RemoveDocumentTypes(User, AppId, Dir);
        WindowsInstaller.RemoveSchemes(User, AppId, Dir, []);
    }

    private Declarations.DocType Type => new(_run, "application/x-ours", "Ours", true, false, "");

    [Fact]
    public void ASchemeAnotherProgramTookOverIsSkippedByAReinstallAndStaysAtUninstall()
    {
        Windows();
        Install(Dir);
        // It writes its own command and leaves our marker where it was.
        Set(User, Classes + _run + @"\shell\open\command", "", Theirs);
        var before = Dump(User, Classes + _run);

        var warning = Assert.Single(Install(Dir, Type));
        Assert.Contains($"'{_run}'", warning, StringComparison.Ordinal);
        Assert.Contains("another program holds it", warning, StringComparison.Ordinal);
        Assert.Equal(before, Dump(User, Classes + _run));
        Assert.Equal(AppId + ".document", Get(User, Classes + "." + _run, ""));
        Uninstall();

        Assert.Equal(before, Dump(User, Classes + _run));
    }

    // As 1.9.0: a key without our marker stops the install.
    [Fact]
    public void ASchemeAnotherProgramRegisteredForTheUserStopsTheInstall()
    {
        Windows();
        Set(User, Classes + _run + @"\shell\open\command", "", Theirs);
        var before = Dump(User, Classes + _run);

        Assert.Equal("scheme_taken", Assert.Throws<CliException>(() => Install(Dir)).Code);
        Assert.Equal(before, Dump(User, Classes + _run));
    }

    [Fact]
    public void ASchemeSetForAllUsersIsNotOverridden()
    {
        Windows();
        Set(Machine, Classes + _run + @"\shell\open\command", "", Theirs);

        Assert.Contains("all users", Assert.Single(Install(Dir)), StringComparison.Ordinal);
        Assert.Equal("", Dump(User, Classes + _run));
        Uninstall();
        Assert.Equal("", Dump(User, Classes + _run));
    }

    // 1.8.0 and 1.9.0 wrote the key over the registration for all users; a run-time registration of a copy run from elsewhere does the same.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAppsOwnKeyOverASchemeSetForAllUsersIsRemovedByAnInstall(bool installed)
    {
        Windows();
        var program = installed ? Exe : @"C:\build\app.exe";
        Set(Machine, Classes + _run + @"\shell\open\command", "", Theirs);
        Set(User, Classes + _run, "OneAppId", AppId);
        Set(User, Classes + _run, "URL Protocol", "");
        Set(User, Classes + _run + @"\shell\open\command", "", $"\"{program}\" \"%1\"");
        var before = Dump(User, Classes + _run);

        // Deciding changes nothing, so an install that fails while building leaves the key.
        var hiding = new List<string>();
        Assert.Empty(WindowsInstaller.SchemesToWrite(User, Machine, AppId, [_run], Dir, "app.exe", _ => { }, hiding));
        Assert.Equal(before, Dump(User, Classes + _run));

        Assert.Contains("all users", Assert.Single(Install(Dir)), StringComparison.Ordinal);
        Assert.Equal("", Dump(User, Classes + _run));
    }

    // A key for all users that opens nothing, left behind by an uninstaller say, must not cost the app the scheme it has.
    [Theory]
    [InlineData(null, null, false)]
    [InlineData("", "", false)]
    [InlineData("DelegateExecute", "{00000000-0000-0000-0000-000000000000}", true)]
    public void OnlyARegistrationForAllUsersWithAHandlerCostsTheAppItsKey(string? name, string? value, bool removed)
    {
        Windows();
        Set(Machine, Classes + _run, "URL Protocol", "");
        if (name is not null)
        {
            Set(Machine, Classes + _run + @"\shell\open\command", name, value!);
        }

        Set(User, Classes + _run, "OneAppId", AppId);
        Set(User, Classes + _run + @"\shell\open\command", "", $"\"{Exe}\" \"%1\"");

        var warnings = Install(Dir);

        Assert.Equal(removed ? 1 : 0, warnings.Count);
        Assert.Equal(removed ? null : $"\"{Exe}\" \"%1\"", Get(User, Classes + _run + @"\shell\open\command", ""));
    }

    [Fact]
    public void ARegistrationForAllUsersThatStartsTheInstalledAppIsNotAnotherProgram()
    {
        Windows();
        Set(Machine, Classes + _run + @"\shell\open\command", "", $"\"{Exe}\" \"%1\"");
        Install(Dir);

        Assert.Empty(Install(Dir));
        Assert.Equal($"\"{Exe}\" \"%1\"", Get(User, Classes + _run + @"\shell\open\command", ""));
    }

    [Fact]
    public void OwnEntriesAreRewrittenAndRemoved()
    {
        Windows();
        Install(Dir, Type);
        Install(Dir, Type);
        Assert.Equal($"\"{Exe}\" \"%1\"", Get(User, Classes + _run + @"\shell\open\command", ""));
        Assert.Equal(AppId + ".document", Get(User, Classes + "." + _run, ""));

        Uninstall();

        Assert.Equal("", Dump(User, Classes + _run));
        Assert.Equal("", Dump(User, Classes + "." + _run));
        Assert.Equal("", Dump(User, Classes + AppId + ".document"));
    }

    // What OnePlatform's UrlSchemes.Register writes for a copy run from a build folder: 1.6.3 records the command, 1.6.2 did not.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAppsOwnRunTimeRegistrationIsTakenByAnInstallAndLeftByAnUninstall(bool recorded)
    {
        Windows();
        // The copy run from a build folder is still there.
        var folder = Directory.CreateTempSubdirectory(_run);
        var built = Path.Combine(folder.FullName, "app.exe");
        File.WriteAllText(built, "");
        var key = Classes + _run;
        Set(User, key, "OneAppId", AppId);
        Set(User, key, "URL Protocol", "");
        Set(User, key + @"\DefaultIcon", "", $"\"{built}\",0");
        Set(User, key + @"\shell\open\command", "", $"\"{built}\" \"%1\"");
        if (recorded)
        {
            Set(User, key, "OnePlatformCommand", $"\"{built}\" \"%1\"");
        }

        var before = Dump(User, key);
        Uninstall();
        Assert.Equal(before, Dump(User, key));

        Install(Dir);
        Assert.Equal($"\"{Exe}\" \"%1\"", Get(User, key + @"\shell\open\command", ""));
        Assert.Null(Get(User, key, "OnePlatformCommand"));
        Assert.Equal($"\"{Exe}\",0", Get(User, key + @"\DefaultIcon", ""));
        folder.Delete(recursive: true);
    }

    [Fact]
    public void TheDefaultAndContentTypeSetForAllUsersOrByAnotherProgramStay()
    {
        Windows();
        var ext = Classes + "." + _run;
        Set(Machine, ext, "", "Other.document");
        Set(User, ext, "Content Type", "application/x-theirs");
        Install(Dir, Type);
        Assert.Null(Get(User, ext, ""));
        Uninstall();
        Assert.Equal($"{ext}|Content Type|application/x-theirs\n", Dump(User, ext));

        // No default anywhere: ours is taken, the type that is there stays.
        Machine.DeleteSubKeyTree(ext);
        Install(Dir, Type);
        Assert.Equal("application/x-theirs", Get(User, ext, "Content Type"));
        Uninstall();
        Assert.Equal($"{ext}|Content Type|application/x-theirs\n", Dump(User, ext));
    }

    // 1.8.0 to 1.9.0 recorded nothing; the type they set goes with the default they took.
    [Fact]
    public void WhatAnEarlierVersionInstalledIsRemoved()
    {
        Windows();
        Install(Dir, Type);
        using (var prog = User.OpenSubKey(Classes + AppId + ".document", writable: true)!)
        {
            prog.DeleteValue("OnePlatformContentTypes");
        }

        Uninstall();

        Assert.Equal("", Dump(User, Classes + "." + _run));
    }

    // The script of Apps and features, run for real: it has the same rule.
    [Fact]
    public async Task TheUninstallScriptLeavesWhatAnotherProgramHolds()
    {
        Windows();
        var dir = WindowsInstaller.InstallDirectory(AppId);
        string ours = _run + "-ours", taken = _run + "-taken";
        var hkcu = Registry.CurrentUser;
        try
        {
            WindowsInstaller.WriteSchemes(hkcu, AppId, "App", dir + @"\app.exe", [ours, taken]);
            WindowsInstaller.WriteDocumentTypes(hkcu, Machine, AppId, "App", dir + @"\app.exe", [Type]);
            Set(hkcu, Classes + taken + @"\shell\open\command", "", Theirs);
            var before = Dump(hkcu, Classes + taken);
            var script = Path.Combine(Path.GetTempPath(), _run + ".ps1");
            File.WriteAllText(script, WindowsInstaller.UninstallScript(AppId), new UTF8Encoding(true));

            using var run = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script]))!;
            await run.WaitForExitAsync(TestContext.Current.CancellationToken);
            File.Delete(script);

            Assert.Equal(before, Dump(hkcu, Classes + taken));
            Assert.Equal("", Dump(hkcu, Classes + ours));
            Assert.Equal("", Dump(hkcu, Classes + "." + _run));
            Assert.Equal("", Dump(hkcu, Classes + AppId + ".document"));
        }
        finally
        {
            foreach (var name in new[] { ours, taken, "." + _run, AppId + ".document" })
            {
                hkcu.DeleteSubKeyTree(Classes + name, throwOnMissingSubKey: false);
            }
        }
    }
}
