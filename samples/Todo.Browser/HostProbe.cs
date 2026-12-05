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

        [State]
        public partial string Report { get; set; }

        public HostProbe(ElementHost host, string atProxies)
        {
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

        /// <summary>The element's tag and the root's node name, the way a script runtime would read them.</summary>
        public static string Describe(ElementHost host) =>
            host.Element.GetPropertyAsString("localName") + "/" + host.RenderRoot.GetPropertyAsString("nodeName")
            + (host.Element.GetPropertyAsBoolean("isConnected") == true ? "/connected" : "/detached");
    }
}
