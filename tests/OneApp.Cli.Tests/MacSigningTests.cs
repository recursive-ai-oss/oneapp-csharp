using OneApp.Cli;

namespace OneApp.Cli.Tests;

public sealed class MacSigningTests
{
    [Fact]
    public void AdHocAddsNoHardenedRuntime()
    {
        Assert.Empty(MacSigning.IdentityOptions(MacSigning.AdHoc, null));
    }

    [Fact]
    public void ADeveloperIdentityGetsTheHardenedRuntimeAndATimestamp()
    {
        var options = MacSigning.IdentityOptions("Developer ID Application: Example (ABCDE12345)", "/tmp/e.plist");
        Assert.Equal(["--options", "runtime", "--timestamp", "--entitlements", "/tmp/e.plist"], options);
    }

    [Fact]
    public void ManagedEntitlementsAreAWellFormedPlistWithTheThreeRuntimeKeys()
    {
        var doc = System.Xml.Linq.XDocument.Parse(MacSigning.ManagedEntitlements.Replace("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">", ""));
        var keys = doc.Descendants("key").Select(k => k.Value).ToList();
        Assert.Equal(["com.apple.security.cs.allow-jit", "com.apple.security.cs.allow-unsigned-executable-memory", "com.apple.security.cs.disable-library-validation"], keys);
    }
}
