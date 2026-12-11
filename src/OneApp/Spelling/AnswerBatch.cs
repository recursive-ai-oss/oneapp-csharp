namespace OneApp;

// Collects answers that arrive one after another (a checked paragraph each) and hands them over together: the first one schedules a single flush,
// the ones that arrive before it runs join it. A page with thousands of paragraphs would otherwise be repainted once per paragraph.
internal sealed class AnswerBatch<T>(Action<Action> schedule, Action<IReadOnlyList<T>> flush)
{
    private List<T> _pending = [];
    private bool _scheduled;

    /// <summary>How many flushes ran, for tests.</summary>
    internal int Flushes { get; private set; }

    /// <summary>Queues an answer; call from the thread that owns the batch.</summary>
    internal void Add(T answer)
    {
        _pending.Add(answer);
        if (!_scheduled)
        {
            _scheduled = true;
            schedule(Run);
        }
    }

    private void Run()
    {
        var batch = _pending;
        _pending = [];
        _scheduled = false;
        if (batch.Count == 0)
        {
            return;
        }

        Flushes++;
        flush(batch);
    }
}
