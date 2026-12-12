using System.Xml.Linq;
using OneApp.Cli;
using OneApp.Cli.Android;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

/// <summary>URL schemes and permission usage declared in a project reach each system's own manifest.</summary>
public sealed class DeclarationsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-declarations-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Dictionary<string, string> Project(string schemes = "myapp;Other:", string usage = "Camera=Scans your badge.\nlocation=Finds a room.") => new()
    {
        [Declarations.SchemesProperty] = schemes,
        [Declarations.UsageKey] = usage,
        ["OneAppName"] = "Demo",
    };

    [Fact]
    public void SchemesAreLowerCasedDeduplicatedAndChecked()
    {
        Assert.Equal(["myapp", "other"], Declarations.Schemes(Project("myapp;Other:;MYAPP")));
        Assert.Empty(Declarations.Schemes(new Dictionary<string, string>()));
        Assert.Equal("bad_url_scheme", Assert.Throws<CliException>(() => Declarations.Schemes(Project("9lives"))).Code);
        Assert.Equal("bad_url_scheme", Assert.Throws<CliException>(() => Declarations.Schemes(Project("my app"))).Code);
        Assert.Equal("bad_url_scheme", Assert.Throws<CliException>(() => Declarations.Schemes(Project("https"))).Code);
        Assert.Equal("bad_url_scheme", Assert.Throws<CliException>(() => Declarations.Schemes(Project("a;MailTo"))).Code);
    }

    [Fact]
    public void UsageNamesAreChecked()
    {
        var usage = Declarations.Usage(Project());
        Assert.Equal("Scans your badge.", usage["Camera"]);
        Assert.Equal("Finds a room.", usage["Location"]);
        Assert.Equal("bad_permission", Assert.Throws<CliException>(() => Declarations.Usage(Project(usage: "Contacts=x"))).Code);
    }

    [Fact]
    public void ADesktopEntryDeclaresItsSchemes()
    {
        var text = Installer.DesktopEntry("org.example.Demo", Project(), "/opt/demo/demo", hasIcon: false);
        Assert.Contains("MimeType=x-scheme-handler/myapp;x-scheme-handler/other;\n", text, StringComparison.Ordinal);
        Assert.Contains("Exec=/opt/demo/demo %U", text, StringComparison.Ordinal);
        Assert.Equal(["myapp", "other"], Declarations.SchemesOfDesktopEntry(text));
        Assert.DoesNotContain("MimeType", Installer.DesktopEntry("org.example.Demo", new Dictionary<string, string>(), "/opt/demo/demo", false), StringComparison.Ordinal);
    }

    [Fact]
    public void TheUserDefaultsAreEditedAndRestoredWithoutTouchingOthers()
    {
        var path = Path.Combine(_dir, "mimeapps.list");
        File.WriteAllText(path, "[Default Applications]\ntext/html=browser.desktop;\nx-scheme-handler/myapp=old.desktop;\n\n[Added Associations]\nx-scheme-handler/other=org.example.Demo.desktop;keep.desktop;\n");
        Declarations.SetLinuxDefaults(path, "org.example.Demo.desktop", ["x-scheme-handler/myapp", "x-scheme-handler/fresh"]);
        var text = File.ReadAllText(path);
        Assert.Contains("x-scheme-handler/myapp=org.example.Demo.desktop;", text, StringComparison.Ordinal);
        Assert.Contains("x-scheme-handler/fresh=org.example.Demo.desktop;", text, StringComparison.Ordinal);
        Assert.Contains("text/html=browser.desktop;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("old.desktop", text, StringComparison.Ordinal);

        Assert.True(Declarations.RemoveLinuxDefaults(path, "org.example.Demo.desktop"));
        text = File.ReadAllText(path);
        Assert.DoesNotContain("org.example.Demo.desktop", text, StringComparison.Ordinal);
        Assert.Contains("x-scheme-handler/other=keep.desktop;", text, StringComparison.Ordinal);
        Assert.Contains("text/html=browser.desktop;", text, StringComparison.Ordinal);
        Assert.False(Declarations.RemoveLinuxDefaults(path, "org.example.Demo.desktop"));
    }

    [Fact]
    public void ThePropertyListsCarrySchemesAndUsageStrings()
    {
        var mac = XDocument.Parse(MacInstaller.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", false, Declarations.Schemes(Project()), Declarations.Usage(Project())));
        var text = mac.ToString();
        Assert.Contains("CFBundleURLTypes", text, StringComparison.Ordinal);
        Assert.Contains("<string>myapp</string>", text, StringComparison.Ordinal);
        Assert.Contains("NSCameraUsageDescription", text, StringComparison.Ordinal);
        Assert.Contains("Scans your badge.", text, StringComparison.Ordinal);
        Assert.Contains("NSLocationWhenInUseUsageDescription", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CFBundleURLTypes", MacInstaller.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", false), StringComparison.Ordinal);

        var ios = XDocument.Parse(Ios.IosBundler.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", "all", true, false, "iphonesimulator", "27.1", "15.0", false, Declarations.Schemes(Project()), Declarations.Usage(Project()))).ToString();
        Assert.Contains("CFBundleURLSchemes", ios, StringComparison.Ordinal);
        Assert.Contains("NSCameraUsageDescription", ios, StringComparison.Ordinal);
    }

    [Fact]
    public void LocationAndBiometricsDeclareWhatAndroidAndApplePlatformsNeed()
    {
        var usage = new Dictionary<string, string> { ["Location"] = "", ["Biometrics"] = "Confirms it is you." };
        var android = Declarations.AndroidPermissions(usage).ToArray();
        Assert.Contains("android.permission.ACCESS_FINE_LOCATION", android);
        Assert.Contains("android.permission.ACCESS_COARSE_LOCATION", android);
        Assert.Contains("android.permission.USE_BIOMETRIC", android);
        Assert.Contains(Declarations.PlistUsage(usage), e => e.Key == "NSFaceIDUsageDescription" && e.Text == "Confirms it is you.");
    }

    [Fact]
    public void TheAndroidManifestGetsIntentFiltersAndPermissionsOnce()
    {
        var usage = Declarations.Usage(Project());
        var manifest = AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false,
            ["android.permission.CAMERA", .. Declarations.AndroidPermissions(usage)], "unspecified", false, Declarations.Schemes(Project()));
        var doc = XDocument.Parse(manifest);
        XNamespace android = "http://schemas.android.com/apk/res/android";
        Assert.Equal(["myapp", "other"], doc.Descendants("data").Select(d => (string?)d.Attribute(android + "scheme")).ToArray());
        Assert.Single(doc.Descendants("uses-permission"), e => (string?)e.Attribute(android + "name") == "android.permission.CAMERA");
        Assert.Contains(doc.Descendants("uses-permission"), e => (string?)e.Attribute(android + "name") == "android.permission.ACCESS_FINE_LOCATION");
        Assert.Contains(doc.Descendants("action"), e => (string?)e.Attribute(android + "name") == "android.intent.action.VIEW");
    }

    [Fact]
    public void TheFirebaseAdapterTakesTheMessagesSoTheManifestHasNoReceiverOfOurs()
    {
        Assert.True(Declarations.Firebase(new Dictionary<string, string> { ["OnePlatformFirebase"] = "true" }));
        Assert.False(Declarations.Firebase(new Dictionary<string, string>()));

        var manifest = AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false, [], "unspecified", false, null, push: true, firebase: true);
        var doc = XDocument.Parse(manifest);
        XNamespace android = "http://schemas.android.com/apk/res/android";
        Assert.Empty(doc.Descendants("receiver"));
        Assert.Single(doc.Descendants("uses-permission"), e => (string?)e.Attribute(android + "name") == "com.google.android.c2dm.permission.RECEIVE");
        Assert.Single(doc.Descendants("uses-permission"), e => (string?)e.Attribute(android + "name") == "android.permission.POST_NOTIFICATIONS");
        Assert.Single(doc.Descendants("queries"));
    }

    [Fact]
    public void PushAddsTheReceiverPermissionsEntitlementAndBackgroundMode()
    {
        var on = new Dictionary<string, string> { ["OneAppPush"] = "true" };
        Assert.True(Declarations.Push(on));
        Assert.False(Declarations.Push(new Dictionary<string, string>()));

        var manifest = AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false, [], "unspecified", false, null, push: true);
        var doc = XDocument.Parse(manifest);
        XNamespace android = "http://schemas.android.com/apk/res/android";
        Assert.Single(doc.Descendants("uses-permission"), e => (string?)e.Attribute(android + "name") == "com.google.android.c2dm.permission.RECEIVE");
        var receiver = Assert.Single(doc.Descendants("receiver"));
        Assert.Equal("dev.oneplatform.OnePlatformPushReceiver", (string?)receiver.Attribute(android + "name"));
        Assert.Equal("com.google.android.c2dm.permission.SEND", (string?)receiver.Attribute(android + "permission"));
        Assert.Equal("org.example.demo", (string?)receiver.Descendants("category").Single().Attribute(android + "name"));
        Assert.Single(doc.Descendants("queries"));
        Assert.DoesNotContain("receiver", AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false, [], "unspecified", false), StringComparison.Ordinal);

        var plist = Ios.IosBundler.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", "all", true, false, "iphonesimulator", "27.1", "15.0", false, push: true);
        Assert.Contains("remote-notification", plist, StringComparison.Ordinal);
        Assert.DoesNotContain("UIBackgroundModes", Ios.IosBundler.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", "all", true, false, "iphonesimulator", "27.1", "15.0", false), StringComparison.Ordinal);
        Assert.Contains("<key>aps-environment</key><string>development</string>", Ios.IosBundler.SimulatorEntitlements("org.example.Demo", push: true), StringComparison.Ordinal);
        Assert.DoesNotContain("aps-environment", Ios.IosBundler.SimulatorEntitlements("org.example.Demo"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMsixManifestRegistersTheProtocols()
    {
        var m = new MsixManifest("org.example.Demo", "CN=Example Test", "1.0.0.0", "x64", "Demo", "Example", "Demo", "demo.exe", "Assets/Logo.png", ["myapp", "other"]);
        var doc = XDocument.Parse(MsixPackage.Manifest(m));
        XNamespace uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
        Assert.Equal(["myapp", "other"], doc.Descendants(uap + "Protocol").Select(p => (string?)p.Attribute("Name")).ToArray());
        Assert.Empty(XDocument.Parse(MsixPackage.Manifest(m with { UrlSchemes = null })).Descendants(uap + "Protocol"));
    }

    [Fact]
    public async Task ProjectItemsFoldIntoTheProperties()
    {
        var project = Path.Combine(_dir, "demo.csproj");
        File.WriteAllText(project, """
            <Project>
              <PropertyGroup><OneAppId>org.example.Demo</OneAppId><OneAppUrlSchemes>first</OneAppUrlSchemes></PropertyGroup>
              <ItemGroup>
                <OneAppUrlScheme Include="second" />
                <OneAppPermissionUsage Include="Camera" Description="Scans your badge." />
              </ItemGroup>
            </Project>
            """);
        var p = await Installer.ReadProperties(project);
        Assert.Equal(["first", "second"], Declarations.Schemes(p));
        Assert.Equal("Scans your badge.", Declarations.Usage(p)["Camera"]);
    }
}
