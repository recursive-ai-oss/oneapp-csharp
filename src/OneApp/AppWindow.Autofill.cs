using OnePlatform;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

// The window's side of autofill and password managers: the focused form is described to the system, what the system fills comes back as input,
// a submission tells it to offer saving, and a page that is replaced drops the session.
public sealed partial class AppWindow
{
    private object? _autofillPage;
    private IReadOnlyList<AutofillField> _autofillSent = [];
    private int _autofillSentFocus;
    private bool _autofillOpen;
    private ulong _autofillForm;

    private void AttachAutofill() => _screen.AutofillSubmitted += () =>
    {
        if (_autofillOpen && !IsClosed)
        {
            if (AppTrace.Autofill)
            {
                AppTrace.Write("autofill", "form submitted: commit");
            }

            _autofillOpen = false;
            _autofillSent = [];
            Window.CompleteAutofill();
        }
    };

    /// <summary>How many times the page was described to the system, for tests.</summary>
    internal int AutofillRuns { get; private set; }

    /// <summary>How many times the document was searched to describe the page, for tests: typing must not search it.</summary>
    internal int AutofillSearches => _screen.AutofillSearches;

    // Called after each frame and after the text input state: the fields of the form the person is in go to the system when they changed.
    private void SyncAutofill()
    {
        if (Window.Autofill.Support == AutofillSupport.None)
        {
            return;
        }

        if (_screen.CaretOnlyFrame && !_screen.ContentDirty)
        {
            return;
        }

        if (!Window.IsFocused && _autofillOpen)
        {
            // The system's own surface (the suggestion list, the save offer, a keyboard's pop-up) took the focus and the page blurred its field;
            // that is not the person leaving the form, and the fill that is about to arrive needs the session.
            return;
        }

        _screen.ContentDirty = false;
        AutofillRuns++;
        var page = _screen.Interactive;
        if (!ReferenceEquals(page, _autofillPage))
        {
            // The page was replaced (navigation): what the system holds belongs to the old one.
            _autofillPage = page;
            _screen.ResetAutofill();
            EndAutofill(cancel: true);
        }

        if (_findOpen || _screen.DescribeAutofill() is not var (fields, focusedId, form))
        {
            EndAutofill(cancel: true);
            return;
        }

        if (_autofillOpen && form != _autofillForm)
        {
            // The person went to another form: the first was dropped, not submitted.
            EndAutofill(cancel: true);
        }

        if (_autofillOpen && focusedId == _autofillSentFocus && fields.SequenceEqual(_autofillSent))
        {
            return;
        }

        if (AppTrace.Autofill)
        {
            AppTrace.Write("autofill", $"describe {fields.Count} fields, focused={focusedId}, form={form}, windowFocused={Window.IsFocused}");
        }

        _autofillOpen = true;
        _autofillForm = form;
        _autofillSent = fields;
        _autofillSentFocus = focusedId;
        Window.SetAutofillFields(fields, focusedId);
    }

    private void EndAutofill(bool cancel)
    {
        if (!_autofillOpen)
        {
            return;
        }

        if (AppTrace.Autofill)
        {
            AppTrace.Write("autofill", cancel ? "cancel" : "end");
        }

        _autofillOpen = false;
        _autofillSent = [];
        _autofillSentFocus = 0;
        if (cancel && !IsClosed)
        {
            Window.CancelAutofill();
        }
    }
}
