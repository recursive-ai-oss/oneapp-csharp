using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The functions the bridge module provides to .NET (<c>[JSImport]</c>).</summary>
[SupportedOSPlatform("browser")]
internal static partial class Interop
{
    private const string Module = "oneui-bridge";

    /// <summary>Calls <c>customElements.define</c> for a tag.</summary>
    [JSImport("define", Module)]
    internal static partial void Define(string tag, bool shadow, [JSMarshalAs<JSType.Array<JSType.String>>] string[] attributes);

    /// <summary>Applies one packed commit (see <see cref="ChangeEncoder"/>) to an element's DOM. The span is only valid during the call.</summary>
    [JSImport("apply", Module)]
    internal static partial void Apply(int host, [JSMarshalAs<JSType.MemoryView>] Span<byte> packed);

    /// <summary>Dispatches a <c>CustomEvent</c> on an element.</summary>
    [JSImport("emit", Module)]
    internal static partial void Emit(int host, string type, string? detail);

    /// <summary>Dispatches a <c>CustomEvent</c> whose detail is parsed from JSON.</summary>
    [JSImport("emitJson", Module)]
    internal static partial void EmitJson(int host, string type, string detailJson);
}

/// <summary>The functions .NET provides to the bridge module (<c>[JSExport]</c>). Every call arrives on the UI thread.</summary>
[SupportedOSPlatform("browser")]
internal static partial class Exports
{
    /// <summary>Creates the component and context for a new element. The element is not mounted yet.</summary>
    [JSExport]
    internal static void Create(string tag, int host) => Registry.Create(tag, host);

    /// <summary>Sets a parameter from an attribute or property (a <see langword="null"/> value means removed).</summary>
    [JSExport]
    internal static void SetParam(int host, string name, string? value) => Registry.Get(host).SetParam(name, value);

    /// <summary>Mounts the element's component; its first commit is applied before this returns.</summary>
    [JSExport]
    internal static void Mount(int host)
    {
        Instance i = Registry.Get(host);
        if (!i.Mounted)
        {
            i.Mounted = true;
            i.Context.Mount(i.Component);
        }
    }

    /// <summary>Unmounts the element's component (its removals are applied before this returns).</summary>
    [JSExport]
    internal static void Unmount(int host)
    {
        Instance i = Registry.Get(host);
        if (i.Mounted)
        {
            i.Mounted = false;
            i.Context.Unmount(i.Component);
        }
    }

    /// <summary>Forgets an element for good. It must be unmounted first.</summary>
    [JSExport]
    internal static void Destroy(int host) => Registry.Destroy(host);

    /// <summary>
    /// Delivers a DOM event to the listeners registered on <paramref name="node"/>. The payload is the same for every type; the class
    /// that <see cref="DomEvents.PayloadOf"/> names for the type reads the fields it needs. Returns bit 0 when a handler stopped
    /// propagation and bit 1 when one cancelled the default action; the bridge applies both to the real event.
    /// </summary>
    [JSExport]
    internal static int Dispatch(
        int host, int node, int target, string type, int modifiers, int button, double x, double y, double dx, double dy,
        string key, string code, int flags, string value, int related)
    {
        Instance i = Registry.Get(host);
        EventModifiers mods = (EventModifiers)(modifiers & 15);
        Type? payload = DomEvents.PayloadOf(type);
        DomEvent e;
        if (payload == typeof(MouseEvent))
        {
            e = new MouseEvent(type) { Target = target, Button = button, ClientX = x, ClientY = y, DeltaX = dx, DeltaY = dy, Modifiers = mods };
        }
        else if (payload == typeof(KeyboardEvent))
        {
            e = new KeyboardEvent(type) { Target = target, Key = key, Code = code, Repeat = (flags & 1) != 0, Modifiers = mods };
        }
        else if (payload == typeof(InputEvent))
        {
            e = new InputEvent(type) { Target = target, Value = value, Checked = (flags & 2) != 0 };
        }
        else if (payload == typeof(FocusEvent))
        {
            e = new FocusEvent(type) { Target = target, RelatedTarget = related };
        }
        else
        {
            e = new DomEvent(type) { Target = target };
        }

        i.Context.Dispatch(node, e);
        return (e.PropagationStopped ? 1 : 0) | (e.DefaultPrevented ? 2 : 0);
    }
}
