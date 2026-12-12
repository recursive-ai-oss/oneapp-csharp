namespace OneApp.Cli;

/// <summary>
/// Every verb the app's development listener serves. <c>oneapp &lt;verb&gt;</c> reaches each of them (a verb written with dashes is the same verb), and a test
/// compares this list with the verbs the app really offers, so one added to the app cannot be left without a command.
/// </summary>
internal static class VerbNames
{
    /// <summary>The verb names, as the app spells them.</summary>
    internal static readonly string[] All =
    [
        "a11y", "appearance", "autofill", "autofill_fill", "autostart", "capture", "clipboard", "close_window", "component", "compose", "computed_style", "click",
        "cursor", "displays", "document_open", "double_click", "drag", "edit_menu", "element", "export_pdf", "find", "focus", "fonts", "gpu_simulate_loss", "hover", "keep_above",
        "layout", "layout_check", "lifecycle", "long_press", "media", "memory", "menu_bar", "native_dialog", "notifications", "opened_files", "opened_urls", "os_drag_out",
        "os_drop", "page_text", "pen", "permission", "pinch", "power", "press", "press_hotkey", "print", "query", "quit", "reload", "resize", "route", "secret_get",
        "selection", "speech", "spelling", "status", "swipe", "taskbar_status", "tap", "touchpad", "type", "update", "url_open", "wait", "wheel", "window_state",
        "windows", "zoom",
    ];
}
