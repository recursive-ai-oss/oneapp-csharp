using System.Diagnostics;
using System.Text.Json;
using OneApp.Browser.Internal;
using OneUI.Components;
using Xunit;

namespace OneApp.Browser.Tests;

/// <summary>
/// The scroll changes of protocol 3 through the real encoder and the real bridge script, run under Node with a recording stand-in for the
/// DOM. They skip when Node is not installed.
/// </summary>
public sealed class ScrollBridgeTests
{
    private static ChangeSet MakeSet(long sequence, params Change[] changes) =>
        (ChangeSet)Activator.CreateInstance(typeof(ChangeSet), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, [sequence, changes], null)!;

    private const string Driver = """
        import { readFileSync, writeFileSync } from 'node:fs';
        import { pathToFileURL } from 'node:url';
        const [, , script, hexFile] = process.argv;
        // The module keeps apply and the host class private; expose them to this test only, on a copy.
        const copy = script + '.test.mjs';
        writeFileSync(copy, readFileSync(script, 'utf8') + '\nglobalThis.__bridge = { apply, hosts, Host };\n');
        const calls = [];
        const el = (tag) => ({
          nodeType: 1, tag, isConnected: true, firstChild: null, nextSibling: null, parentNode: null,
          scrollIntoView(o) { calls.push(['scrollIntoView', tag, o]); },
          scrollTo(o) { calls.push(['scrollTo', tag, o]); },
          scrollBy(o) { calls.push(['scrollBy', tag, o]); },
          showModal() { calls.push(['showModal', tag]); }, show() { calls.push(['show', tag]); },
          close(...a) { calls.push(['close', tag, ...a]); }, showPopover() { calls.push(['showPopover', tag]); },
          hidePopover() { calls.push(['hidePopover', tag]); }, togglePopover(...a) { calls.push(['togglePopover', tag, ...a]); },
          requestFullscreen() { calls.push(['requestFullscreen', tag]); return Promise.resolve(); },
          insertBefore(c) { this.firstChild = c; }, setAttribute() {}, addEventListener() {},
        });
        globalThis.document = { exitFullscreen() { calls.push(['exitFullscreen']); return Promise.resolve(); }, createElement: el, createTextNode: (t) => ({ nodeType: 3, data: t }) };
        await import(pathToFileURL(copy));
        const { apply, hosts, Host } = globalThis.__bridge;
        hosts.set(1, new Host(1, {}, el('root'), false));
        const bytes = Uint8Array.from(Buffer.from(readFileSync(hexFile, 'utf8').trim(), 'hex'));
        let error = null;
        try { apply(1, bytes); } catch (e) { error = e.message; }
        console.log(JSON.stringify({ calls, error, node: hosts.get(1).nodes.get(2) ?? null }));
        """;

    private static (JsonElement Calls, string? Error, JsonElement Node)? RunNode(byte[] packed)
    {
        string? node = NodePaths.FirstOrDefault(File.Exists);
        if (node is null)
        {
            return null;
        }

        string dir = Path.Combine(Path.GetTempPath(), "oneapp-scroll-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string script = Path.Combine(dir, "oneui-browser.js");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "oneui-browser.js"), script);
            string driver = Path.Combine(dir, "driver.mjs");
            File.WriteAllText(driver, Driver);
            string hex = Path.Combine(dir, "commit.hex");
            File.WriteAllText(hex, Convert.ToHexString(packed));
            var psi = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add(driver);
            psi.ArgumentList.Add(script);
            psi.ArgumentList.Add(hex);
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, err);
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;
            return (root.GetProperty("calls").Clone(), root.GetProperty("error").ValueKind == JsonValueKind.Null ? null : root.GetProperty("error").GetString(), root.GetProperty("node").Clone());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static readonly string[] NodePaths = ["/usr/bin/node", "/usr/local/bin/node"];

    private static readonly Change[] Create =
    [
        new(ChangeKind.CreateElement, 2, Name: "div"),
        new(ChangeKind.Insert, 1, 2, 0),
    ];

    [Fact]
    public void TheOpsReachTheDomWithTheirOptions()
    {
        var set = MakeSet(1, [.. Create,
            new Change(ChangeKind.ScrollIntoView, 2, Other: 1, Name: "center", Value: "end"),
            new Change(ChangeKind.ScrollTo, 2, Other: 0, Name: null, Value: "40.5"),
            new Change(ChangeKind.ScrollTo, 2, Other: 2, Name: "12", Value: null),
            new Change(ChangeKind.ScrollBy, 2, Other: 1, Name: null, Value: "-30"),
            new Change(ChangeKind.ScrollBy, 2, Other: 1, Name: "NaN", Value: "Infinity")]);
        var result = RunNode(new ChangeEncoder().Encode(set).ToArray());
        if (result is null)
        {
            return; // no Node here
        }

        Assert.Null(result.Value.Error);
        string json = result.Value.Calls.GetRawText();
        var calls = result.Value.Calls.EnumerateArray().ToArray();
        Assert.Equal(5, calls.Length);
        Assert.Equal("""["scrollIntoView","div",{"block":"center","inline":"end","behavior":"instant"}]""", calls[0].GetRawText());
        Assert.Equal("""["scrollTo","div",{"behavior":"auto","top":40.5}]""", calls[1].GetRawText());
        Assert.Equal("""["scrollTo","div",{"behavior":"smooth","left":12}]""", calls[2].GetRawText());
        Assert.Equal("""["scrollBy","div",{"behavior":"instant","top":-30}]""", calls[3].GetRawText());
        Assert.Equal("""["scrollBy","div",{"behavior":"instant","left":0,"top":0}]""", calls[4].GetRawText());
        Assert.DoesNotContain("null", json);
    }

    [Fact]
    public void DialogPopoverAndFullscreenCommandsCallTheDomMethodsOnceTheCommitIsApplied()
    {
        var set = MakeSet(1, [.. Create,
            new Change(ChangeKind.ShowModal, 2),
            new Change(ChangeKind.ShowDialog, 2),
            new Change(ChangeKind.CloseDialog, 2, Value: "ok"),
            new Change(ChangeKind.CloseDialog, 2),
            new Change(ChangeKind.ShowPopover, 2),
            new Change(ChangeKind.HidePopover, 2),
            new Change(ChangeKind.TogglePopover, 2, Value: "true"),
            new Change(ChangeKind.TogglePopover, 2),
            new Change(ChangeKind.RequestFullscreen, 2),
            new Change(ChangeKind.ExitFullscreen, 0)]);
        Assert.Equal(6, set.Version);
        var result = RunNode(new ChangeEncoder().Encode(set).ToArray());
        if (result is null)
        {
            return;
        }

        Assert.Null(result.Value.Error);
        Assert.Equal(
            """[["showModal","div"],["show","div"],["close","div","ok"],["close","div"],["showPopover","div"],["hidePopover","div"],["togglePopover","div",true],["togglePopover","div"],["requestFullscreen","div"],["exitFullscreen"]]""",
            result.Value.Calls.GetRawText());
    }

    [Fact]
    public void VersionFourIsAcceptedAndSevenIsRefusedWithTheTypedMessage()
    {
        // A typed property needs protocol 4, so the set is written at 4 whichever version the producer would pick for the rest.
        byte[] ok = new ChangeEncoder().Encode(MakeSet(1, [.. Create, new Change(ChangeKind.SetProperty, 2, Name: "volume", Value: "0.5") { ValueKind = PropertyKind.Number, Number = 0.5 }])).ToArray();
        Assert.Equal(1, ok[0]);
        Assert.Equal(4, ok[1]); // format, then protocol version
        var accepted = RunNode(ok);
        if (accepted is null)
        {
            return;
        }

        Assert.Null(accepted.Value.Error);

        byte[] four = (byte[])ok.Clone();
        four[1] = 7;
        var refused = RunNode(four);
        Assert.Contains("change-set protocol version 7 is not supported (this bridge applies 1 to 6)", refused!.Value.Error);
    }

    [Fact]
    public void ATypedPropertyIsSetOnTheElementAsNullTextBooleanOrNumber()
    {
        var set = MakeSet(1, [.. Create,
            new Change(ChangeKind.SetProperty, 2, Name: "volume", Value: "0.5") { ValueKind = PropertyKind.Number, Number = 0.5 },
            new Change(ChangeKind.SetProperty, 2, Name: "muted", Value: "false") { ValueKind = PropertyKind.Boolean },
            new Change(ChangeKind.SetProperty, 2, Name: "armed", Value: "true") { ValueKind = PropertyKind.Boolean, Number = 1 },
            new Change(ChangeKind.SetProperty, 2, Name: "label", Value: "7") { ValueKind = PropertyKind.Text },
            new Change(ChangeKind.SetProperty, 2, Name: "gone", Value: null) { ValueKind = PropertyKind.Null },
            new Change(ChangeKind.SetProperty, 2, Name: "legacy", Value: "text")]);
        var result = RunNode(new ChangeEncoder().Encode(set).ToArray());
        if (result is null)
        {
            return;
        }

        Assert.Null(result.Value.Error);
        var node = result.Value.Node;
        Assert.Equal(JsonValueKind.Number, node.GetProperty("volume").ValueKind);
        Assert.Equal(0.5, node.GetProperty("volume").GetDouble());
        Assert.Equal(JsonValueKind.False, node.GetProperty("muted").ValueKind);
        Assert.Equal(JsonValueKind.True, node.GetProperty("armed").ValueKind);
        Assert.Equal("7", node.GetProperty("label").GetString());
        Assert.Equal(JsonValueKind.Null, node.GetProperty("gone").ValueKind);
        Assert.Equal("text", node.GetProperty("legacy").GetString());
    }

    [Fact]
    public void ACommitOfProtocolThreeStillAppliesItsPropertyAsText()
    {
        // A version 3 producer writes SetProperty without the kind byte; the typed form of an untyped value is one trailing 0 byte, so drop it.
        // A set written at 4 carries that byte; one written at the lowest version that expresses it (1 here) has none.
        byte[] written = new ChangeEncoder().Encode(MakeSet(1, [.. Create, new Change(ChangeKind.SetProperty, 2, Name: "value", Value: "abc")])).ToArray();
        byte[] v3 = written[1] >= 4 ? written[..^1] : written;
        v3[1] = 3;
        var result = RunNode(v3);
        if (result is null)
        {
            return;
        }

        Assert.Null(result.Value.Error);
        Assert.Equal("abc", result.Value.Node.GetProperty("value").GetString());
    }

    [Fact]
    public void TheEncoderWritesScrollOpsWithNullAxesAsZero()
    {
        var enc = new ChangeEncoder();
        var span = enc.Encode(MakeSet(1, new Change(ChangeKind.ScrollTo, 2, Other: 2, Name: null, Value: "7")));
        // Ends with: kind 19, node 2, left 0 (null), top = pool index 0 + 1, behavior 2.
        Assert.Equal([(byte)ChangeKind.ScrollTo, 2, 0, 1, 2], span[^5..].ToArray());
        Assert.Equal(19, (int)ChangeKind.ScrollTo);
    }
}
