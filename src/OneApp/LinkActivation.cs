namespace OneApp;

/// <summary>What a followed link points to.</summary>
public enum LinkKind : byte
{
    /// <summary>An address another program opens: an absolute <c>http</c>, <c>https</c>, <c>mailto</c> or <c>tel</c> URL (a relative address counts once the page's base address makes it one).</summary>
    External,

    /// <summary>A place in the page itself: <c>#id</c>, <c>#top</c> or <c>#</c>. The default scrolls it into view.</summary>
    Fragment,

    /// <summary>Anything else: a relative address with no base, a <c>file:</c> address, a scheme only the app knows. OneApp does nothing with it unless the app handles it.</summary>
    Other,
}

/// <summary>
/// A link was followed: the user clicked an <c>&lt;a href&gt;</c> or <c>&lt;area href&gt;</c>, or pressed Enter on a focused one, and nothing cancelled the
/// click (HTML Living Standard §4.6.4, following hyperlinks). Handlers see it before the default action; set <see cref="Handled"/> to take the link over.
/// </summary>
/// <remarks>Raised on the UI thread by <see cref="AppWindow.LinkActivated"/> and then <see cref="AppHost.LinkActivated"/>.</remarks>
public sealed class LinkActivation
{
    internal LinkActivation(AppWindow window, string href, string? target, string? resolved, LinkKind kind, string fragment)
    {
        Window = window;
        Href = href;
        Target = target;
        Url = resolved ?? href;
        Kind = kind;
        Fragment = fragment;
    }

    /// <summary>The window that holds the link.</summary>
    public AppWindow Window { get; }

    /// <summary>The <c>href</c> as written in the page.</summary>
    public string Href { get; }

    /// <summary>
    /// The address with the page's base address applied (<see cref="AppOptions.BaseUrl"/> and <c>&lt;base href&gt;</c>), as an absolute address when
    /// there is one, else <see cref="Href"/>. For a fragment link it includes the base address when there is one.
    /// </summary>
    public string Url { get; }

    /// <summary>The link's <c>target</c> attribute (<c>_blank</c>, a frame name), or null.</summary>
    public string? Target { get; }

    /// <summary>What the link points to; the default action depends on it.</summary>
    public LinkKind Kind { get; }

    /// <summary>For <see cref="LinkKind.Fragment"/>, the fragment without the <c>#</c>, percent-decoded; empty for a bare <c>#</c>. Empty for the other kinds.</summary>
    public string Fragment { get; }

    /// <summary>
    /// Set to true to skip the default action: the app has dealt with the link. Handlers on the window run first, then handlers on the host; the
    /// later ones still run when an earlier one set it, and can read it.
    /// </summary>
    public bool Handled { get; set; }
}

/// <summary>What a window's key hooks are told about a key press or release.</summary>
/// <remarks>Raised on the UI thread by <see cref="AppWindow.PreviewKey"/> and <see cref="AppWindow.KeyUnhandled"/>.</remarks>
public sealed class WindowKey
{
    internal WindowKey(AppWindow window, OnePlatform.Key physical, string key, string code, bool down, OnePlatform.KeyModifiers modifiers)
    {
        Window = window;
        PhysicalKey = physical;
        Key = key;
        Code = code;
        IsDown = down;
        Modifiers = modifiers;
    }

    /// <summary>The window that has the key.</summary>
    public AppWindow Window { get; }

    /// <summary>The key by its position on the keyboard, as OnePlatform names it.</summary>
    public OnePlatform.Key PhysicalKey { get; }

    /// <summary>The DOM <c>KeyboardEvent.key</c> value (UI Events): <c>"a"</c>, <c>"A"</c> with Shift, <c>"Enter"</c>, <c>"Escape"</c>, <c>"F5"</c>.</summary>
    public string Key { get; }

    /// <summary>The DOM <c>KeyboardEvent.code</c> value: <c>"KeyK"</c>, <c>"Enter"</c>.</summary>
    public string Code { get; }

    /// <summary>True for a key press (<c>keydown</c>), false for a release (<c>keyup</c>).</summary>
    public bool IsDown { get; }

    /// <summary>The modifier keys held with it.</summary>
    public OnePlatform.KeyModifiers Modifiers { get; }

    /// <summary>
    /// Set to true to take the key. In <see cref="AppWindow.PreviewKey"/> the page never sees it (and a character it would have typed is not typed);
    /// in <see cref="AppWindow.KeyUnhandled"/> it stops later handlers' default actions in the app, such as an access key, from running.
    /// </summary>
    public bool Handled { get; set; }
}
