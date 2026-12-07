using OnePlatform;
using OneRender.Style;
using OneUI;

namespace OneApp;

/// <summary>
/// Maps the CSS <c>cursor</c> keywords, as the page engine and OneUI's builder name them, onto the platform's pointer shapes (CSS UI 4 section 5.1).
/// Windows that show a markup component apply the shape under the pointer by themselves; a host that draws a builder tree itself uses
/// <see cref="From(CursorShape)"/> with <see cref="OnePlatform.Window.SetCursor"/>.
/// </summary>
public static class CursorMapping
{
    /// <summary>The pointer shape for a keyword reported by the page engine. <c>auto</c> never reaches here (the page resolves it) and maps to the arrow.</summary>
    /// <param name="kind">The keyword.</param>
    /// <returns>The shape. <see cref="CursorKind.None"/> has no shape of its own (the cursor is hidden instead) and gives the arrow.</returns>
    public static SystemCursor From(CursorKind kind) => kind switch
    {
        CursorKind.ContextMenu => SystemCursor.ContextMenu,
        CursorKind.Help => SystemCursor.Help,
        CursorKind.PointingHand => SystemCursor.PointingHand,
        CursorKind.Progress => SystemCursor.Progress,
        CursorKind.Wait => SystemCursor.Wait,
        CursorKind.Cell => SystemCursor.Cell,
        CursorKind.Crosshair => SystemCursor.Crosshair,
        CursorKind.Text => SystemCursor.Text,
        CursorKind.VerticalText => SystemCursor.VerticalText,
        CursorKind.Alias => SystemCursor.Alias,
        CursorKind.Copy => SystemCursor.Copy,
        CursorKind.Move => SystemCursor.Move,
        CursorKind.NoDrop => SystemCursor.NoDrop,
        CursorKind.NotAllowed => SystemCursor.NotAllowed,
        CursorKind.Grab => SystemCursor.Grab,
        CursorKind.Grabbing => SystemCursor.Grabbing,
        CursorKind.EResize => SystemCursor.EResize,
        CursorKind.NResize => SystemCursor.NResize,
        CursorKind.NeResize => SystemCursor.NeResize,
        CursorKind.NwResize => SystemCursor.NwResize,
        CursorKind.SResize => SystemCursor.SResize,
        CursorKind.SeResize => SystemCursor.SeResize,
        CursorKind.SwResize => SystemCursor.SwResize,
        CursorKind.WResize => SystemCursor.WResize,
        CursorKind.EwResize => SystemCursor.EwResize,
        CursorKind.NsResize => SystemCursor.NsResize,
        CursorKind.NeswResize => SystemCursor.NeswResize,
        CursorKind.NwseResize => SystemCursor.NwseResize,
        CursorKind.ColResize => SystemCursor.ColResize,
        CursorKind.RowResize => SystemCursor.RowResize,
        CursorKind.AllScroll => SystemCursor.AllScroll,
        CursorKind.ZoomIn => SystemCursor.ZoomIn,
        CursorKind.ZoomOut => SystemCursor.ZoomOut,
        _ => SystemCursor.Default,
    };

    /// <summary>The pointer shape for a keyword of OneUI's builder. <see cref="CursorShape.Hand"/> is <c>cursor: pointer</c>.</summary>
    /// <param name="shape">The keyword, as <see cref="UiTree.Cursor"/> returns it (never <see cref="CursorShape.Auto"/>; it maps to the arrow).</param>
    /// <returns>The shape. <see cref="CursorShape.None"/> has no shape of its own (hide the cursor instead) and gives the arrow.</returns>
    public static SystemCursor From(CursorShape shape) => shape switch
    {
        CursorShape.Hand => SystemCursor.PointingHand,
        CursorShape.Text => SystemCursor.Text,
        CursorShape.Grab => SystemCursor.Grab,
        CursorShape.NotAllowed => SystemCursor.NotAllowed,
        CursorShape.ContextMenu => SystemCursor.ContextMenu,
        CursorShape.Help => SystemCursor.Help,
        CursorShape.Progress => SystemCursor.Progress,
        CursorShape.Wait => SystemCursor.Wait,
        CursorShape.Cell => SystemCursor.Cell,
        CursorShape.Crosshair => SystemCursor.Crosshair,
        CursorShape.VerticalText => SystemCursor.VerticalText,
        CursorShape.Alias => SystemCursor.Alias,
        CursorShape.Copy => SystemCursor.Copy,
        CursorShape.Move => SystemCursor.Move,
        CursorShape.NoDrop => SystemCursor.NoDrop,
        CursorShape.Grabbing => SystemCursor.Grabbing,
        CursorShape.AllScroll => SystemCursor.AllScroll,
        CursorShape.ColResize => SystemCursor.ColResize,
        CursorShape.RowResize => SystemCursor.RowResize,
        CursorShape.NResize => SystemCursor.NResize,
        CursorShape.EResize => SystemCursor.EResize,
        CursorShape.SResize => SystemCursor.SResize,
        CursorShape.WResize => SystemCursor.WResize,
        CursorShape.NeResize => SystemCursor.NeResize,
        CursorShape.NwResize => SystemCursor.NwResize,
        CursorShape.SeResize => SystemCursor.SeResize,
        CursorShape.SwResize => SystemCursor.SwResize,
        CursorShape.EwResize => SystemCursor.EwResize,
        CursorShape.NsResize => SystemCursor.NsResize,
        CursorShape.NeswResize => SystemCursor.NeswResize,
        CursorShape.NwseResize => SystemCursor.NwseResize,
        CursorShape.ZoomIn => SystemCursor.ZoomIn,
        CursorShape.ZoomOut => SystemCursor.ZoomOut,
        _ => SystemCursor.Default,
    };

    /// <summary>The CSS keyword for a pointer shape (<c>pointer</c> for <see cref="SystemCursor.PointingHand"/>).</summary>
    /// <param name="cursor">The shape.</param>
    /// <returns>The keyword, as written in a style sheet.</returns>
    public static string Keyword(SystemCursor cursor) => cursor switch
    {
        SystemCursor.PointingHand => "pointer",
        SystemCursor.ContextMenu => "context-menu",
        SystemCursor.VerticalText => "vertical-text",
        SystemCursor.NoDrop => "no-drop",
        SystemCursor.NotAllowed => "not-allowed",
        SystemCursor.AllScroll => "all-scroll",
        SystemCursor.ColResize => "col-resize",
        SystemCursor.RowResize => "row-resize",
        SystemCursor.NResize => "n-resize",
        SystemCursor.EResize => "e-resize",
        SystemCursor.SResize => "s-resize",
        SystemCursor.WResize => "w-resize",
        SystemCursor.NeResize => "ne-resize",
        SystemCursor.NwResize => "nw-resize",
        SystemCursor.SeResize => "se-resize",
        SystemCursor.SwResize => "sw-resize",
        SystemCursor.EwResize => "ew-resize",
        SystemCursor.NsResize => "ns-resize",
        SystemCursor.NeswResize => "nesw-resize",
        SystemCursor.NwseResize => "nwse-resize",
        SystemCursor.ZoomIn => "zoom-in",
        SystemCursor.ZoomOut => "zoom-out",
        _ => cursor.ToString().ToLowerInvariant(),
    };
}
