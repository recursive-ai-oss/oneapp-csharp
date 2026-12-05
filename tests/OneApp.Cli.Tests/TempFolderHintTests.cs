using OneApp.Cli;

namespace OneApp.Cli.Tests;

/// <summary>Tests that change process-wide environment variables, so they run alone rather than beside other test classes.</summary>
[CollectionDefinition(nameof(ProcessEnvironment), DisableParallelization = true)]
public sealed class ProcessEnvironment;

// TMPDIR is process-wide: while this test points it at a folder that does not exist, any other class creating a temporary
// folder would fail, so the collection keeps it from running in parallel with them.
[Collection(nameof(ProcessEnvironment))]
public sealed class TempFolderHintTests
{
    [Fact]
    public void ATempFolderWithASpaceIsNamedAsTheCauseOfAMissingLinker()
    {
        // The failure is MSBuild's script runner on Linux and macOS; Windows runs the same publish without it, so it gets no hint.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The temp-folder hint applies to Linux and macOS only.");
        var old = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            Environment.SetEnvironmentVariable("TMPDIR", "/tmp/a folder/");
            Assert.Contains("TMPDIR", Installer.TempSpaceHint(), StringComparison.Ordinal);
            Environment.SetEnvironmentVariable("TMPDIR", "/tmp/nospace/");
            Assert.Equal("", Installer.TempSpaceHint());
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMPDIR", old);
        }
    }
}
