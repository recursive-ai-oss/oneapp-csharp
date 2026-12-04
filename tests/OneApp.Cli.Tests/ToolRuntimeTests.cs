using System.Text.Json;

namespace OneApp.Cli.Tests;

/// <summary>The packed tool must start on a machine that has only a newer .NET major version.</summary>
public sealed class ToolRuntimeTests
{
    [Fact]
    public void TheToolRollsForwardToANewerMajorRuntimeAndNeedsOnlyTheFirstPatch()
    {
        var config = Path.Combine(AppContext.BaseDirectory, "oneapp.runtimeconfig.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(config));
        var options = doc.RootElement.GetProperty("runtimeOptions");

        Assert.Equal("Major", options.GetProperty("rollForward").GetString());
        var version = options.GetProperty("framework").GetProperty("version").GetString()!;
        Assert.EndsWith(".0.0", version, StringComparison.Ordinal);
    }
}
