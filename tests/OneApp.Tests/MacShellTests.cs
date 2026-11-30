using OneApp.Cocoa;
using OneApp.Internal;
using Xunit;

namespace OneApp.Tests;

// The parts of the macOS desktop services that need no Mac: how shortcuts are read, and the single-instance hand-over over a Unix socket.
public sealed class MacShellTests
{
    [Theory]
    [InlineData("Ctrl+S", "s", 1UL << 20)]
    [InlineData("Ctrl+Shift+O", "o", (1UL << 20) | (1UL << 17))]
    [InlineData("Alt+F5", "\uF708", 1UL << 19)]
    [InlineData("Enter", "\r", 0UL)]
    [InlineData("", "", 0UL)]
    public void MenuShortcutsBecomeKeyEquivalents(string shortcut, string key, ulong modifiers)
    {
        var (k, m) = MacShortcut.ParseKeyEquivalent(shortcut);
        Assert.Equal(key, k);
        Assert.Equal(modifiers, m);
    }

    [Fact]
    public void HotkeyTriggersBecomeVirtualKeyCodesAndCarbonModifiers()
    {
        var (code, modifiers, shown) = MacShortcut.ParseHotkey("CTRL+ALT+d");
        Assert.Equal(2u, code);
        Assert.Equal(4096u | 2048u, modifiers);
        Assert.Equal("Control+Option+D", shown);
        Assert.Equal(256u | 512u, MacShortcut.ParseHotkey("META+SHIFT+F1").Modifiers);
    }

    [Theory]
    [InlineData("CTRL+ALT")]
    [InlineData("CTRL+€")]
    public void ATriggerWithoutAKnownKeyIsRefusedByName(string trigger)
    {
        var ex = Assert.Throws<ShellUnavailableException>(() => MacShortcut.ParseHotkey(trigger));
        Assert.Equal("Global hotkeys", ex.Service);
    }

    [Fact]
    public async Task ASecondLaunchHandsItsArgumentsToTheFirst()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var id = "org.example.Single" + Guid.NewGuid().ToString("N");
        var received = new TaskCompletionSource<IReadOnlyList<string>>();
        using var first = LocalSingleInstance.Acquire(id, ["first"], a => received.TrySetResult(a));
        Assert.True(first.IsPrimary);

        using var second = LocalSingleInstance.Acquire(id, ["--open", "a b.txt"], _ => { });
        Assert.False(second.IsPrimary);
        var arguments = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(["--open", "a b.txt"], arguments);
    }

    [Fact]
    public void OnceTheFirstIsGoneTheNextLaunchBecomesTheRunningCopy()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var id = "org.example.Single" + Guid.NewGuid().ToString("N");
        LocalSingleInstance.Acquire(id, [], _ => { }).Dispose();
        using var again = LocalSingleInstance.Acquire(id, [], _ => { });
        Assert.True(again.IsPrimary);
    }
}
