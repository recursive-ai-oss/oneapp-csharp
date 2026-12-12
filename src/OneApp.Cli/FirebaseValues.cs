using System.Text.Json;
using System.Xml.Linq;

namespace OneApp.Cli;

/// <summary>
/// The Firebase project's values for an Android app, given once at build time. Firebase starts itself, before any app code runs, from string resources
/// named <c>google_app_id</c>, <c>google_api_key</c>, <c>gcm_defaultSenderId</c>, <c>project_id</c> and <c>google_storage_bucket</c>; a process started by
/// a message for a stopped app has nothing else to start from. The packager writes them into the package from these project properties:
/// <c>OneAppFirebaseConfig</c> (the path of the project's <c>google-services.json</c>, relative to the project) and/or <c>OneAppFirebaseApplicationId</c>,
/// <c>OneAppFirebaseApiKey</c>, <c>OneAppFirebaseProjectId</c>, <c>OneAppFirebaseSenderId</c> (each overrides the file's value).
/// </summary>
internal sealed record FirebaseValues(string ApplicationId, string ApiKey, string ProjectId, string SenderId, string? StorageBucket)
{
    internal const string ConfigProperty = "OneAppFirebaseConfig";
    internal const string ApplicationIdProperty = "OneAppFirebaseApplicationId";
    internal const string ApiKeyProperty = "OneAppFirebaseApiKey";
    internal const string ProjectIdProperty = "OneAppFirebaseProjectId";
    internal const string SenderIdProperty = "OneAppFirebaseSenderId";

    /// <summary>The project properties this reads, for the evaluation that fetches them.</summary>
    internal static readonly string[] Properties = [ConfigProperty, ApplicationIdProperty, ApiKeyProperty, ProjectIdProperty, SenderIdProperty];

    /// <summary>
    /// Reads the values from the project's properties. Returns null when none is given (the app then needs them at run time, in <c>PushConfiguration</c>),
    /// and throws a <see cref="CliException"/> for a file that is missing or not a <c>google-services.json</c>, for a file with no client for the app's package,
    /// and for values that are given only in part.
    /// </summary>
    /// <param name="p">The evaluated project properties.</param>
    /// <param name="projectDir">The project's folder, which a relative config path is taken from.</param>
    /// <param name="package">The Android package name, which picks the client in a file that lists several.</param>
    internal static FirebaseValues? Read(IReadOnlyDictionary<string, string> p, string projectDir, string package)
    {
        static string? Get(IReadOnlyDictionary<string, string> p, string key) => p.GetValueOrDefault(key)?.Trim() is { Length: > 0 } v ? v : null;

        string? appId = null, apiKey = null, project = null, sender = null, bucket = null;
        if (Get(p, ConfigProperty) is { } config)
        {
            var path = Path.GetFullPath(Path.Combine(projectDir, config));
            if (!File.Exists(path))
            {
                throw new CliException("firebase_config_missing", $"{ConfigProperty} points at '{path}', which does not exist. Download google-services.json from the Firebase console (Project settings, Your apps).", 2);
            }

            (appId, apiKey, project, sender, bucket) = ReadFile(path, package);
        }

        appId = Get(p, ApplicationIdProperty) ?? appId;
        apiKey = Get(p, ApiKeyProperty) ?? apiKey;
        project = Get(p, ProjectIdProperty) ?? project;
        sender = Get(p, SenderIdProperty) ?? sender;
        if (appId is null && apiKey is null && project is null && sender is null)
        {
            return null;
        }

        // The app id is "1:<project number>:android:<hash>"; the project number is the sender id.
        if (sender is null && appId is not null)
        {
            var parts = appId.Split(':');
            if (parts.Length == 4 && parts[1].Length > 0 && parts[1].All(char.IsAsciiDigit))
            {
                sender = parts[1];
            }
        }

        var missing = new List<string>();
        if (appId is null) { missing.Add(ApplicationIdProperty + " (mobilesdk_app_id)"); }
        if (apiKey is null) { missing.Add(ApiKeyProperty + " (current_key)"); }
        if (project is null) { missing.Add(ProjectIdProperty + " (project_id)"); }
        if (sender is null) { missing.Add(SenderIdProperty + " (project_number)"); }
        if (missing.Count > 0 || appId is null || apiKey is null || project is null || sender is null)
        {
            throw new CliException("firebase_values_incomplete", $"The Firebase values are given in part; missing: {string.Join(", ", missing)}. Give all of them, or point {ConfigProperty} at google-services.json.", 2);
        }

        if (appId.Any(char.IsWhiteSpace) || appId[0] is '@' or '?' || apiKey[0] is '@' or '?' || project[0] is '@' or '?' || apiKey.Any(char.IsWhiteSpace) || project.Any(char.IsWhiteSpace) || sender.Any(c => !char.IsAsciiDigit(c)))
        {
            throw new CliException("firebase_values_malformed", "A Firebase value has white space or a leading @ or ? in it, or the sender id is not the project number (digits only). Check them against google-services.json.", 2);
        }

        return new FirebaseValues(appId, apiKey, project, sender, bucket);
    }

    // The fields Firebase's own file format publishes: project_info (project_number, project_id, storage_bucket) and, per client, client_info.mobilesdk_app_id,
    // client_info.android_client_info.package_name and api_key[].current_key.
    private static (string? AppId, string? ApiKey, string? Project, string? Sender, string? Bucket) ReadFile(string path, string package)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 32 });
        }
        catch (JsonException e)
        {
            throw new CliException("firebase_config_malformed", $"'{path}' is not valid JSON: {e.Message}", 2);
        }

        using (doc)
        {
            static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
            static JsonElement Obj(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

            var root = doc.RootElement;
            var info = Obj(root, "project_info");
            if (root.ValueKind != JsonValueKind.Object || info.ValueKind != JsonValueKind.Object || Obj(root, "client").ValueKind != JsonValueKind.Array)
            {
                throw new CliException("firebase_config_malformed", $"'{path}' is not a google-services.json: it has no project_info and client list.", 2);
            }

            var names = new List<string>();
            foreach (var client in Obj(root, "client").EnumerateArray())
            {
                var clientInfo = Obj(client, "client_info");
                var name = Str(Obj(clientInfo, "android_client_info"), "package_name");
                if (name is not null)
                {
                    names.Add(name);
                }

                if (!string.Equals(name, package, StringComparison.Ordinal))
                {
                    continue;
                }

                string? key = null;
                if (Obj(client, "api_key").ValueKind == JsonValueKind.Array)
                {
                    key = Obj(client, "api_key").EnumerateArray().Select(k => Str(k, "current_key")).FirstOrDefault(k => k is not null);
                }

                return (Str(clientInfo, "mobilesdk_app_id"), key, Str(info, "project_id"), Str(info, "project_number"), Str(info, "storage_bucket"));
            }

            throw new CliException("firebase_config_package", $"'{path}' has no client for the package '{package}' (it lists: {(names.Count == 0 ? "none" : string.Join(", ", names))}). Register this package name in the Firebase console, or change OneAppId.", 2);
        }
    }

    /// <summary>The <c>values</c> resource file that carries these values into the package.</summary>
    internal string ToResourceXml()
    {
        var root = new XElement("resources");
        void Add(string name, string value) => root.Add(new XElement("string", new XAttribute("name", name), new XAttribute("translatable", "false"), value));
        Add("google_app_id", ApplicationId);
        Add("google_api_key", ApiKey);
        Add("gcm_defaultSenderId", SenderId);
        Add("project_id", ProjectId);
        if (StorageBucket is not null)
        {
            Add("google_storage_bucket", StorageBucket);
        }

        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + root.ToString();
    }
}
