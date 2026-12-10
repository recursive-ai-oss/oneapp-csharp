using OneApp;
using OnePlatform;
using OnePlatform.DBus;

namespace OneApp.Tests;

// A password field over the AT-SPI bridge, as a password manager or a screen reader meets it: the password-text role, a set through EditableText that
// reaches the page like typing, and no way to read the text back.
public sealed partial class AccessibilityBridgeTests
{
    private const string PasswordPage = """
        <html><head><title>Sign in</title></head><body style="margin:0;font-size:14px">
        <form id="f"><input id="user" type="text" aria-label="Email" style="display:block;width:180px;height:24px">
        <input id="pw" type="password" aria-label="Password" style="display:block;width:180px;height:24px"></form>
        </body></html>
        """;

    [Fact]
    public void APasswordFieldIsPasswordTextAndNeverGivesItsTextAway()
    {
        var host = Start(html: PasswordPage);
        host.Step(0);
        var app = Connected();
        var user = Find(Children(app)[0], 79, "Email");   // ATSPI_ROLE_ENTRY
        var pw = Find(Children(app)[0], 40, "Password");  // ATSPI_ROLE_PASSWORD_TEXT
        var interfaces = Call(pw, "org.a11y.atspi.Accessible", "GetInterfaces").Body[0].GetStrings();
        Assert.Contains("org.a11y.atspi.Text", interfaces);
        Assert.Contains("org.a11y.atspi.EditableText", interfaces);
        Assert.True(Has(StatesOf(pw), 7), "editable");

        // The person types a secret into the page.
        var b = host.BoundsOf("pw")!.Value;
        var inj = host.Platform.Injector;
        var id = host.MainWindow.Window.Id;
        inj.PointerMove(id, b.X + 5, b.Y + 5);
        inj.PointerButton(id, MouseButton.Left, true);
        inj.PointerButton(id, MouseButton.Left, false);
        inj.Text(id, "typed-secret");
        host.Step(0);
        Assert.Equal("typed-secret", host.TextOf("pw"));
        AssertNoSecret(pw, "typed-secret");

        // A password manager sets the field through EditableText: the page sees the value, and still nobody can read it back.
        Assert.True(Call(pw, "org.a11y.atspi.EditableText", "SetTextContents", DBusValue.FromString("made-up-credential")).Body[0].GetBoolean());
        host.Step(0);
        Assert.Equal("made-up-credential", host.TextOf("pw"));
        AssertNoSecret(pw, "made-up-credential");
        Assert.False(Call(pw, "org.a11y.atspi.EditableText", "CopyText", DBusValue.FromInt32(0), DBusValue.FromInt32(4)).Body[0].GetBoolean());
        Assert.False(Call(pw, "org.a11y.atspi.EditableText", "CutText", DBusValue.FromInt32(0), DBusValue.FromInt32(4)).Body[0].GetBoolean());
        Assert.Equal("made-up-credential", host.TextOf("pw"));

        // An ordinary entry beside it is readable.
        Assert.Equal(79u, RoleOf(user));
    }

    private void AssertNoSecret((string, string) o, string secret)
    {
        var all = TextOfAll(o);
        Assert.Equal(secret.Length, all.Length);
        Assert.All(all, c => Assert.Equal('\u2022', c));
        foreach (var granularity in new[] { 0u, 1u, 2u, 3u, 4u })
        {
            var piece = Call(o, "org.a11y.atspi.Text", "GetTextAtOffset", DBusValue.FromInt32(1), DBusValue.FromUInt32(granularity)).Body[0].GetString();
            Assert.DoesNotContain(secret[..4], piece);
        }

        Assert.DoesNotContain("secret", NameOf(o));
        Assert.Equal(0, Call(o, "org.a11y.atspi.Text", "GetNSelections").Body[0].GetInt32());
    }
}
