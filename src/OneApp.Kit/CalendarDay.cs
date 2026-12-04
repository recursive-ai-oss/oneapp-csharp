using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One day button of a <see cref="Calendar"/>. Internal to the kit; it exists so that each day can take focus when the keys move to it.</summary>
internal partial class CalendarDay
{
    private CalendarModel? _registered;
    private Action<DateOnly>? _focusRequested;

    [Param(Required = true)]
    public partial CalendarModel Model { get; set; }

    [Param(Required = true)]
    public partial CalendarDayView Day { get; set; }

    [Param]
    public partial Action<DateOnly>? OnPick { get; set; }

    private ElementRef Element { get; } = new();

    public CalendarDay()
    {
        Model = new CalendarModel();
        Day = new CalendarDayView();
    }

    protected override void OnMounted()
    {
        _registered = Model;
        _focusRequested = date =>
        {
            if (!Day.Outside && date == Day.Date && Element.IsBound)
            {
                Element.Focus();
            }
        };
        _registered.FocusRequested += _focusRequested;
        if (!Day.Outside && Model.TakePendingFocus(Day.Date) && Element.IsBound)
        {
            Element.Focus();
        }
    }

    protected override void OnDisposed()
    {
        if (_registered is not null)
        {
            _registered.FocusRequested -= _focusRequested;
        }
    }

    private void Clicked()
    {
        if (!Day.Disabled)
        {
            OnPick?.Invoke(Day.Date);
        }
    }

    private void Focused()
    {
        if (!Day.Outside)
        {
            Model.Focus = Day.Date;
        }
    }
}
