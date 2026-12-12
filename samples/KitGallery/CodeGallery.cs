using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>Every language <see cref="CodeBlock"/> colours, one block each, plus a block that grows when <c>Stream</c> is pressed, on a themed page.</summary>
public partial class CodeGallery
{
    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The growing block's text.</summary>
    [State]
    public partial string Streamed { get; set; }

    /// <summary>The names of the languages, in the order of the blocks.</summary>
    public IReadOnlyList<Sample> Samples { get; } =
    [
        new("csharp", "Greeter.cs", "// Greets people.\nusing System;\n\npublic sealed class Greeter(string prefix) : IGreeter\n{\n    private const int Max = 0x1F_FF;\n\n    public string Hello(string name, char c = 'x')\n    {\n        var raw = \"\"\"\n            {\"quoted\": true}\n            \"\"\";\n        return $\"{prefix}, {name}!\\n\" + @\"C:\\path\"; // trailing\n    }\n}\n"),
        new("ts", "user.ts", "interface User { id: number; name?: string }\n\nexport async function load(id: number): Promise<User | null> {\n  const re = /^user-(\\d+)$/i;\n  const res = await fetch(`/api/users/${id}?v=${re.test('x') ? 1 : 2}`);\n  return res.ok ? (await res.json()) as User : null; // may be null\n}\n"),
        new("json", "package.json", "{\n  \"name\": \"demo\",\n  \"version\": \"1.2.0\",\n  \"private\": true,\n  \"scripts\": { \"build\": \"tsc -p .\" },\n  \"tags\": [\"a\", \"b\", null, 3.5e2]\n}\n"),
        new("html", "index.html", "<!DOCTYPE html>\n<!-- page -->\n<html lang=\"en\">\n  <head><style>p { color: #333; margin: 0 auto; }</style></head>\n  <body class=\"home\">\n    <p id=\"x\">Fish &amp; chips</p>\n    <script>const n = 42; // js</script>\n  </body>\n</html>\n"),
        new("css", "site.css", "@media (min-width: 600px) {\n  .card:hover > a::before {\n    color: #1a73e8;\n    margin: -2px 0 1.5rem;\n    --gap: calc(1px + 2%);\n    content: \"x\" !important; /* note */\n  }\n}\n"),
        new("bash", "build.sh", "$ git commit -m \"fix $USER\" --amend # note\nNAME=world\nif [ -f \"$NAME\" ]; then echo '${no}' && ls -la; fi\nfor i in 1 2 3; do\n  echo \"item ${i}\"\ndone\n"),
        new("python", "point.py", "@dataclass\nclass Point(Base):\n    \"\"\"A point.\"\"\"\n    def move(self, dx: int = 0x10) -> None:\n        s = rb'\\d' + f\"{dx}\"  # note\n        return True if dx else print(1_000.5j)\n"),
        new("yaml", "ci.yml", "# pipeline\nname: build\non: [push, pull_request]\nenabled: true\nretries: 3\njobs:\n  test:\n    steps:\n      - run: |\n          dotnet test\n      - name: \"Pack\"\n        uses: &pack actions/pack@v1\n"),
        new("sql", "report.sql", "-- orders per user\nSELECT u.id, COUNT(*) AS n, 'it''s' AS note\nFROM \"Users\" u LEFT JOIN orders o ON o.user_id = u.id\nWHERE o.total >= 18.5 AND u.name LIKE @name\nGROUP BY u.id ORDER BY n DESC;\n"),
        new("markdown", "README.md", "# Title\n\n> A quote with `code`.\n\n- [x] Done: see [the docs](https://example.com)\n1. First\n\n```js\nlet x = 1;\n```\n"),
        new("diff", "change.patch", "diff --git a/a.txt b/a.txt\nindex 1..2 100644\n--- a/a.txt\n+++ b/a.txt\n@@ -1,3 +1,3 @@ void F()\n context\n-old line\n+new line\n\\ No newline at end of file\n"),
        new("text", "notes.txt", "Plain text stays in the text colour: class, 42, \"quoted\".\n"),
    ];

    /// <summary>A line the stream block gains when <see cref="Stream"/> runs.</summary>
    private const string Chunk = "    var value = Compute(\"text\", 42); // streamed\n";

    /// <summary>Creates the page with a short stream.</summary>
    public CodeGallery()
    {
        Streamed = "public void Run()\n{\n" + Chunk;
    }

    /// <summary>Text of <paramref name="lines"/> lines for the growing block, to start it long.</summary>
    /// <param name="lines">How many lines.</param>
    /// <returns>The text.</returns>
    public static string Lines(int lines) => string.Concat(Enumerable.Repeat(Chunk, lines));

    /// <summary>Adds one line to the growing block, as a reply that is still being written would.</summary>
    public void Stream() => Streamed += Chunk;

    /// <summary>Adds <paramref name="lines"/> lines at once.</summary>
    /// <param name="lines">How many lines.</param>
    public void StreamMany(int lines) => Streamed += Lines(lines);

    /// <summary>One block: the language, its file name and its text.</summary>
    /// <param name="Language">The language name.</param>
    /// <param name="Title">The block's title.</param>
    /// <param name="Code">The text.</param>
    public sealed record Sample(string Language, string Title, string Code);
}
