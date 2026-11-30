using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>Mounts a component on the reference document the way an app host does.</summary>
internal sealed class Page<T> where T : Component
{
    public Page(T component)
    {
        Dom = new ReferenceDocument();
        Context = new UiContext(Dom);
        Dom.Context = Context;
        Component = Context.Mount(component);
    }

    public ReferenceDocument Dom { get; }

    public UiContext Context { get; }

    public T Component { get; }

    public DomNode Q(string selector) => Dom.Require(selector);

    public string? Attr(string selector, string name) => Q(selector).GetAttribute(name);

    public bool Has(string selector, string cls) => Q(selector).Classes.Contains(cls);

    /// <summary>
    /// Presses a key on an element and then does what a browser or onerender does with a button: Enter activates on key down and Space
    /// on key up, unless the key press was cancelled. The reference document dispatches keys but leaves that default action to the engine.
    /// </summary>
    public bool Key(string selector, string key)
    {
        DomNode n = Q(selector);
        DomEvent down = Dom.Dispatch(selector, id => new KeyboardEvent("keydown") { Target = id, Key = key, Code = key });
        Dom.Dispatch(selector, id => new KeyboardEvent("keyup") { Target = id, Key = key, Code = key });
        if (!down.DefaultPrevented && key is " " or "Enter" && n.Tag == "button" && n.GetAttribute("disabled") is null)
        {
            Dom.Click(selector);
        }

        return down.DefaultPrevented;
    }
}
