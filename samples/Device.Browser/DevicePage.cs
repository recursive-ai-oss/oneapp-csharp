using System.Globalization;
using OneApp.Browser;
using OneApp.Device;
using OneUI.Components;

namespace DeviceSample;

/// <summary>Position, camera and "confirm it's you" through the browser host: the same calls and types as the native shell's.</summary>
public partial class DevicePage
{
    private IDisposable? _watch;

    [State]
    public partial string Log { get; set; }

    public DevicePage() => Log = "ready";

    private void Say(string line) => Log = line + "\n" + Log;

    private static string Describe(GeoPosition p) =>
        string.Create(CultureInfo.InvariantCulture, $"position lat={p.Latitude:0.####} lon={p.Longitude:0.####} acc={p.Accuracy:0.#}");

    private void Position() => _ = PositionAsync();

    private async Task PositionAsync()
    {
        try
        {
            Say(Describe(await BrowserHost.GetPositionAsync(new GeolocationOptions { Timeout = TimeSpan.FromSeconds(10) })));
        }
        catch (GeolocationException e)
        {
            Say("position error " + e.Code);
        }
        catch (DeviceUnavailableException e)
        {
            Say("position unavailable " + e.Service);
        }
    }

    private void ToggleWatch()
    {
        if (_watch is not null)
        {
            _watch.Dispose();
            _watch = null;
            Say("watch stopped");
            return;
        }

        _watch = BrowserHost.WatchPosition(p => Say("watch " + Describe(p)), e => Say("watch error " + e.GetType().Name));
        Say("watch started");
    }

    private void Photo() => _ = PhotoAsync();

    private async Task PhotoAsync()
    {
        using var file = await BrowserHost.CaptureAsync(new CaptureOptions());
        if (file is null)
        {
            Say("capture cancelled");
            return;
        }

        using var s = file.OpenRead();
        var head = new byte[4];
        var n = await s.ReadAsync(head);
        Say($"capture {file.Name} length={file.Length} type={file.MimeType} head={Convert.ToHexString(head, 0, n)}");
    }

    private void Confirm() => _ = ConfirmAsync();

    private async Task ConfirmAsync()
    {
        Say("can " + await BrowserHost.CanConfirmPresenceAsync());
        Say("confirm " + await BrowserHost.ConfirmPresenceAsync("Confirm it is you"));
    }

    private void Changed() => Say("input changed");
}
