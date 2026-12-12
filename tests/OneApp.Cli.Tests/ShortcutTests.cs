using System.Text.Json;

namespace OneApp.Cli.Tests;

/// <summary>Every verb has a command, arguments are typed from the verb's schema, and a malformed argument is one line of JSON and exit 2.</summary>
[Collection("Console output")]
public sealed class ShortcutTests
{
    private static readonly string[] HandWritten = ["tools", "status", "call", "query", "swipe", "click", "tap", "hover", "type", "press", "capture", "export-pdf", "wait", "autofill", "autofill-fill"];

    [Fact]
    public void EveryVerbIsReachedByACommand()
    {
        foreach (var verb in VerbNames.All)
        {
            var command = verb.Replace('_', '-');
            Assert.True(HandWritten.Contains(command) || Verbs.GenericVerb(command) == verb, verb);
            Assert.True(HandWritten.Contains(command) || Verbs.GenericVerb(verb) == verb, verb);
        }

        Assert.Null(Verbs.GenericVerb("no-such-verb"));
        Assert.Equal(VerbNames.All.Length, VerbNames.All.Distinct().Count());
    }

    [Fact]
    public void HelpListsEveryVerbAWordAtATime()
    {
        var (code, output) = Run("--help");
        Assert.Equal(0, code);
        foreach (var verb in VerbNames.All)
        {
            Assert.Contains(verb.Replace('_', '-'), output, StringComparison.Ordinal);
        }
    }

    private const string Schema = """
        {"type":"object","properties":{"state":{"type":"string"},"x":{"type":"integer"},"scale":{"type":"number"},"visible":{"type":"boolean"},
        "window":{"type":["string","integer"]},"keys":{"type":"array"},"clear":{"type":"boolean"}}}
        """;

    [Fact]
    public void OptionsAreTypedFromTheSchema()
    {
        using var schema = JsonDocument.Parse(Schema);
        var args = new CliArgs(["window-state", "--state", "maximized", "--x", "-40", "--scale", "1.5", "--visible", "true", "--window", "3", "--clear"]);
        using var doc = JsonDocument.Parse(Verbs.Generic("window_state", args, schema.RootElement));
        var r = doc.RootElement;
        Assert.Equal("maximized", r.GetProperty("state").GetString());
        Assert.Equal(-40, r.GetProperty("x").GetInt32());
        Assert.Equal(1.5, r.GetProperty("scale").GetDouble());
        Assert.True(r.GetProperty("visible").GetBoolean());
        Assert.Equal(3, r.GetProperty("window").GetInt32());
        Assert.True(r.GetProperty("clear").GetBoolean());
        Assert.Null(args.Unread());
    }

    [Fact]
    public void AnEqualsSignGivesTheValueToo()
    {
        var args = new CliArgs(["window-state", "--state=maximized", "--x=-4"]);
        Assert.Equal("maximized", args.Option("state"));
        Assert.Equal(-4, args.Int("x"));
    }

    [Fact]
    public void AJsonObjectOrAnUnknownOptionIsAUsageError()
    {
        using var schema = JsonDocument.Parse(Schema);
        using var ok = JsonDocument.Parse(Verbs.Generic("find", new CliArgs(["find", """{"state":"a"}"""]), schema.RootElement));
        Assert.Equal("a", ok.RootElement.GetProperty("state").GetString());
        var unknown = Assert.Throws<CliException>(() => Verbs.Generic("find", new CliArgs(["find", "--bogus", "1"]), schema.RootElement));
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("--state", unknown.Message, StringComparison.Ordinal);
        Assert.Equal(2, Assert.Throws<CliException>(() => Verbs.Generic("find", new CliArgs(["find", "--x", "abc"]), schema.RootElement)).ExitCode);
    }

    public static TheoryData<string[], string> Malformed => new()
    {
        { ["call", "find", "{query:Notizen}"], "invalid_argument" },
        { ["call", "find", "[1]"], "invalid_argument" },
        { ["call", "find", "{\"query\":", "x"], "invalid_argument" },
        { ["call", "find", "{\"query\":\"a\"}", "extra"], "invalid_argument" },
        { ["call"], "usage" },
        { ["click"], "usage" },
        { ["click", "#a", "--bogus", "1"], "usage" },
        { ["click", "#a", "--index"], "usage" },
        { ["click", "#a", "--index", "two"], "usage" },
        { ["click", "--at", "1;2"], "usage" },
        { ["query", "#a", "--limit", "x"], "usage" },
        { ["click", "#a", "--button", "sideways"], "usage" },
        { ["tools", "--app", "unix:/" + new string('a', 200)], "bad_address" },
        { ["nonsense"], "usage" },
        { ["run", "--bogus", "x"], "usage" },
        { ["doctor", "--target", "mars"], "usage" },
        { ["install", "--rid"], "usage" },
        { ["-c"], "usage" },
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void AMalformedCommandIsOneLineOfJsonAndExitTwo(string[] argv, string code)
    {
        var (exit, output) = Run(argv);
        Assert.Equal(2, exit);
        var line = output.Trim();
        Assert.DoesNotContain('\n', line);
        using var doc = JsonDocument.Parse(line);
        Assert.Equal(code, doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("   at ", output, StringComparison.Ordinal);
    }

    private static (int Exit, string Output) Run(params string[] argv)
    {
        var original = Console.Out;
        using var text = new StringWriter();
        Console.SetOut(text);
        try
        {
            return (Program.Main(argv).GetAwaiter().GetResult(), text.ToString());
        }
        finally
        {
            Console.SetOut(original);
        }
    }
}
