using OneApp.Cli.Ios;

namespace OneApp.Cli.Tests;

public sealed class IosTests
{
    // A decoded provisioning profile reduced to the keys the signing step reads. The certificate is a throwaway self-signed one.
    private static string Profile(string appId, bool debug) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
          <key>Name</key><string>Example dev</string>
          <key>TeamIdentifier</key><array><string>ABCDE12345</string></array>
          <key>ExpirationDate</key><date>2099-01-01T00:00:00Z</date>
          <key>ProvisionedDevices</key><array><string>ABCDEF0123456789</string></array>
          <key>Entitlements</key><dict>
            <key>application-identifier</key><string>ABCDE12345.{appId}</string>
            <key>get-task-allow</key><{(debug ? "true" : "false")}/>
          </dict>
        </dict></plist>
        """;

    [Fact]
    public void ExtraPublishArgumentsKeepAQuotedPathWithSpacesInOnePiece()
    {
        Assert.Equal(["-p:A=1", "-p:Feed=/Users/me/Library/Application Support/feed", "-p:B=2"], IosBundler.SplitArguments("-p:A=1  -p:Feed=\"/Users/me/Library/Application Support/feed\" -p:B=2"));
        Assert.Empty(IosBundler.SplitArguments("   "));
    }

    [Fact]
    public void AWildcardProfileCoversAppsUnderItsPrefixOnly()
    {
        var p = IosProfile.Parse("x.mobileprovision", Profile("com.example.*", true));
        Assert.True(p.Covers("com.example.notes"));
        Assert.False(p.Covers("com.other.notes"));
        Assert.False(p.Covers("com.example"));
        Assert.Equal("ABCDE12345", p.Team);
        Assert.True(p.GetTaskAllow);
        Assert.Contains("abcdef0123456789", p.Devices);
    }

    [Fact]
    public void AnExplicitProfileCoversOneApp()
    {
        var p = IosProfile.Parse("x.mobileprovision", Profile("com.example.notes", false));
        Assert.True(p.Covers("com.example.notes"));
        Assert.False(p.Covers("com.example.other"));
        Assert.False(p.GetTaskAllow);
    }

    [Fact]
    public void EntitlementsNameTheBundleNotTheWildcard()
    {
        var p = IosProfile.Parse("x.mobileprovision", Profile("com.example.*", true));
        var text = p.Entitlements("com.example.notes");
        Assert.Contains("<string>ABCDE12345.com.example.notes</string>", text);
        Assert.Contains("<key>get-task-allow</key><true/>", text);
        Assert.DoesNotContain("*", text);
    }

    [Fact]
    public void PushEntitlementFollowsTheProfile()
    {
        var p = IosProfile.Parse("x.mobileprovision", Profile("com.example.*", true));
        Assert.DoesNotContain("aps-environment", p.Entitlements("com.example.notes"), StringComparison.Ordinal);
        Assert.Contains("<key>aps-environment</key><string>development</string>", p.Entitlements("com.example.notes", push: true), StringComparison.Ordinal);
        Assert.Contains("<key>aps-environment</key><string>production</string>", (p with { GetTaskAllow = false }).Entitlements("com.example.notes", push: true), StringComparison.Ordinal);
        Assert.Contains("<string>production</string>", (p with { ApsEnvironment = "production" }).Entitlements("com.example.notes", push: true), StringComparison.Ordinal);
    }

    [Fact]
    public void ABundleVersionKeepsUpToThreeNumbers()
    {
        Assert.Equal("1.2.3", IosBundler.BundleVersion("1.2.3-beta.4"));
        Assert.Equal("2.0", IosBundler.BundleVersion("2.0"));
        Assert.Equal("1.0.0", IosBundler.BundleVersion("preview"));
    }

    [Fact]
    public void TheInfoPlistNamesTheSceneDelegateAndOnlyAskForLocalNetworkInADevelopmentBuild()
    {
        var dev = IosBundler.InfoPlist("com.example.notes", "Notes", "Notes", "1.0", "all", simulator: true, harness: true, "iphonesimulator", "27.1", "15.0", hasIcon: true);
        var release = IosBundler.InfoPlist("com.example.notes", "Notes", "Notes", "1.0", "portrait", simulator: false, harness: false, "iphoneos", "27.1", "15.0", hasIcon: false);
        _ = System.Xml.Linq.XDocument.Parse(dev.Replace("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">", ""));
        Assert.Contains("OnePlatformSceneDelegate", dev);
        Assert.Contains("NSLocalNetworkUsageDescription", dev);
        Assert.Contains("CFBundleIcons", dev);
        Assert.DoesNotContain("NSLocalNetworkUsageDescription", release);
        Assert.DoesNotContain("CFBundleIcons", release);
        Assert.Contains("<key>UIRequiresFullScreen</key><true/>", release);
    }

    [Fact]
    public void SimulatorsAreReadFromTheListing()
    {
        const string json = """{"devices":{"com.apple.CoreSimulator.SimRuntime.iOS-27-1":[{"udid":"U1","name":"iPhone 18 Pro","state":"Booted"}],"com.apple.CoreSimulator.SimRuntime.tvOS-27-1":[{"udid":"U2","name":"Apple TV","state":"Shutdown"}]}}""";
        var all = IosCommands.ParseSimulators(json);
        Assert.Equal("U1", Assert.Single(all).Udid);
    }

    [Fact]
    public void AConnectRequestPutsThePortInNetworkByteOrder()
    {
        var xml = UsbMux.ConnectRequest(7, 0x1234);
        Assert.Contains("<key>DeviceID</key><integer>7</integer>", xml);
        Assert.Contains($"<key>PortNumber</key><integer>{0x3412}</integer>", xml);
        var packet = UsbMux.Packet(9, xml);
        Assert.Equal((uint)packet.Length, BitConverter.ToUInt32(packet, 0));
        Assert.Equal(1u, BitConverter.ToUInt32(packet, 4));
        Assert.Equal(8u, BitConverter.ToUInt32(packet, 8));
        Assert.Equal(9u, BitConverter.ToUInt32(packet, 12));
    }

    [Fact]
    public async Task ADeviceListIsReadAndAnOversizedReplyIsRefused()
    {
        const string list = "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>DeviceList</key><array><dict><key>DeviceID</key><integer>3</integer><key>Properties</key><dict><key>SerialNumber</key><string>abc</string></dict></dict></array></dict></plist>";
        var body = System.Text.Encoding.UTF8.GetBytes(list);
        var packet = new byte[16 + body.Length];
        BitConverter.TryWriteBytes(packet.AsSpan(0), (uint)packet.Length);
        body.CopyTo(packet, 16);
        var dict = await UsbMux.ReadReplyAsync(new MemoryStream(packet), CancellationToken.None);
        var device = UsbMux.Value(dict, "DeviceList")!.Elements("dict").Single();
        Assert.Equal("3", UsbMux.Value(device, "DeviceID")!.Value);

        var bad = new byte[16];
        BitConverter.TryWriteBytes(bad.AsSpan(0), uint.MaxValue);
        var ex = await Assert.ThrowsAsync<CliException>(() => UsbMux.ReadReplyAsync(new MemoryStream(bad), CancellationToken.None));
        Assert.Equal("usbmux_protocol", ex.Code);
    }

    [Fact]
    public void ADeviceLaunchPutsDevicectlOptionsFirstAndTheBundleIdThenTheAppArguments()
    {
        var line = IosCommands.DeviceLaunchArguments("DEV", "dev.example.app", ["--environment-variables", "{\"A\":\"1\"}", "--console", "run", "--mode", "fast"]);
        Assert.Equal(["devicectl", "device", "process", "launch", "--device", "DEV", "--terminate-existing", "--environment-variables", "{\"A\":\"1\"}", "--console", "dev.example.app", "run", "--mode", "fast"], line);
        Assert.Equal(["devicectl", "device", "process", "launch", "--device", "DEV", "--terminate-existing", "dev.example.app"], IosCommands.DeviceLaunchArguments("DEV", "dev.example.app", []));
        Assert.Equal("dev.example.app", IosCommands.DeviceLaunchArguments("DEV", "dev.example.app", ["one", "--two"])[7]);
    }

    [Fact]
    public void ASimulatorAppCarriesItsBundleIdAsApplicationIdentifierAndKeychainGroup()
    {
        var plist = System.Xml.Linq.XDocument.Parse(IosBundler.SimulatorEntitlements("dev.example.a&b"), System.Xml.Linq.LoadOptions.None);
        var dict = plist.Root!.Element("dict")!;
        Assert.Equal("dev.example.a&b", dict.Elements("string").Single().Value);
        Assert.Equal("dev.example.a&b", dict.Element("array")!.Element("string")!.Value);
    }
}
