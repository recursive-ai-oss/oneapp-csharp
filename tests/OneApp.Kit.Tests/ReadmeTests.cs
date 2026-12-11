using System.Runtime.CompilerServices;

namespace OneApp.Kit.Tests;

/// <summary>The kit example in the package README is the component these tests mount.</summary>
public class ReadmeTests
{
    private static string Root([CallerFilePath] string path = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));

    [Fact]
    public void TheExampleIsTheTestedComponent()
    {
        string markup = File.ReadAllText(Path.Combine(Root(), "tests", "OneApp.Kit.Tests", "Hosts", "SignIn.html")).ReplaceLineEndings("\n").Trim();
        Assert.Contains(markup, File.ReadAllText(Path.Combine(Root(), "src", "OneApp.Kit", "PACKAGE.md")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains(markup, File.ReadAllText(Path.Combine(Root(), "docs", "kit.md")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExampleRendersAndTheButtonSubmits()
    {
        var page = new Page<SignIn>(new SignIn());
        Assert.Equal("Sign in", page.Q(".card-title").TextContent);
        page.Dom.Click("button");
        Assert.Equal(1, page.Component.Submitted);
    }

    [Theory]
    [InlineData("ContactsHost.html")]
    [InlineData("ContactsHost.cs")]
    [InlineData("ContactRow.html")]
    [InlineData("OrdersHost.html")]
    [InlineData("OrdersHost.cs")]
    public void TheLongListExamplesInTheKitDocsAreTheTestedHosts(string host)
    {
        string source = File.ReadAllText(Path.Combine(Root(), "tests", "OneApp.Kit.Tests", "Hosts", host)).ReplaceLineEndings("\n").Trim();
        Assert.Contains(source, File.ReadAllText(Path.Combine(Root(), "docs", "kit.md")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }
}
