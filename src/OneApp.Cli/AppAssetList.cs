namespace OneApp.Cli;

/// <summary>
/// The files a publish marked as app assets (<c>OneAppAsset</c> items in the project), read from the <c>oneapp-assets.txt</c> the build writes next to the
/// published files: one path per line, relative to the published folder.
/// </summary>
internal static class AppAssetList
{
    /// <summary>The list's file name inside a published folder.</summary>
    internal const string FileName = "oneapp-assets.txt";

    /// <summary>
    /// Reads the list: (name inside the app's folder, file on disk). Nothing when the publish marked none. A name that is absolute or climbs out of the
    /// folder, or a file the publish does not have, is an error.
    /// </summary>
    internal static List<(string Name, string File)> Read(string publishDir)
    {
        var result = new List<(string, string)>();
        var listed = Path.Combine(publishDir, FileName);
        if (!File.Exists(listed))
        {
            return result;
        }

        var root = Path.GetFullPath(publishDir) + Path.DirectorySeparatorChar;
        foreach (var line in File.ReadAllLines(listed))
        {
            var name = line.Trim().Replace('\\', '/');
            if (name.Length == 0)
            {
                continue;
            }

            if (name[0] == '/' || name.Split('/').Any(part => part is "" or "." or ".."))
            {
                throw new CliException("bad_asset", $"The asset '{name}' is not a path inside the app's folder.", 2);
            }

            var file = Path.GetFullPath(Path.Combine(publishDir, name));
            if (!file.StartsWith(root, StringComparison.Ordinal) || !File.Exists(file))
            {
                throw new CliException("asset_missing", $"The asset '{name}' was not found in the publish folder.", 1);
            }

            result.Add((name, file));
        }

        return result;
    }
}
