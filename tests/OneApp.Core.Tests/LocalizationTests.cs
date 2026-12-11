using OneApp.Core.Tasks;
using OneApp.Localization;

namespace OneApp.Core.Tests;

public sealed class LocalizationTests
{
    private static (StringsCompiler.Result Result, string Source) Run(params (string File, string Json)[] files)
    {
        var result = StringsCompiler.Compile([.. files.Select(f => new StringsCompiler.SourceFile("/app/" + f.File, f.Json))], "Demo", "en");
        return (result, string.Concat(result.Sources.Select(s => s.Value)));
    }

    private static string[] Ids(StringsCompiler.Result r) => [.. r.Problems.Select(d => d.Id).OrderBy(i => i, StringComparer.Ordinal)];

    [Fact]
    public void MakesPropertiesForPlainStringsAndMethodsForPlaceholders()
    {
        var (r, src) = Run(
            ("Strings.json", """{ "save": "Save", "greeting": "Hello, {name}!", "deploy.title": "Deploy {count} to {env}", "braces": "a {{b}}" }"""),
            ("Strings.ar.json", """{ "save": "حفظ", "greeting": "مرحبا {name}", "deploy.title": "{env} {count}", "braces": "x" }"""));
        Assert.Empty(r.Problems);
        Assert.Contains("public string Save =>", src);
        Assert.Contains("public string Greeting(string name) =>", src);
        Assert.Contains("public string DeployTitle(string count, string env)", src.Replace("string env, string count", "string count, string env"));
        Assert.Contains("\"a {b}\"", src);
        Assert.Contains("namespace Demo;", src);
        Assert.Contains("\\u062d\\u0641\\u0638", src);
        Assert.Contains("s_cultures = { \"en\", \"ar\" }", src);
    }

    [Fact]
    public void AKeyOnlyInATranslationIsAnError()
    {
        var (r, _) = Run(("Strings.json", """{ "save": "Save" }"""), ("Strings.de.json", """{ "save": "Speichern", "extra": "x" }"""));
        Assert.Equal(["OAL0001"], Ids(r));
        Assert.Contains("extra", r.Problems[0].Message);
    }

    [Fact]
    public void AMissingTranslationIsAWarning()
    {
        var (r, src) = Run(("Strings.json", """{ "save": "Save", "cancel": "Cancel" }"""), ("Strings.de.json", """{ "save": "Speichern" }"""));
        Assert.Equal(["OAL0002"], Ids(r));
        Assert.Equal(StringsCompiler.DiagnosticSeverity.Warning, r.Problems[0].Severity);
        Assert.Contains("public string Cancel => \"Cancel\";", src);
    }

    [Fact]
    public void PlaceholdersMustMatchTheNeutralString()
    {
        var (r, _) = Run(("Strings.json", """{ "greeting": "Hello, {name}!" }"""), ("Strings.de.json", """{ "greeting": "Hallo, {vorname}!" }"""));
        Assert.Equal(["OAL0003"], Ids(r));
    }

    [Fact]
    public void KeysThatCollideOrAreUnusableAreErrors()
    {
        Assert.Equal(["OAL0004"], Ids(Run(("Strings.json", """{ "a.b": "x", "a_b": "y" }""")).Result));
        Assert.Equal(["OAL0004"], Ids(Run(("Strings.json", """{ "culture": "x" }""")).Result));
        Assert.Equal(["OAL0006"], Ids(Run(("Strings.json", """{ "1st": "x" }""")).Result));
        Assert.Equal(["OAL0006"], Ids(Run(("Strings.json", """{ "a": "x {1} y" }""")).Result));
        Assert.Equal(["OAL0006"], Ids(Run(("Strings.json", """{ "a": "x { y" }""")).Result));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{ "a": 1 }""")]
    [InlineData("""{ "a": "x", "a": "y" }""")]
    [InlineData("""{ "a": "x" """)]
    [InlineData("""{ "a": "x" } trailing""")]
    [InlineData("""{ "a": "bad \q escape" }""")]
    public void NotAFlatObjectOfStringsIsAnError(string json)
    {
        Assert.Equal(["OAL0005"], Ids(Run(("Strings.json", json)).Result));
    }

    [Fact]
    public void TranslationsWithoutNeutralStringsAreAnError()
    {
        Assert.Equal(["OAL0007"], Ids(Run(("Strings.de.json", """{ "a": "x" }""")).Result));
    }

    [Fact]
    public void KeywordPlaceholdersGetAnAtSign()
    {
        var (r, src) = Run(("Strings.json", """{ "save": "Save", "hi": "Hi {name}", "class": "{class}" }"""), ("Strings.ar.json", """{ "save": "x", "hi": "y {name}", "class": "{class}" }"""));
        Assert.Empty(r.Problems);
        Assert.Contains("public string Class(string @class)", src);
    }

    [Theory]
    [InlineData("ar", true)]
    [InlineData("ar-EG", true)]
    [InlineData("he-IL", true)]
    [InlineData("fa", true)]
    [InlineData("pa-Arab", true)]
    [InlineData("ku-Latn", false)]
    [InlineData("en", false)]
    [InlineData("de-DE", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RightToLeftFollowsLanguageAndScript(string? tag, bool rtl)
    {
        Assert.Equal(rtl, TextDirection.IsRightToLeft(tag));
        Assert.Equal(rtl ? "rtl" : "ltr", TextDirection.Of(tag));
    }

    [Fact]
    public void BestPicksExactThenSameLanguageThenNeutral()
    {
        string[] supported = ["en", "ar", "pt-BR"];
        Assert.Equal("ar", CultureSupport.Best("ar-EG", supported));
        Assert.Equal("pt-BR", CultureSupport.Best("pt-br", supported));
        Assert.Equal("pt-BR", CultureSupport.Best("pt-PT", supported));
        Assert.Equal("en", CultureSupport.Best("ja", supported));
        Assert.Equal("en", CultureSupport.Best(null, supported));
    }
}
