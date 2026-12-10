namespace OneApp.Tests;

public sealed class AppTraceTests
{
    [Theory]
    [InlineData(null, "None")]
    [InlineData("", "None")]
    [InlineData("input", "Input")]
    [InlineData("Autofill", "Autofill")]
    [InlineData("input, autofill", "All")]
    [InlineData("all", "All")]
    [InlineData("nonsense,input", "Input")]
    public void TheSettingNamesTheAreasToReport(string? setting, string expected) => Assert.Equal(expected, AppTrace.Parse(setting).ToString());
}
