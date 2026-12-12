using System.Globalization;
using OneRender.Interaction;
using OnePlatform;
using OnePlatform.Shell;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp;

// On a phone a select, a date or time input and a colour input open the system's own picker (a sheet or dialog) instead of the page's popup. The
// answer goes back to the page as the engine's own input and change events, so bindings see what they see for a click in a popup.
public sealed partial class AppWindow
{
    /// <summary>The system pickers a window asks. Tests replace it; the default is <see cref="SystemPickers"/>.</summary>
    internal interface IPickerBackend
    {
        bool IsAvailable { get; }

        Task<DateTime?> PickDateTimeAsync(DateTimePickerOptions options);

        Task<IReadOnlyList<int>?> PickOptionsAsync(OptionPickerOptions options);
    }

    private sealed class SystemPickerBackend(AppHost host) : IPickerBackend
    {
        public bool IsAvailable => SystemPickers.IsAvailable && !host.Shell.IsSimulated;

        public Task<DateTime?> PickDateTimeAsync(DateTimePickerOptions options) => SystemPickers.PickDateTimeAsync(options);

        public Task<IReadOnlyList<int>?> PickOptionsAsync(OptionPickerOptions options) => SystemPickers.PickOptionsAsync(options);
    }

    internal IPickerBackend? PickerOverride { get; set; }

    private IPickerBackend Pickers => PickerOverride ??= new SystemPickerBackend(_host);

    private sealed partial class FormChoosers
    {
        public bool RequestDateTime(DateTimePickerRequest request)
        {
            if (window.IsClosed || window._screen.Interactive is not { } page || !window.Pickers.IsAvailable
                || !PickerValues.TryOptions(request.InputType, request.Value, request.Min, request.Max, request.Step, DateTimeOffset.Now.DateTime, window.PickerAnchorOf(request.Anchor), out var options))
            {
                return false;
            }

            _ = ChooseDateTimeAsync(page, page.MutableNodeOf(request.Input), options, request.InputType);
            return true;
        }

        public bool RequestSelect(SelectPickerRequest request)
        {
            if (window.IsClosed || window._screen.Interactive is not { } page || !window.Pickers.IsAvailable
                || request.Options.Count == 0 || request.Options.Count > SystemPickers.MaxOptions)
            {
                return false;
            }

            var items = new List<PickerOption>(request.Options.Count);
            var selected = new List<int>();
            for (var i = 0; i < request.Options.Count; i++)
            {
                var o = request.Options[i];
                items.Add(new PickerOption(o.Label, o.IsDisabled, o.Group));
                if (o.IsSelected && (request.Multiple || selected.Count == 0))
                {
                    selected.Add(i);
                }
            }

            var options = new OptionPickerOptions
            {
                Items = items,
                Selected = selected,
                Multiple = request.Multiple,
                Anchor = window.PickerAnchorOf(request.Anchor),
            };
            _ = ChooseOptionsAsync(page, page.MutableNodeOf(request.Select), options);
            return true;
        }

        private async Task ChooseOptionsAsync(InteractivePage page, MutableNode handle, OptionPickerOptions options)
        {
            IReadOnlyList<int>? chosen;
            try
            {
                chosen = await window.Pickers.PickOptionsAsync(options).ConfigureAwait(true);
            }
            catch (Exception e) when (e is ShellUnavailableException or PlatformException or OperationCanceledException or InvalidOperationException or ArgumentException)
            {
                window._host.ReportServiceFailure(e);
                return;
            }

            // Backing out leaves the select as it was; the page needs no answer.
            if (window.IsClosed || chosen is null)
            {
                return;
            }

            var indices = chosen.ToArray();
            window._screen.Complete(page, p => Resolve(p, handle) is { IsNull: false } select ? p.ChooseSelectOptions(select, indices) : InputOutcome.None);
        }

        private async Task ChooseDateTimeAsync(InteractivePage page, MutableNode handle, DateTimePickerOptions options, string type)
        {
            DateTime? chosen;
            try
            {
                chosen = await window.Pickers.PickDateTimeAsync(options).ConfigureAwait(true);
            }
            catch (Exception e) when (e is ShellUnavailableException or PlatformException or OperationCanceledException or InvalidOperationException or ArgumentException)
            {
                window._host.ReportServiceFailure(e);
                return;
            }

            if (window.IsClosed || chosen is not { } picked)
            {
                return;
            }

            var value = PickerValues.Format(type, picked);
            window._screen.Complete(page, p => Resolve(p, handle) is { IsNull: false } input ? p.ChooseDateTime(input, value) : InputOutcome.None);
        }
    }

    // Where a popover points on a tablet: the control's box in window pixels. The engine reports CSS px of the page.
    private PickerAnchor? PickerAnchorOf(OneRender.Layout.Rect box)
    {
        var s = Window.Scale > 0 ? Window.Scale : 1f;
        return new PickerAnchor(box.X * s, box.Y * s, box.Width * s, box.Height * s);
    }
}

// Form value strings (HTML 4.10.5.1.7 to 4.10.5.1.11) and the wall-clock moments the system pickers take.
internal static class PickerValues
{
    // The picker's options for a request, from the input's value and limits (HTML 4.10.5.1.7 to 4.10.5.1.11). A request whose type or current
    // value the picker cannot take is declined, and the page's own popup opens.
    internal static bool TryOptions(string type, string current, string minValue, string maxValue, string stepValue, DateTime now, PickerAnchor? anchor, out DateTimePickerOptions options)
    {
        options = null!;
        DateTimePickerKind kind;
        switch (type)
        {
            case "date": kind = DateTimePickerKind.Date; break;
            case "time": kind = DateTimePickerKind.Time; break;
            case "datetime-local": kind = DateTimePickerKind.DateTime; break;
            case "month": kind = DateTimePickerKind.Month; break;
            case "week": kind = DateTimePickerKind.Week; break;
            default: return false;
        }

        var initial = current.Length == 0 ? null : Parse(type, current);
        if (current.Length != 0 && initial is null)
        {
            return false;
        }

        var min = minValue.Length == 0 ? null : Parse(type, minValue);
        var max = maxValue.Length == 0 ? null : Parse(type, maxValue);
        if (min is { } lo && max is { } hi && (type == "time" ? lo.TimeOfDay > hi.TimeOfDay : lo > hi))
        {
            min = max = null;
        }

        // Time pickers have a day-less value: an empty time starts at the hour, other empty inputs at today.
        var start = initial ?? (type == "time" ? now.Date.AddHours(now.Hour) : now);
        if (type != "time")
        {
            if (min is { } m && start < m)
            {
                start = m;
            }
            else if (max is { } x && start > x)
            {
                start = x;
            }
        }

        options = new DateTimePickerOptions
        {
            Kind = kind,
            Initial = start,
            // A time's min and max are a time of day; the picker takes them on the initial's date.
            Min = type == "time" ? OnDate(start, min) : min,
            Max = type == "time" ? OnDate(start, max) : max,
            StepSeconds = StepOf(type, stepValue),
            Anchor = anchor,
        };
        return true;
    }

    private static DateTime? OnDate(DateTime day, DateTime? time) => time is { } t ? day.Date + t.TimeOfDay : null;

    // The step attribute is seconds for time and datetime-local; the picker's minute interval takes the common divisors of an hour.
    private static int StepOf(string type, string step)
    {
        if ((type is "time" or "datetime-local") && double.TryParse(step, NumberStyles.Float, CultureInfo.InvariantCulture, out var s)
            && s is 60 or 120 or 300 or 600 or 900 or 1800)
        {
            return (int)s;
        }

        return 60;
    }

    // A form value string as a wall-clock moment: the day for date, month and week inputs (the Monday of the week), the day's time for time.
    internal static DateTime? Parse(string type, string value)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (type)
        {
            case "date":
                return DateTime.TryParseExact(value, "yyyy-MM-dd", inv, DateTimeStyles.None, out var d) ? d : null;
            case "month":
                return DateTime.TryParseExact(value, "yyyy-MM", inv, DateTimeStyles.None, out var m) ? m : null;
            case "time":
                return DateTime.TryParseExact(value, ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFF"], inv, DateTimeStyles.None, out var t) ? DateTime.Today + t.TimeOfDay : null;
            case "datetime-local":
                return DateTime.TryParseExact(value, ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFF"], inv, DateTimeStyles.None, out var dt) ? dt : null;
            case "week":
                if (value.Length == 8 && value[4] == '-' && value[5] == 'W' && int.TryParse(value.AsSpan(0, 4), NumberStyles.None, inv, out var y)
                    && int.TryParse(value.AsSpan(6, 2), NumberStyles.None, inv, out var w) && y is >= 1 and <= 9998 && w >= 1 && w <= ISOWeek.GetWeeksInYear(y))
                {
                    return ISOWeek.ToDateTime(y, w, DayOfWeek.Monday);
                }

                return null;
            default:
                return null;
        }
    }

    internal static string Format(string type, DateTime when)
    {
        var inv = CultureInfo.InvariantCulture;
        return type switch
        {
            "date" => when.ToString("yyyy-MM-dd", inv),
            "month" => when.ToString("yyyy-MM", inv),
            "time" => when.ToString("HH:mm", inv),
            "datetime-local" => when.ToString("yyyy-MM-ddTHH:mm", inv),
            "week" => FormattableString.Invariant($"{ISOWeek.GetYear(when):0000}-W{ISOWeek.GetWeekOfYear(when):00}"),
            _ => string.Empty,
        };
    }
}
