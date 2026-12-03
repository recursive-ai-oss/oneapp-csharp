namespace Relay;

/// <summary>The outline icons the app draws, as SVG path data on a 24 by 24 grid.</summary>
public static class Icons
{
    /// <summary>The path data for an icon name; an unknown name draws a small square.</summary>
    /// <param name="name">One of the names below.</param>
    public static string Path(string name) => name switch
    {
        "overview" => "M3 3h7v7H3z M14 3h7v5h-7z M14 12h7v9h-7z M3 14h7v7H3z",
        "deployments" => "M12 15V4 M7.5 8.5 12 4l4.5 4.5 M4 15v5h16v-5",
        "services" => "M4 4h16v6H4z M4 14h16v6H4z M8 7h.01 M8 17h.01",
        "settings" => "M4 6h9 M17 6h3 M4 12h3 M11 12h9 M4 18h11 M19 18h1 M15 3v6 M9 9v6 M17 15v6",
        "search" => "M10.5 3a7.5 7.5 0 1 0 0 15 7.5 7.5 0 0 0 0-15z M21 21l-5.2-5.2",
        "sun" => "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z M12 2v2 M12 20v2 M4.9 4.9l1.4 1.4 M17.7 17.7l1.4 1.4 M2 12h2 M20 12h2 M4.9 19.1l1.4-1.4 M17.7 6.3l1.4-1.4",
        "moon" => "M20 14.5A8.5 8.5 0 1 1 9.5 4 6.5 6.5 0 0 0 20 14.5z",
        "plus" => "M12 5v14 M5 12h14",
        "redo" => "M20 11a8 8 0 1 0-2.3 5.7 M20 4v7h-7",
        "check" => "M5 12.5 10 17.5 19 7",
        "x" => "M18 6 6 18 M6 6l12 12",
        "up" => "m6 15 6-6 6 6",
        "down" => "m6 9 6 6 6-6",
        "sort" => "M8 9l4-4 4 4 M8 15l4 4 4-4",
        "left" => "m15 6-6 6 6 6",
        "right" => "m9 6 6 6-6 6",
        "command" => "M9 6a3 3 0 1 0-3 3h12a3 3 0 1 0-3-3v12a3 3 0 1 0 3-3H6a3 3 0 1 0 3 3z",
        "bolt" => "M13 2 4 14h7l-1 8 9-12h-7z",
        "menu" => "M4 6h16 M4 12h16 M4 18h16",
        _ => "M6 6h12v12H6z",
    };
}
