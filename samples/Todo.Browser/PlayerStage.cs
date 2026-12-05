using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using OneApp.Browser;
using OneUI.Components;
using RecursiveAI.OneWebRuntime.Proxies;

// A script runtime's generated proxy classes are marked by attribute metadata name, so the component model needs no reference to it.
// These stand-ins let the sample show the seam with a hand-written vanilla custom element (see wwwroot/players.html).
namespace RecursiveAI.OneWebRuntime.Proxies
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class JsElementAttribute(string tagName) : Attribute
    {
        public string TagName { get; } = tagName;
    }
}

namespace TodoSample
{
    /// <summary>The typed stand-in for the page's <c>x-player</c> element: its properties are sent to the element as typed values.</summary>
    [JsElement("x-player")]
    [SupportedOSPlatform("browser")]
    public sealed class PlayerProxy(ElementHost host, int node)
    {
        public double Volume { get; set; }

        public bool Muted { get; set; }

        public string? Label { get; set; }

        /// <summary>The real element's tag name, read through the DOM node the bridge keeps for this id.</summary>
        public string TagName => host.NodeOf(node)?.GetPropertyAsString("tagName") ?? "(none)";
    }

    /// <summary>What a script runtime would provide: one proxy per node of one element.</summary>
    [SupportedOSPlatform("browser")]
    public sealed class PlayerProxies(ElementHost host) : IElementProxyHost
    {
        private readonly Dictionary<int, PlayerProxy> _proxies = [];

        public object GetProxy(int node, string tag)
        {
            if (!_proxies.TryGetValue(node, out PlayerProxy? p))
            {
                _proxies[node] = p = new PlayerProxy(host, node);
            }

            return p;
        }
    }

    /// <summary>A template with a typed script element (properties as typed values, <c>ref</c> to its proxy) and one without (events of any type).</summary>
    [SupportedOSPlatform("browser")]
    public partial class PlayerStage
    {
        [State]
        public partial double Volume { get; set; }

        [State]
        public partial bool Muted { get; set; }

        [State]
        public partial string Label { get; set; }

        [State]
        public partial string Status { get; set; }

        [State]
        public partial int Flashes { get; set; }

        public ElementRef<PlayerProxy> Player { get; } = new();

        public PlayerStage()
        {
            Volume = 0.25;
            Label = "intro";
            Status = "";
        }

        protected override void OnMounted() => Status = "proxy " + Player.Proxy.TagName;

        private void Louder() => Volume += 0.25;

        private void OnPing(DomEvent e) => Status = string.Create(CultureInfo.InvariantCulture, $"ping {e.Type} {++_pings}");

        private int _pings;
    }
}
