using System.Diagnostics;
using OneApp.Kit;

namespace OneApp.Kit.Tests;

public class CodeTokenizerTests
{
    // "kind:text" for every run that is not plain, over the whole text.
    private static List<string> Runs(CodeLanguage language, string code)
    {
        var list = new List<string>();
        foreach (CodeToken t in CodeTokenizer.Tokenize(code, language))
        {
            if (t.Kind != CodeTokenKind.Plain)
            {
                list.Add($"{t.Kind}:{code.Substring(t.Start, t.Length)}");
            }
        }

        return list;
    }

    private static void Has(CodeLanguage language, string code, params string[] expected)
    {
        List<string> runs = Runs(language, code);
        foreach (string e in expected)
        {
            Assert.True(runs.Contains(e), $"missing {e} in: {string.Join(" | ", runs)}");
        }
    }

    private static void Lacks(CodeLanguage language, string code, params string[] unexpected)
    {
        List<string> runs = Runs(language, code);
        foreach (string e in unexpected)
        {
            Assert.False(runs.Contains(e), $"unexpected {e} in: {string.Join(" | ", runs)}");
        }
    }

    // The runs are in order, never overlap, never cross a line break, and cover every character except the breaks.
    private static void AssertCovers(CodeLanguage language, string code)
    {
        CodeToken[] tokens = CodeTokenizer.Tokenize(code, language);
        int pos = 0;
        foreach (CodeToken t in tokens)
        {
            Assert.True(t.Length > 0);
            while (pos < t.Start)
            {
                Assert.Equal('\n', code[pos]);
                pos++;
            }

            Assert.Equal(pos, t.Start);
            Assert.DoesNotContain('\n', code.AsSpan(t.Start, t.Length).ToString());
            pos = t.End;
        }

        while (pos < code.Length)
        {
            Assert.Equal('\n', code[pos]);
            pos++;
        }
    }

    [Fact]
    public void LanguageNamesAndExtensionsResolve()
    {
        Assert.Equal(CodeLanguage.CSharp, CodeLanguages.Parse("C#"));
        Assert.Equal(CodeLanguage.CSharp, CodeLanguages.Parse(".cs"));
        Assert.Equal(CodeLanguage.TypeScript, CodeLanguages.Parse(" TSX "));
        Assert.Equal(CodeLanguage.JavaScript, CodeLanguages.Parse("javascript"));
        Assert.Equal(CodeLanguage.Html, CodeLanguages.Parse("svg"));
        Assert.Equal(CodeLanguage.Bash, CodeLanguages.Parse("console"));
        Assert.Equal(CodeLanguage.Yaml, CodeLanguages.Parse("yml"));
        Assert.Equal(CodeLanguage.Diff, CodeLanguages.Parse("patch"));
        Assert.Equal(CodeLanguage.PlainText, CodeLanguages.Parse("brainfuck"));
        Assert.Equal(CodeLanguage.PlainText, CodeLanguages.Parse(null));
        Assert.Equal(CodeLanguage.PlainText, CodeLanguages.Parse(new string('x', 200)));
    }

    [Fact]
    public void PlainTextIsOnePlainRunPerLine()
    {
        CodeToken[] t = CodeTokenizer.Tokenize("a b\n\nc", CodeLanguage.PlainText);
        Assert.Equal(2, t.Length);
        Assert.All(t, x => Assert.Equal(CodeTokenKind.Plain, x.Kind));
        Assert.Empty(CodeTokenizer.Tokenize(null, CodeLanguage.CSharp));
        Assert.Empty(CodeTokenizer.Tokenize("", CodeLanguage.CSharp));
    }

    [Fact]
    public void CSharpColoursTheUsualParts()
    {
        const string code = "#nullable enable\nusing System;\n/// <summary>Doc</summary>\npublic sealed class Greeter : IGreeter\n{\n    private const int Max = 0x1F_FF;\n    public string Hello(string name, char c = 'x') => $\"Hi {name}\\n\"; // trailing\n    var v = null; var ok = true; var t = @\"a \"\"b\"\"\";\n}";
        Has(CodeLanguage.CSharp, code,
            "Meta:#nullable enable", "Keyword:using", "Comment:/// <summary>Doc</summary>", "Keyword:public", "Keyword:class", "Type:Greeter", "Type:IGreeter",
            "Keyword:const", "Type:int", "Number:0x1F_FF", "Function:Hello", "Type:string", "StringLiteral:'x'", "StringLiteral:$\"Hi {name}\\n\"", "Comment:// trailing",
            "Constant:null", "Constant:true", "StringLiteral:@\"a \"\"b\"\"\"");
        Lacks(CodeLanguage.CSharp, code, "Keyword:name");
    }

    [Fact]
    public void CSharpCarriesCommentsAndStringsAcrossLines()
    {
        Has(CodeLanguage.CSharp, "int a; /* one\ntwo */ int b;", "Comment:/* one", "Comment:two */", "Type:int");
        Has(CodeLanguage.CSharp, "var s = @\"line one\nline \"\"two\"\"\nend\"; int x;", "StringLiteral:@\"line one", "StringLiteral:line \"\"two\"\"", "StringLiteral:end\"", "Type:int");
        Has(CodeLanguage.CSharp, "var s = \"\"\"\n  a \"quoted\" b\n  \"\"\";\nint x;", "StringLiteral:\"\"\"", "StringLiteral:  a \"quoted\" b", "Type:int");
        // A normal string never continues onto the next line.
        Has(CodeLanguage.CSharp, "var s = \"open\nint x;", "Type:int");
    }

    [Fact]
    public void JavaScriptColoursTemplatesRegexAndKeys()
    {
        const string code = "const re = /ab+c[/]\\//gi, n = 1_000n;\nconst o = { key: `a ${x + `in${y}`} b`, 'q': 2 };\nasync function run(a) { return a / 2 / 3; } // done\nclass Foo extends Bar {}";
        Has(CodeLanguage.JavaScript, code,
            "Keyword:const", "StringLiteral:/ab+c[/]\\//gi", "Number:1_000n", "Property:key", "StringLiteral:`a ", "StringLiteral:`in", "StringLiteral: b`", "Keyword:async", "Keyword:function", "Function:run",
            "Keyword:return", "Comment:// done", "Type:Foo", "Type:Bar", "Keyword:extends");
        // Division after an identifier is not a regular expression.
        Lacks(CodeLanguage.JavaScript, code, "StringLiteral:/ 2 /");
        Has(CodeLanguage.JavaScript, "const t = `one\ntwo ${a}\nthree`;\nlet z;", "StringLiteral:`one", "StringLiteral:two ", "StringLiteral:three`;".TrimEnd(';'), "Keyword:let");
    }

    [Fact]
    public void TypeScriptAddsTypeKeywords()
    {
        const string code = "interface User { id: number; name?: string }\ntype Id = string | number;\nexport function f<T>(x: T): Promise<void> {}";
        Has(CodeLanguage.TypeScript, code, "Keyword:interface", "Type:number", "Type:string", "Keyword:type", "Keyword:export", "Function:f", "Type:Promise", "Type:void".Replace("Type:void", "Keyword:void"));
        // In plain JavaScript "type" is a name.
        Lacks(CodeLanguage.JavaScript, "const type = 1;", "Keyword:type");
    }

    [Fact]
    public void JsonSeparatesKeysFromValues()
    {
        const string code = "{\n  \"name\": \"x\", // note\n  \"n\": -1.5e+3,\n  \"ok\": [true, false, null],\n  /* c */ \"s\": \"a\\\"b\"\n}";
        Has(CodeLanguage.Json, code, "Property:\"name\"", "StringLiteral:\"x\"", "Comment:// note", "Number:-1.5e+3", "Constant:true", "Constant:false", "Constant:null", "Comment:/* c */", "StringLiteral:\"a\\\"b\"");
    }

    [Fact]
    public void HtmlColoursTagsAttributesAndEmbeddedLanguages()
    {
        const string code = "<!DOCTYPE html>\n<!-- hi\nthere -->\n<div class=\"a b\" id=x data-n='1'>Tom &amp; Jerry</div>\n<script type=\"module\">\n  const a = 1; // js\n</script>\n<style>\n  p { color: red; }\n</style>\n<input disabled/>";
        Has(CodeLanguage.Html, code, "Meta:<!DOCTYPE html>", "Comment:<!-- hi", "Comment:there -->", "Tag:div", "Attribute:class", "StringLiteral:\"a b\"", "Attribute:id", "StringLiteral:x", "StringLiteral:'1'", "Constant:&amp;",
            "Tag:script", "Keyword:const", "Number:1", "Comment:// js", "Tag:style", "Tag:p", "Property:color", "Tag:input", "Attribute:disabled");
        // Text that merely contains a less-than sign is text.
        Lacks(CodeLanguage.Html, "a < b and c > d", "Tag:b");
        // A tag and its attribute values carry across lines.
        Has(CodeLanguage.Html, "<a\n  href=\"x\n  y\"\n  title=z>", "Tag:a", "Attribute:href", "StringLiteral:\"x", "StringLiteral:  y\"", "Attribute:title");
    }

    [Fact]
    public void CssColoursSelectorsPropertiesAndValues()
    {
        const string code = "@media (min-width: 600px) {\n  a.btn:hover, #id > li::before { color: #fff; margin: -2px 0 1.5rem; --x: calc(1px + 2%) !important; }\n}\n/* c\nd */ p { content: \"x\"; background: url(a.png) }";
        Has(CodeLanguage.Css, code, "Keyword:@media", "Property:min-width", "Number:600px", "Tag:a", "Type:.btn", "Function::hover", "Type:#id", "Tag:li", "Function:::before", "Property:color", "Number:#fff", "Number:-2px",
            "Number:1.5rem", "Variable:--x", "Function:calc", "Number:2%", "Keyword:!important", "Comment:/* c", "Comment:d */", "Tag:p", "StringLiteral:\"x\"", "Property:background", "Function:url");
    }

    [Fact]
    public void BashColoursCommandsOptionsAndVariables()
    {
        const string code = "$ git commit -m \"fix $USER ${HOME}\" --amend # note\nNAME=world; if [ -f x ]; then echo '$no' && ls -la \"$NAME\"; fi\nfor i in 1 2; do\n  echo \"multi\n  line\"\ndone";
        Has(CodeLanguage.Bash, code, "Meta:$", "Function:git", "Attribute:-m", "StringLiteral:\"fix ", "Variable:$USER", "Variable:${HOME}", "StringLiteral:\"", "Attribute:--amend", "Comment:# note", "Variable:NAME", "Keyword:if", "Keyword:then", "Function:echo",
            "StringLiteral:'$no'", "Function:ls", "Attribute:-la", "Variable:$NAME", "Keyword:fi", "Keyword:for", "Keyword:in", "Number:1", "Keyword:do", "StringLiteral:\"multi", "StringLiteral:  line\"", "Keyword:done");
        Lacks(CodeLanguage.Bash, "echo a#b", "Comment:#b");
    }

    [Fact]
    public void PythonColoursStringsDecoratorsAndDefinitions()
    {
        const string code = "@dataclass\nclass Point(Base):\n    \"\"\"Doc\n    more\"\"\"\n    def move(self, dx: int = 0x10) -> None:\n        s = rb'\\d' + f\"{dx}\"  # c\n        return True if dx else print(1_0.5j)";
        Has(CodeLanguage.Python, code, "Meta:@dataclass", "Keyword:class", "Type:Point", "Type:Base", "StringLiteral:\"\"\"Doc", "StringLiteral:    more\"\"\"", "Keyword:def", "Function:move", "Variable:self", "Type:int", "Number:0x10", "Constant:None",
            "StringLiteral:rb'\\d'", "StringLiteral:f\"{dx}\"", "Comment:# c", "Keyword:return", "Constant:True", "Keyword:if", "Function:print", "Number:1_0.5j");
    }

    [Fact]
    public void YamlColoursKeysScalarsAndBlocks()
    {
        const string code = "# top\n---\nname: demo # c\nversion: 1.2\nenabled: true\nitems:\n  - id: 7\n    tags: [a, \"b\", 3]\n  - plain text\nbase: &b {x: 1}\nuse: *b\ntext: |\n  not: a key\n  # not a comment\nafter: 'q ''r'''\n";
        Has(CodeLanguage.Yaml, code, "Comment:# top", "Meta:---", "Property:name", "StringLiteral:demo", "Comment:# c", "Property:version", "Number:1.2", "Constant:true", "Property:items", "Property:id", "Number:7", "Property:tags",
            "StringLiteral:a", "StringLiteral:\"b\"", "Number:3", "StringLiteral:plain text", "Variable:&b", "Property:x", "Variable:*b", "Meta:|", "StringLiteral:  not: a key", "StringLiteral:  # not a comment", "Property:after", "StringLiteral:'q ''r'''");
        Lacks(CodeLanguage.Yaml, code, "Property:not");
    }

    [Fact]
    public void SqlColoursKeywordsInAnyCase()
    {
        const string code = "-- find\nSELECT u.id, COUNT(*) AS n, 'it''s' /* c */\nfrom \"Users\" u left join t on t.id = @id and x is not null\nWHERE age >= 18.5 AND name LIKE 'a\nb' ORDER BY n desc; CREATE TABLE t (id int, name varchar(20))";
        Has(CodeLanguage.Sql, code, "Comment:-- find", "Keyword:SELECT", "Function:COUNT", "Keyword:AS", "StringLiteral:'it''s'", "Comment:/* c */", "Keyword:from", "Property:\"Users\"", "Keyword:left", "Keyword:join", "Variable:@id",
            "Constant:null", "Keyword:WHERE", "Number:18.5", "StringLiteral:'a", "StringLiteral:b'", "Keyword:ORDER", "Keyword:desc", "Keyword:CREATE", "Keyword:TABLE", "Type:int", "Type:varchar");
    }

    [Fact]
    public void MarkdownColoursBlocksAndInlineCode()
    {
        const string code = "# Title\n\n> quote with `code`\n\n- [x] done [link](http://x.y)\n1. one\n\n```js\n# not a heading\n```\n---\n| a | b |\n|---|:-:|\n``unclosed `x";
        Has(CodeLanguage.Markdown, code, "Heading:# Title", "Meta:>", "StringLiteral:`code`", "Meta:-", "Meta:[x]", "Function:link", "Meta:http://x.y", "Meta:1.", "Meta:```js", "Meta:```", "Meta:---", "Meta:|---|:-:|");
        Lacks(CodeLanguage.Markdown, code, "Heading:# not a heading");
    }

    [Fact]
    public void DiffColoursFilesHunksAndLines()
    {
        const string code = "diff --git a/x b/x\nindex 1..2 100644\n--- a/x\n+++ b/x\n@@ -1,2 +1,2 @@ void F()\n context\n-old\n+new\n\\ No newline at end of file";
        Has(CodeLanguage.Diff, code, "Meta:diff --git a/x b/x", "Meta:index 1..2 100644", "Meta:--- a/x", "Meta:+++ b/x", "Heading:@@ -1,2 +1,2 @@", "Removed:-old", "Added:+new", "Comment:\\ No newline at end of file");
    }

    [Theory]
    [InlineData(CodeLanguage.CSharp)]
    [InlineData(CodeLanguage.JavaScript)]
    [InlineData(CodeLanguage.TypeScript)]
    [InlineData(CodeLanguage.Json)]
    [InlineData(CodeLanguage.Html)]
    [InlineData(CodeLanguage.Css)]
    [InlineData(CodeLanguage.Bash)]
    [InlineData(CodeLanguage.Python)]
    [InlineData(CodeLanguage.Yaml)]
    [InlineData(CodeLanguage.Sql)]
    [InlineData(CodeLanguage.Markdown)]
    [InlineData(CodeLanguage.Diff)]
    public void BadInputNeverThrowsHangsOrLeavesGaps(CodeLanguage language)
    {
        var rng = new Random(1234 + (int)language);
        var inputs = new List<string>
        {
            "\"unterminated", "'", "`", "/*", "<!--", "<", "<a", "<a b=\"", "\\", "```", "\"\"\"", "@\"", "${", "`${`${`${", "[", "[[[[[[]", "(((((", "{{{{{{", "}}}}}}", "&", "&amp", "$(", "${", "#", "---", "@@", "|", ">", "- - - - -",
            new string('{', 100_000), new string('}', 100_000), new string('[', 100_000), new string('(', 100_000), new string('<', 100_000), new string('"', 100_000), new string('`', 100_000), new string('$', 50_000) + new string('{', 50_000),
            string.Concat(Enumerable.Repeat("${`", 30_000)), string.Concat(Enumerable.Repeat("/ ", 100_000)), string.Concat(Enumerable.Repeat("a:", 100_000)), string.Concat(Enumerable.Repeat("[a ", 100_000)), string.Concat(Enumerable.Repeat("`a ", 100_000)),
            string.Concat(Enumerable.Repeat("- ", 100_000)), string.Concat(Enumerable.Repeat("x=\"", 50_000)), string.Concat(Enumerable.Repeat("<a ", 50_000)), string.Concat(Enumerable.Repeat("\n", 100_000)), new string('x', 1 << 20), new string(' ', 1 << 20),
            string.Concat(Enumerable.Repeat("a {b: c; ", 50_000)),
        };

        for (int k = 0; k < 20; k++)
        {
            var chars = new char[5000];
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = k % 2 == 0 ? (char)rng.Next(0, 256) : (char)rng.Next(0, 0xFFFF);
            }

            inputs.Add(new string(chars));
        }

        // Random mixes of the characters languages treat specially.
        const string alphabet = "\"'`/*#<>{}()[]$@&|-+=:;,.\\ \n\tabcxyz019%!?~^";
        for (int k = 0; k < 20; k++)
        {
            var chars = new char[20_000];
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = alphabet[rng.Next(alphabet.Length)];
            }

            inputs.Add(new string(chars));
        }

        var sw = Stopwatch.StartNew();
        foreach (string input in inputs)
        {
            long before = sw.ElapsedMilliseconds;
            AssertCovers(language, input);
            Assert.True(sw.ElapsedMilliseconds - before < 3000, $"{language}: {input.Length} chars took {sw.ElapsedMilliseconds - before} ms: {input[..Math.Min(20, input.Length)]}");
        }
    }

    [Theory]
    [InlineData(CodeLanguage.CSharp)]
    [InlineData(CodeLanguage.JavaScript)]
    [InlineData(CodeLanguage.Html)]
    [InlineData(CodeLanguage.Css)]
    [InlineData(CodeLanguage.Bash)]
    [InlineData(CodeLanguage.Python)]
    [InlineData(CodeLanguage.Yaml)]
    [InlineData(CodeLanguage.Sql)]
    [InlineData(CodeLanguage.Markdown)]
    public void CostGrowsLinearlyWithTheText(CodeLanguage language)
    {
        string unit = "a /* b */ \"c\" 'd' `e${f}` <p class=\"x\"> {k: v;} [a](b) $x -o 12 # z\n";
        // The cost of one line at each size, as the fastest of several runs: a collection or a busy machine slows a run, never speeds it up,
        // so the minimum is the tokenizer's own time. Linear text gives the same cost per line at every size (cache effects aside); a
        // quadratic scan costs 16 times more per line at 40 000 lines than at 2 500.
        double PerLine(int repeat)
        {
            string text = string.Concat(Enumerable.Repeat(unit, repeat));
            CodeTokenizer.Tokenize(text, language);
            long best = long.MaxValue;
            for (int i = 0; i < 7; i++)
            {
                GC.Collect();
                long start = Stopwatch.GetTimestamp();
                CodeTokenizer.Tokenize(text, language);
                best = Math.Min(best, Stopwatch.GetTimestamp() - start);
            }

            return (double)best / repeat;
        }

        PerLine(2_500);
        double small = PerLine(2_500);
        double big = PerLine(40_000);
        Assert.True(big < small * 5, $"{language}: {small:F1} ticks a line at 2 500 lines, {big:F1} at 40 000 ({big / small:F1}x; linear is about 1x, quadratic 16x)");
    }

    [Fact]
    public void LineByLineScanningMatchesWholeTextScanning()
    {
        string code = "var a = \"x\"; /* c\nstill */ var s = @\"v\nw\"; `no`\n<script>\nlet t = `a\n${b}`;\n</script>";
        foreach (CodeLanguage language in Enum.GetValues<CodeLanguage>())
        {
            CodeToken[] whole = CodeTokenizer.Tokenize(code, language);
            var byLine = new List<CodeToken>();
            int state = 0;
            int pos = 0;
            foreach (string line in code.Split('\n'))
            {
                var tokens = new List<CodeToken>();
                state = CodeTokenizer.TokenizeLine(language, line, state, tokens);
                byLine.AddRange(tokens.Select(t => t with { Start = t.Start + pos }));
                pos += line.Length + 1;
            }

            Assert.Equal(whole, byLine.ToArray());
        }
    }
}
