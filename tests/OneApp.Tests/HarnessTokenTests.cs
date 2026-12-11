using OneApp.Harness;

namespace OneApp.Tests;

public sealed class HarnessTokenTests
{
    // The token of a TCP listener is the only thing keeping another app on the device out. It must also never reach for the OpenSSL bindings
    // (System.Security.Cryptography.RandomNumberGenerator): an Android app has none and the first call ends the process. That part is checked on the
    // emulator, since a desktop test cannot tell; this test holds the shape.
    [Fact]
    public void ATokenIs48HexCharactersAndNeverRepeats()
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var token = HarnessToken.Create();
            Assert.Equal(48, token.Length);
            Assert.All(token, c => Assert.True(c is >= '0' and <= '9' or >= 'a' and <= 'f', $"'{c}' is not lower-case hexadecimal"));
            Assert.True(seen.Add(token), "a token repeated");
        }
    }
}
