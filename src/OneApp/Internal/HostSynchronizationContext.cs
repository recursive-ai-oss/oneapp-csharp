namespace OneApp;

/// <summary>
/// The synchronization context of the thread that created an <see cref="AppHost"/>. An <c>await</c> started on the UI thread (a shell call, a
/// dialog, a notification) captures it, so the code after the await runs on the UI thread during a later step instead of on a pool thread,
/// and may go on touching windows and pages, which are not thread-safe.
/// </summary>
internal sealed class HostSynchronizationContext(AppHost host) : SynchronizationContext
{
    private readonly int _thread = Environment.CurrentManagedThreadId;

    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        host.Post(() =>
        {
            try
            {
                d(state);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // What an async void method throws after an await arrives here: the app may decide to go on.
                if (!host.OfferUiException(ex, UnhandledExceptionSource.UiContext))
                {
                    throw;
                }
            }
        });
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (Environment.CurrentManagedThreadId == _thread)
        {
            d(state);
            return;
        }

        using var done = new ManualResetEventSlim();
        Exception? failure = null;
        host.Post(() =>
        {
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        if (failure is not null)
        {
            throw new InvalidOperationException("The callback sent to the UI thread failed.", failure);
        }
    }

    public override SynchronizationContext CreateCopy() => new HostSynchronizationContext(host);
}
