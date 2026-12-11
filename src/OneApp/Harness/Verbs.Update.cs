using OneApp.Update;

namespace OneApp.Harness;

// The in-app updater's state, and the three steps started from outside (they run in the background; poll 'update' to see them finish).
internal sealed partial class Verbs
{
    private Verb UpdateVerb => new("update",
        "Reports the in-app updater: {available (false when the app has no updater), state, currentVersion, kind, managedBy, manifestUrl, hasPublicKey, progress, offer{version, notes, size}, error{code, message}}. "
        + "'action' starts a step in the background and returns at once: 'check' fetches and verifies the manifest, 'download' fetches the offered file and checks its size and hash, 'apply' installs it and restarts the app. Poll this verb to see the state change.",
        Schema(Props(OneOf("action", "A step to start.", "check", "download", "apply"))), true,
        a =>
        {
            var updater = _host.Updater;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            if (updater is null)
            {
                w.WriteBoolean("available", false);
                w.WriteEndObject();
                return new VerbResult(o.Finish());
            }

            if (a.Choice("action", "check", "download", "apply") is { } action)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        switch (action)
                        {
                            case "check":
                                await updater.CheckAsync().ConfigureAwait(false);
                                break;
                            case "download":
                                await updater.DownloadAsync().ConfigureAwait(false);
                                break;
                            default:
                                await updater.ApplyAsync().ConfigureAwait(false);
                                break;
                        }
                    }
                    catch (UpdateException)
                    {
                        // The error is in the updater's state, which this verb reports.
                    }
                });
            }

            w.WriteBoolean("available", true);
            w.WriteString("state", updater.State.ToString().ToLowerInvariant());
            w.WriteString("currentVersion", updater.CurrentVersion);
            w.WriteString("kind", updater.Kind.ToString());
            w.WriteString("managedBy", updater.ManagedBy);
            w.WriteString("manifestUrl", updater.ManifestUrl);
            w.WriteBoolean("hasPublicKey", !string.IsNullOrEmpty(updater.PublicKey));
            w.WriteNumber("progress", updater.Progress);
            if (updater.Available is { } offer)
            {
                w.WriteStartObject("offer");
                w.WriteString("version", offer.Version);
                w.WriteString("notes", offer.Notes);
                w.WriteNumber("size", offer.Size);
                w.WriteEndObject();
            }

            if (updater.LastError is { } e)
            {
                w.WriteStartObject("error");
                w.WriteString("code", e.Error.ToString());
                w.WriteString("message", e.Message);
                w.WriteEndObject();
            }

            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
