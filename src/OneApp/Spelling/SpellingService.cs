using OnePlatform.Spelling;

namespace OneApp;

// The app's spell checkers, one per language, created the first time a field asks for that language. The engine asks per paragraph and per word;
// this answers from OnePlatform's checker for the language, off the UI thread, and says why when there is none. Used from the UI thread only; the
// checkers themselves are thread-safe.
internal sealed class SpellingService : IDisposable
{
    private readonly SpellcheckSetting _setting;
    private readonly Dictionary<string, Task<SpellChecker?>> _checkers = new(StringComparer.OrdinalIgnoreCase);
    private SpellcheckStatus _status;
    private bool _disposed;

    internal SpellingService(SpellcheckSetting setting)
    {
        _setting = setting;
        _status = new SpellcheckStatus(setting.IsOn ? SpellcheckState.Waiting : SpellcheckState.Off, setting.Language ?? "", "");
    }

    /// <summary>Raised on the UI thread after a word was added to the personal list or ignored: fields have to be checked again.</summary>
    internal event Action? WordsChanged;

    /// <summary>Raised on the UI thread when <see cref="Status"/> changes.</summary>
    internal event Action<SpellcheckStatus>? StatusChanged;

    internal bool IsOn => _setting.IsOn && !_disposed;

    internal SpellcheckStatus Status => _status;

    /// <summary>The checker for a language ("" for the app's own), or null when the system has none. Completes on a pool thread.</summary>
    internal Task<SpellChecker?> CheckerFor(string language)
    {
        var key = string.IsNullOrWhiteSpace(language) ? _setting.Language ?? "" : language.Trim();
        if (_checkers.TryGetValue(key, out var made))
        {
            return made;
        }

        var context = SynchronizationContext.Current;
        var task = Task.Run(() =>
        {
            try
            {
                var checker = SpellChecker.Create(new SpellCheckerOptions { Language = key.Length == 0 ? null : key });
                checker.DictionaryChanged += () => Post(context, () => WordsChanged?.Invoke());
                Post(context, () => Set(new SpellcheckStatus(SpellcheckState.Active, checker.Language, "")));
                return (SpellChecker?)checker;
            }
            catch (SpellingUnavailableException e)
            {
                Post(context, () => Set(new SpellcheckStatus(SpellcheckState.Unavailable, e.Language, e.Reason)));
                return null;
            }
        });
        _checkers[key] = task;
        return task;
    }

    private static void Post(SynchronizationContext? context, Action action)
    {
        if (context is null)
        {
            action();
        }
        else
        {
            context.Post(_ => action(), null);
        }
    }

    private void Set(SpellcheckStatus status)
    {
        if (_disposed || status == _status)
        {
            return;
        }

        // A language that has a dictionary keeps the status Active even when a later one has none; the reason of the refusal is still in the log of the latest.
        _status = status;
        StatusChanged?.Invoke(status);
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var task in _checkers.Values)
        {
            if (task.IsCompletedSuccessfully)
            {
                task.Result?.Dispose();
            }
        }

        _checkers.Clear();
    }
}
