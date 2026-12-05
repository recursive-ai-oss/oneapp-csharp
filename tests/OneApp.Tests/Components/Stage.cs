using OneUI.Components;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneWebRuntime.Proxies;

// What a script runtime generates for a script-defined element: the attributes are matched by their metadata name, so the component model needs no reference.
namespace RecursiveAI.OneWebRuntime.Proxies
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class JsElementAttribute(string tagName) : Attribute
    {
        public string TagName { get; } = tagName;
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Event | AttributeTargets.Method)]
    public sealed class JsNameAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
    }
}

namespace OneApp.Tests
{
    public sealed class TimeEventArgs(double seconds) : EventArgs
    {
        public double Seconds { get; } = seconds;
    }

    [JsElement("x-player")]
    public sealed class PlayerProxy(MutableNode element)
    {
        /// <summary>The document's element this proxy stands for.</summary>
        public MutableNode Element { get; } = element;

        public string? Src { get; set; }

        public int? Volume { get; set; }

        public bool Muted { get; set; }

        public int? Cap { get; set; }

        [JsName("time-changed")]
        public event Action<TimeEventArgs>? TimeChanged;

        public event Action? Ready;

        public void RaiseTime(double seconds) => TimeChanged?.Invoke(new TimeEventArgs(seconds));

        public void RaiseReady() => Ready?.Invoke();
    }

    public partial class Stage
    {
        [State]
        public partial string Source { get; set; }

        [State]
        public partial int Volume { get; set; }

        [State]
        public partial bool Muted { get; set; }

        [State]
        public partial int? Cap { get; set; }

        [State]
        public partial double Seconds { get; set; }

        [State]
        public partial bool IsReady { get; set; }

        [State]
        public partial int Raw { get; set; }

        public ElementRef<PlayerProxy> Player { get; } = new();

        private void OnTime(TimeEventArgs a) => Seconds = a.Seconds;
    }
}
