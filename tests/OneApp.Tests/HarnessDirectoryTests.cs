using System.Net.Sockets;
using System.Text;
using OneApp.Harness;

namespace OneApp.Tests;

public sealed class HarnessDirectoryTests
{
    // The temp folder macOS gives every user, which is what overflowed the socket address before the folder was chosen by measuring.
    private const string MacTemp = "/var/folders/km/y0zhn31137d6s5t2x5y888cw0000gn/T/";

    [Fact]
    public void TheMacTempFolderIsKeptWhenItFits()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(MacTemp + "oneapp-harness-someone", HarnessDirectory.Choose("someone", [MacTemp, "/tmp"]));
    }

    [Fact]
    public void AShortTempFolderIsUsed()
    {
        var dir = HarnessDirectory.Choose("someone", ["/tmp/x", "/tmp"]);
        Assert.Equal(Path.Combine("/tmp/x", "oneapp-harness-someone"), dir);
    }

    [Fact]
    public void ALongTempFolderFallsBackToTmpSoEverySocketPathFits()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // The macOS temp folder alone fits a short user name, so the name here is long enough to push it over.
        const string user = "a.rather.long.user.name.for.test";
        var dir = HarnessDirectory.Choose(user, [MacTemp, "/tmp"]);
        Assert.Equal("/tmp/oneapp-harness-" + user, dir);
        // The longest name the harness binds in it: a ten-digit pid.
        Assert.True(Encoding.UTF8.GetByteCount(Path.Combine(dir, "2147483647.sock")) <= HarnessDirectory.MaxSocketPathBytes);
    }

    [Fact]
    public void ALongUserNameStillGetsAFittingFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = HarnessDirectory.Choose(new string('u', 90), [MacTemp, "/tmp"]);
        Assert.True(Encoding.UTF8.GetByteCount(Path.Combine(dir, "2147483647.sock")) <= HarnessDirectory.MaxSocketPathBytes);
        Assert.NotEqual(dir, HarnessDirectory.Choose(new string('v', 90), [MacTemp, "/tmp"]));
    }

    [Fact]
    public void ATooLongExplicitPathIsRefusedWithAClearMessage()
    {
        var path = "/tmp/" + new string('a', 120) + ".sock";
        var ex = Assert.Throws<IOException>(() => HarnessDirectory.CheckSocketPath(path));
        Assert.Contains("unix:auto", ex.Message, StringComparison.Ordinal);
        HarnessDirectory.CheckSocketPath("/tmp/ok.sock");
    }

    [Fact]
    public void TheChosenFolderIsPrivateAndASocketCanBeBoundInIt()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = HarnessDirectory.Resolve();
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(dir));
        var path = Path.Combine(dir, "2147483647.sock");
        File.Delete(path);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));
        File.Delete(path);
    }
}
