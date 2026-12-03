using OneApp.Browser.Internal;
using Xunit;

namespace OneApp.Browser.Tests;

public sealed class DiagnosticsTests
{
    [Fact]
    public void AnEventForANodeWithoutAListenerIsDroppedSilently()
    {
        var output = new StringWriter();
        ContextDiagnostics.Report("No listener for 'keydown' on node 12; event dropped.", output);
        Assert.Equal("", output.ToString());
    }

    [Fact]
    public void OtherDiagnosticsStillReachTheConsole()
    {
        var output = new StringWriter();
        ContextDiagnostics.Report("something else", output);
        Assert.Contains("OneApp.Browser: something else", output.ToString());
    }
}
