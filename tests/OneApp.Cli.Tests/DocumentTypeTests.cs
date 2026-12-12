using System.Xml.Linq;
using OneApp.Cli;
using OneApp.Cli.Android;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

/// <summary>File types declared in a project reach each system's own declaration.</summary>
public sealed class DocumentTypeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-doctype-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // Own type, a type the system already knows, a viewer.
    private static Dictionary<string, string> Project(string types = ".Note\tapplication/x-demo-note\tDemo note\tEditor\t\t\n.txt\ttext/plain\tText\tViewer\t\t\n.dmo\tapplication/x-demo-other\t\t\t\t") => new()
    {
        [Declarations.DocumentTypesKey] = types,
        ["OneAppId"] = "org.example.Demo",
        ["OneAppName"] = "Demo",
    };

    [Fact]
    public void TypesAreParsedWithDefaults()
    {
        var t = Declarations.DocumentTypes(Project());
        Assert.Equal(["note", "txt", "dmo"], t.Select(d => d.Extension));
        Assert.True(t[0].Defines);
        Assert.True(t[0].Editor);
        Assert.False(t[1].Defines);
        Assert.False(t[1].Editor);
        Assert.Equal(".dmo file", t[2].Description);
        Assert.Equal("org.example.Demo.note", t[0].Uti);
        Assert.Equal("public.plain-text", t[1].Uti);
        Assert.Empty(Declarations.DocumentTypes(new Dictionary<string, string>()));
    }

    [Theory]
    [InlineData("..\tapplication/x-a")]
    [InlineData("a b\tapplication/x-a")]
    [InlineData(".a_b\tapplication/x-a")]
    [InlineData(".abcdefghijklmnopq\tapplication/x-a")]
    [InlineData(".a\t")]
    [InlineData(".a\tnotamime")]
    [InlineData(".a\ta/b/c")]
    [InlineData(".a\tapplication/x-a\tD\tOwner")]
    [InlineData(".a\tapplication/x-a\n.A\tapplication/x-b")]
    [InlineData(".a\timage/x-unknown")]
    public void BadDeclarationsFailWithAnId(string line) =>
        Assert.Equal("bad_document_type", Assert.Throws<CliException>(() => Declarations.DocumentTypes(Project(line))).Code);

    [Fact]
    public void ADesktopEntryListsTheMediaTypes()
    {
        var text = Installer.DesktopEntry("org.example.Demo", Project(), "/opt/demo/demo", hasIcon: false);
        Assert.Contains("MimeType=application/x-demo-note;text/plain;application/x-demo-other;\n", text, StringComparison.Ordinal);
        Assert.Contains("Exec=/opt/demo/demo %U", text, StringComparison.Ordinal);
        var both = Project();
        both[Declarations.SchemesProperty] = "demo";
        Assert.Contains("MimeType=x-scheme-handler/demo;application/x-demo-note;", Installer.DesktopEntry("org.example.Demo", both, "/opt/demo/demo", false), StringComparison.Ordinal);
    }

    [Fact]
    public void SharedMimeInfoDefinesOnlyTheAppsOwnTypes()
    {
        var xml = Declarations.SharedMimeInfo(Declarations.DocumentTypes(Project()));
        Assert.NotNull(xml);
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://www.freedesktop.org/standards/shared-mime-info";
        var types = doc.Root!.Elements(ns + "mime-type").ToList();
        Assert.Equal(["application/x-demo-note", "application/x-demo-other"], types.Select(t => (string?)t.Attribute("type")));
        Assert.Equal("*.note", (string?)types[0].Element(ns + "glob")!.Attribute("pattern"));
        Assert.Equal("Demo note", types[0].Element(ns + "comment")!.Value);
        Assert.Null(Declarations.SharedMimeInfo(Declarations.DocumentTypes(Project(".txt\ttext/plain"))));
        Assert.Equal(["application/x-demo-note", "application/x-demo-other"], AppImageInstaller.DefinedMimeTypes(xml));
        Assert.Empty(AppImageInstaller.DefinedMimeTypes("<!DOCTYPE x [<!ENTITY a 'b'>]><x/>"));
    }

    [Fact]
    public void OnlyOwnTypesBecomeDefaults()
    {
        var path = Path.Combine(_dir, "mimeapps.list");
        File.WriteAllText(path, "[Default Applications]\ntext/plain=editor.desktop;\n");
        var documents = Declarations.DocumentTypes(Project());
        Declarations.SetLinuxDefaults(path, "org.example.Demo.desktop", Declarations.LinuxDefaultMimes(["demo"], documents));
        var text = File.ReadAllText(path);
        Assert.Contains("application/x-demo-note=org.example.Demo.desktop;", text, StringComparison.Ordinal);
        Assert.Contains("x-scheme-handler/demo=org.example.Demo.desktop;", text, StringComparison.Ordinal);
        Assert.Contains("text/plain=editor.desktop;", text, StringComparison.Ordinal);
        Assert.True(Declarations.RemoveLinuxDefaults(path, "org.example.Demo.desktop"));
        Assert.DoesNotContain("Demo.desktop", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains("text/plain=editor.desktop;", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePropertyListsDeclareDocumentTypes()
    {
        var documents = Declarations.DocumentTypes(Project());
        var mac = XDocument.Parse(MacInstaller.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", false, null, null, documents)).ToString();
        Assert.Contains("CFBundleDocumentTypes", mac, StringComparison.Ordinal);
        Assert.Contains("<string>Viewer</string>", mac, StringComparison.Ordinal);
        Assert.Contains("UTExportedTypeDeclarations", mac, StringComparison.Ordinal);
        Assert.Contains("<string>org.example.Demo.note</string>", mac, StringComparison.Ordinal);
        Assert.Contains("<string>application/x-demo-note</string>", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("LSSupportsOpeningDocumentsInPlace", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("CFBundleDocumentTypes", MacInstaller.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", false), StringComparison.Ordinal);

        var ios = XDocument.Parse(Ios.IosBundler.InfoPlist("org.example.Demo", "Demo", "demo", "1.0", "all", true, false, "iphonesimulator", "27.1", "15.0", false, null, null, false, documents)).ToString();
        Assert.Contains("CFBundleDocumentTypes", ios, StringComparison.Ordinal);
        Assert.Contains("LSSupportsOpeningDocumentsInPlace", ios, StringComparison.Ordinal);
        Assert.Contains("UTExportedTypeDeclarations", ios, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAndroidManifestHasIntentFiltersAndKeepsGrants()
    {
        var documents = Declarations.DocumentTypes(Project());
        var manifest = AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false, [], "unspecified", false, documents: documents);
        var doc = XDocument.Parse(manifest);
        XNamespace a = "http://schemas.android.com/apk/res/android";
        var filters = doc.Descendants("intent-filter").ToList();
        var view = filters.Where(f => f.Descendants("action").Any(x => (string?)x.Attribute(a + "name") == "android.intent.action.VIEW")).ToList();
        Assert.Equal(6, view.Count);
        Assert.Contains(view, f => (string?)f.Element("data")!.Attribute(a + "scheme") == "content" && (string?)f.Element("data")!.Attribute(a + "mimeType") == "application/x-demo-note");
        Assert.Contains(filters, f => f.Descendants("action").Any(x => (string?)x.Attribute(a + "name") == "android.intent.action.SEND_MULTIPLE") && (string?)f.Element("data")!.Attribute(a + "mimeType") == "text/plain");
        Assert.Contains("oneplatform.persistOpenedDocuments", manifest, StringComparison.Ordinal);
        var plain = AndroidPackager.Manifest("org.example.demo", "Demo", "Demo", false, false, [], "unspecified", false);
        Assert.DoesNotContain("persistOpenedDocuments", plain, StringComparison.Ordinal);
        Assert.Single(XDocument.Parse(plain).Descendants("intent-filter"));
    }

    [Fact]
    public void TheMsixManifestRegistersTheFileTypes()
    {
        var m = new MsixManifest("org.example.Demo", "CN=Example Test", "1.0.0.0", "x64", "Demo", "Example", "Demo", "demo.exe", "Assets/Logo.png", null, Declarations.DocumentTypes(Project()));
        var doc = XDocument.Parse(MsixPackage.Manifest(m));
        XNamespace uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
        XNamespace uap3 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/3";
        var associations = doc.Descendants(uap3 + "FileTypeAssociation").ToList();
        Assert.All(associations, x => Assert.Equal("\"%1\"", (string?)x.Attribute("Parameters")));
        Assert.Equal(3, associations.Count);
        Assert.Equal(["ft1-note", "ft2-txt", "ft3-dmo"], associations.Select(x => (string?)x.Attribute("Name")));
        var type = associations[0].Descendants(uap + "FileType").Single();
        Assert.Equal(".note", type.Value);
        Assert.Equal("application/x-demo-note", (string?)type.Attribute("ContentType"));
        Assert.Empty(XDocument.Parse(MsixPackage.Manifest(m with { DocumentTypes = null })).Descendants(uap3 + "FileTypeAssociation"));
    }

    [Fact]
    public async Task ProjectItemsFoldIntoTheProperties()
    {
        var project = Path.Combine(_dir, "demo.csproj");
        File.WriteAllText(project, """
            <Project>
              <PropertyGroup><OneAppId>org.example.Demo</OneAppId></PropertyGroup>
              <ItemGroup>
                <OneAppDocumentType Include=".note" MimeType="application/x-demo-note" Description="Demo note" Role="Editor" />
              </ItemGroup>
            </Project>
            """);
        var p = await Installer.ReadProperties(project);
        var t = Assert.Single(Declarations.DocumentTypes(p));
        Assert.Equal(("note", "application/x-demo-note", "Demo note"), (t.Extension, t.MimeType, t.Description));
    }
}
