using OneApp.Cli;

namespace OneApp.Cli.Tests;

/// <summary>The Firebase values a project gives at build time reach the package as the string resources Firebase starts from.</summary>
public sealed class FirebaseValuesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-firebase-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Json = """
        {
          "project_info": { "project_number": "123456789012", "project_id": "demo-project", "storage_bucket": "demo-project.firebasestorage.app" },
          "client": [
            { "client_info": { "mobilesdk_app_id": "1:123456789012:android:other", "android_client_info": { "package_name": "org.example.other" } }, "api_key": [ { "current_key": "other-key" } ] },
            { "client_info": { "mobilesdk_app_id": "1:123456789012:android:aaa", "android_client_info": { "package_name": "org.example.demo" } }, "api_key": [ { "current_key": "AIzaDemo" } ] }
          ]
        }
        """;

    private string Write(string text)
    {
        var path = Path.Combine(_dir, "google-services.json");
        File.WriteAllText(path, text);
        return "google-services.json";
    }

    private FirebaseValues? Read(Dictionary<string, string> p) => FirebaseValues.Read(p, _dir, "org.example.demo");

    [Fact]
    public void AFileGivesTheClientOfThePackage()
    {
        var v = Read(new() { [FirebaseValues.ConfigProperty] = Write(Json) })!;
        Assert.Equal(("1:123456789012:android:aaa", "AIzaDemo", "demo-project", "123456789012"), (v.ApplicationId, v.ApiKey, v.ProjectId, v.SenderId));
        var xml = v.ToResourceXml();
        Assert.Contains("name=\"google_app_id\"", xml);
        Assert.Contains("name=\"gcm_defaultSenderId\"", xml);
        Assert.Contains("name=\"google_storage_bucket\"", xml);
    }

    [Fact]
    public void PropertiesOverrideTheFileAndTheSenderComesFromTheApplicationId()
    {
        var v = Read(new() { [FirebaseValues.ApplicationIdProperty] = "1:555:android:zzz", [FirebaseValues.ApiKeyProperty] = "k", [FirebaseValues.ProjectIdProperty] = "p" })!;
        Assert.Equal("555", v.SenderId);
        var over = Read(new() { [FirebaseValues.ConfigProperty] = Write(Json), [FirebaseValues.ApiKeyProperty] = "mine" })!;
        Assert.Equal("mine", over.ApiKey);
        Assert.Equal("demo-project", over.ProjectId);
    }

    [Fact]
    public void NoValuesIsNull()
    {
        Assert.Null(Read([]));
        Assert.Null(Read(new() { [FirebaseValues.ApiKeyProperty] = "  " }));
    }

    [Fact]
    public void PartialValuesAreAnError()
    {
        var e = Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ApiKeyProperty] = "k" }));
        Assert.Equal("firebase_values_incomplete", e.Code);
        Assert.Contains(FirebaseValues.ProjectIdProperty, e.Message);
    }

    [Fact]
    public void MalformedInputIsATypedError()
    {
        Assert.Equal("firebase_config_missing", Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ConfigProperty] = "nope.json" })).Code);
        Assert.Equal("firebase_config_malformed", Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ConfigProperty] = Write("{ not json") })).Code);
        Assert.Equal("firebase_config_malformed", Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ConfigProperty] = Write("""{"client": 3}""") })).Code);
        Assert.Equal("firebase_config_package", Assert.Throws<CliException>(() => FirebaseValues.Read(new Dictionary<string, string> { [FirebaseValues.ConfigProperty] = Write(Json) }, _dir, "org.example.absent")).Code);
        Assert.Equal("firebase_values_malformed", Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ApplicationIdProperty] = "1:1:android:a b", [FirebaseValues.ApiKeyProperty] = "k", [FirebaseValues.ProjectIdProperty] = "p" })).Code);
        Assert.Equal("firebase_values_malformed", Assert.Throws<CliException>(() => Read(new() { [FirebaseValues.ApplicationIdProperty] = "app", [FirebaseValues.ApiKeyProperty] = "@k", [FirebaseValues.ProjectIdProperty] = "p", [FirebaseValues.SenderIdProperty] = "1" })).Code);
    }

    [Fact]
    public void ResourceXmlEscapesValues()
    {
        var xml = new FirebaseValues("1:1:android:a", "a&b<c", "p", "1", null).ToResourceXml();
        Assert.Contains("a&amp;b&lt;c", xml);
        Assert.DoesNotContain("google_storage_bucket", xml);
        System.Xml.Linq.XDocument.Parse(xml);
    }
}
