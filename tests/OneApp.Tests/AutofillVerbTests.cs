#if ONEAPP_HARNESS
using System.Text.Json;

namespace OneApp.Tests;

/// <summary>The autofill harness verbs: what the window describes to the system (secrets redacted) and a fill delivered into two fields.</summary>
[Collection("Harness listeners")]
public sealed class AutofillVerbTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:14px sans-serif">
        <form id="login" action="/session">
          <label for="user">Email</label>
          <input id="user" name="user" type="text" style="display:block;width:180px;height:24px">
          <input id="pass" name="pass" type="password" style="display:block;width:180px;height:24px">
          <button id="go" type="submit">Sign in</button>
        </form>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void TheDescriptionRedactsSecretsAndAFillLandsInBothFields()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            var none = (await s.Call("autofill", "{}")).Json;
            Assert.False(none.GetProperty("open").GetBoolean());
            Assert.Equal(0, none.GetProperty("fields").GetArrayLength());

            Assert.False((await s.Call("click", """{"selector":"#user"}""")).IsError);
            var described = (await s.Call("autofill", "{}")).Json;
            Assert.True(described.GetProperty("open").GetBoolean());
            var fields = described.GetProperty("fields");
            Assert.Equal(2, fields.GetArrayLength());
            Assert.Equal("input#user", fields[0].GetProperty("element").GetString());
            Assert.Equal("Username", fields[0].GetProperty("hint").GetString());
            Assert.Equal("Email", fields[0].GetProperty("label").GetString());
            Assert.Equal("CurrentPassword", fields[1].GetProperty("hint").GetString());
            Assert.True(fields[1].GetProperty("secret").GetBoolean());
            Assert.True(fields[0].GetProperty("width").GetDouble() > 100);
            Assert.Equal(fields[0].GetProperty("id").GetInt32(), described.GetProperty("focusedId").GetInt32());

            // One field by id, the other, which is not focused, by selector.
            var first = await s.Call("autofill_fill", $$"""{"id":{{fields[0].GetProperty("id").GetInt32()}},"text":"tester@example.test"}""");
            Assert.False(first.IsError, first.Json.ToString());
            Assert.Equal("tester@example.test", first.Json.GetProperty("value").GetString());
            var second = await s.Call("autofill_fill", """{"selector":"#pass","text":"made-up-credential"}""");
            Assert.False(second.IsError, second.Json.ToString());
            Assert.Equal(JsonValueKind.Null, second.Json.GetProperty("value").ValueKind);
            Assert.Equal(18, second.Json.GetProperty("valueLength").GetInt32());

            var after = (await s.Call("autofill", "{}")).Json.GetProperty("fields");
            Assert.Equal("tester@example.test", after[0].GetProperty("value").GetString());
            Assert.Equal(JsonValueKind.Null, after[1].GetProperty("value").ValueKind);
            Assert.Equal(18, after[1].GetProperty("valueLength").GetInt32());
            Assert.DoesNotContain("made-up-credential", after.ToString());

            Assert.True((await s.Call("autofill_fill", """{"id":99,"text":"x"}""")).IsError);
            Assert.True((await s.Call("autofill_fill", """{"text":"x"}""")).IsError);
            return 0;
        });
    }
}
#endif
