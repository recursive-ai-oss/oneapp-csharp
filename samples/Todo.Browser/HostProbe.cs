using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using OneApp.Browser;
using OneUI.Components;

namespace TodoSample
{
    /// <summary>
    /// Reads <see cref="ElementHost.Element"/> and <see cref="ElementHost.RenderRoot"/> where a script runtime would: while the host is being
    /// made. The page shows what it found (see wwwroot/hostprobe.html).
    /// </summary>
    [SupportedOSPlatform("browser")]
    public partial class HostProbe
    {
        private static readonly Dictionary<string, List<ElementHost>> Earlier = [];

        private readonly string _atCreate;
        private readonly ElementHost _host;

        [State]
        public partial string Report { get; set; }

        [State]
        public partial string Full { get; set; }

        [State]
        public partial string Ratio { get; set; }

        public HostProbe(ElementHost host, string atProxies)
        {
            _host = host;
            Full = "";
            Ratio = "";
            _atCreate = Describe(host);
            string stale = "";
            string tag = host.Element.GetPropertyAsString("localName") ?? "";
            if (!Earlier.TryGetValue(tag, out List<ElementHost>? before))
            {
                Earlier[tag] = before = [];
            }

            foreach (ElementHost old in before)
            {
                try
                {
                    _ = old.Element;
                    stale += " stale:readable";
                }
                catch (InvalidOperationException)
                {
                    stale += " stale:throws";
                }
            }

            before.Add(host);
            Report = $"proxies[{atProxies}] create[{_atCreate}]{stale}";
        }

        // Enters or leaves fullscreen with the element, through the Fullscreen API; the browser wants this to run from a click.
        private async void ToggleFullscreen()
        {
            try
            {
                await _host.SetFullscreenAsync(!_host.IsFullscreen);
                Full = "fullscreen:" + (_host.IsFullscreen ? "on" : "off");
            }
            catch (JSException ex)
            {
                Full = "refused:" + ex.Message;
            }
        }

        // The browser prints and owns zoom: print opens its dialog and the ratio is what it reports.
        private void PrintPage()
        {
            BrowserHost.Print();
            Ratio = "ratio:" + BrowserHost.DevicePixelRatio.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The element's tag and the root's node name, the way a script runtime would read them.</summary>
        public static string Describe(ElementHost host) =>
            host.Element.GetPropertyAsString("localName") + "/" + host.RenderRoot.GetPropertyAsString("nodeName")
            + (host.Element.GetPropertyAsBoolean("isConnected") == true ? "/connected" : "/detached");
    }
}
