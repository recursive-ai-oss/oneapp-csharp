using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OneUI.Components;

namespace OneApp.Kit.Tests;

public class CodeBlockTests
{
    private static readonly string[] PublicClass = ["public", "class"];
    private static readonly string[] StartMiddle = ["/* start", "middle"];
    private static readonly string[] StartMiddleEnd = ["/* start", "middle", "end */"];
    private static readonly string?[] NoLanguages = [null, "", "klingon", "text"];
    private static readonly int[] StreamSizes = [1_000, 10_000];

    private static Page<CodeBlock> Open(string code, string? language, bool lineNumbers = false) =>
        new(new CodeBlock { Code = code, Language = language, LineNumbers = lineNumbers });

    private static string Text(Page<CodeBlock> page) => string.Join("\n", page.Dom.QueryAll("[data-slot=code-block-line-content]").Select(n => n.TextContent));

    [Fact]
    public void KnownLanguagesAreColouredAndTheTextIsUnchanged()
    {
        const string code = "public class A // c\n{\n    int x = 42;\n}";
        var page = Open(code, "csharp");
        Assert.Equal(code, Text(page));
        Assert.Equal(4, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
        Assert.Equal(PublicClass, page.Dom.QueryAll("[data-t=keyword]").Take(2).Select(n => n.TextContent));
        Assert.Equal("// c", page.Q("[data-t=comment]").TextContent);
        Assert.Equal("42", page.Q("[data-t=number]").TextContent);
        Assert.Equal("int", page.Q("[data-t=type]").TextContent);
    }

    [Fact]
    public void UnknownLanguageHighlightOffAndNoLanguageStayPlain()
    {
        foreach (string? language in NoLanguages)
        {
            var page = Open("class A { }", language);
            Assert.Empty(page.Dom.QueryAll("[data-t]"));
            Assert.Equal("class A { }", Text(page));
        }

        var off = new Page<CodeBlock>(new CodeBlock { Code = "class A { }", Language = "csharp", Highlight = false });
        Assert.Empty(off.Dom.QueryAll("[data-t]"));
    }

    [Fact]
    public void ChangingTheCodeOrLanguageRecolours()
    {
        var page = Open("let a = 1", "js");
        Assert.Single(page.Dom.QueryAll("[data-t=keyword]"));
        page.Component.Code = "// only a comment\nlet a = 1";
        Assert.Equal("// only a comment", page.Q("[data-t=comment]").TextContent);
        page.Component.Language = "python";
        Assert.Empty(page.Dom.QueryAll("[data-t=comment]"));
        Assert.Equal("// only a comment\nlet a = 1", Text(page));
        page.Component.Language = null;
        Assert.Empty(page.Dom.QueryAll("[data-t]"));
    }

    [Fact]
    public void AnOpenBlockCommentCarriesAcrossLinesAndClosesWhenTheTextGrows()
    {
        var page = Open("a /* start\nmiddle", "cs");
        Assert.Equal(StartMiddle, page.Dom.QueryAll("[data-t=comment]").Select(n => n.TextContent));
        page.Component.Code = "a /* start\nmiddle\nend */ int b;";
        Assert.Equal(StartMiddleEnd, page.Dom.QueryAll("[data-t=comment]").Select(n => n.TextContent));
        Assert.Equal("int", page.Q("[data-t=type]").TextContent);
        // Editing the first line changes everything after it.
        page.Component.Code = "a /* start */\nmiddle\nend */ int b;";
        Assert.Single(page.Dom.QueryAll("[data-t=comment]"));
    }

    [Fact]
    public void LineNumbersAndTrailingBreaksKeepTheirMeaning()
    {
        var page = Open("a\nb\n", "json", lineNumbers: true);
        Assert.Equal(2, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
        Assert.Equal("2", page.Dom.QueryAll(".num")[1].TextContent);
        page.Component.Code = "a\r\nb\r\nc";
        Assert.Equal(3, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
        Assert.Equal("a\nb\nc", Text(page));
        page.Component.Code = "";
        Assert.Single(page.Dom.QueryAll("[data-slot=code-block-line]"));
    }

    [Fact]
    public void StreamingAppendsCostTheNewLinesNotTheWholeBlock()
    {
        const string unit = "    var value = Compute(\"text\", 42); // note\n";
        var report = new List<string>();
        foreach (int lines in StreamSizes)
        {
            var perAppend = new Dictionary<string, double>();
            foreach (string? language in new string?[] { "csharp", null })
            {
                var page = Open("", language);
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < lines; i++)
                {
                    sb.Append(unit);
                }

                page.Component.Code = sb.ToString();
                Assert.Equal(lines, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
                int built = page.Component.LinesBuilt;
                var sw = Stopwatch.StartNew();
                const int appends = 20;
                for (int i = 0; i < appends; i++)
                {
                    sb.Append(unit);
                    page.Component.Code = sb.ToString();
                }

                Assert.Equal(built + appends, page.Component.LinesBuilt);
                perAppend[language ?? "plain"] = sw.Elapsed.TotalMilliseconds / appends;
                if (language is not null)
                {
                    // The same text with its first line changed has to be scanned and built again from the top.
                    string edited = "//" + sb.ToString();
                    sw.Restart();
                    page.Component.Code = edited;
                    perAppend["full rescan"] = sw.Elapsed.TotalMilliseconds;
                    Assert.Equal(built + appends + lines + appends, page.Component.LinesBuilt);
                    Assert.Equal(lines + appends, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
                }
            }

            report.Add($"{lines} lines: " + string.Join(", ", perAppend.Select(kv => $"{kv.Key} {kv.Value:F1} ms")));
        }

        // Indicative numbers for the record (the reference document, a debug build). A rescan from the top costs the same order as one append would
        // if every line were rebuilt; appends must stay well below it.
        Console.WriteLine(string.Join("; ", report));
    }

    [Fact]
    public void ContrastOfEveryTokenMeetsAaOnTheMutedSurfaceInBothThemes()
    {
        string css = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ThisFile())!, "../../src/OneApp.Kit/Theme.css"));
        int dark = css.IndexOf(".theme.dark", StringComparison.Ordinal);
        string light = css[..dark];
        string darkCss = css[dark..];
        var report = new List<string>();
        foreach ((string name, string block) in new[] { ("light", light), ("dark", darkCss) })
        {
            double muted = Luminance(Token(block, "--muted"));
            var codes = Regex.Matches(block, @"--code-([a-z]+):\s*(oklch\([^)]*\))");
            Assert.Equal(15, codes.Count);
            foreach (Match m in codes)
            {
                double ratio = Ratio(Luminance(m.Groups[2].Value), muted);
                report.Add($"{name} {m.Groups[1].Value} {m.Groups[2].Value} {ratio:F2}");
                Assert.True(ratio >= 4.5, $"{name} --code-{m.Groups[1].Value} {ratio:F2}:1 on --muted");
            }

            Assert.True(Ratio(Luminance(Token(block, "--foreground")), muted) >= 4.5);
        }

        Console.WriteLine(string.Join("\n", report));
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private static string Token(string block, string name) => Regex.Match(block, Regex.Escape(name) + @":\s*(oklch\([^)]*\))").Groups[1].Value;

    private static double Ratio(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    // Relative luminance (WCAG 2.2) of an oklch() colour, after clipping to sRGB the way a renderer does.
    private static double Luminance(string oklch)
    {
        double[] v = Regex.Match(oklch, @"oklch\(\s*([\d.]+)\s+([\d.]+)\s+([\d.]+)").Groups.Cast<Group>().Skip(1).Select(g => double.Parse(g.Value, CultureInfo.InvariantCulture)).ToArray();
        double a = v[1] * Math.Cos(v[2] * Math.PI / 180);
        double b = v[1] * Math.Sin(v[2] * Math.PI / 180);
        double l = Math.Pow(v[0] + 0.3963377774 * a + 0.2158037573 * b, 3);
        double m = Math.Pow(v[0] - 0.1055613458 * a - 0.0638541728 * b, 3);
        double s = Math.Pow(v[0] - 0.0894841775 * a - 1.2914855480 * b, 3);
        double r = Math.Clamp(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, 0, 1);
        double g = Math.Clamp(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s, 0, 1);
        double bl = Math.Clamp(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s, 0, 1);
        return 0.2126 * r + 0.7152 * g + 0.0722 * bl;
    }
}
