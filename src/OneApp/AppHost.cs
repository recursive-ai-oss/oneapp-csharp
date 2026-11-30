using System.Diagnostics;
using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;
using RecursiveAI.OneGpu;
using EventKind = OnePlatform.PlatformEventKind;
using DomModifiers = OneRender.Interaction.KeyModifiers;

namespace OneApp;

/// <summary>
/// One window showing one HTML page. It is an app loop, not a game loop: <see cref="Step"/> sleeps in the operating system until an event
/// arrives or the page asks for a frame (a CSS transition is running, the text caret is about to blink), feeds the window's input to the
/// page, and draws and presents a frame only when something that shows has changed. A window nobody touches uses no CPU.
/// </summary>
/// <remarks>
/// All members must be called on the thread that created the host (the UI thread), except where stated. The page cannot be resized in place yet,
/// so a size or scale change makes the page again and runs <see cref="AppOptions.Setup"/> again.
/// </remarks>
public sealed partial class AppHost : IDisposable
{
    // Window presents that hit a compositor which is not drawing the window are retried this often (milliseconds).
    private const int ThrottledRetryMilliseconds = 8;

    // The longest sleep when the page wants nothing: an hour. Real wake-ups are input and the page's own timers.
    private const int IdleSleepMilliseconds = 3_600_000;

    private readonly PlatformApp _app;
    private readonly bool _ownsApp;
    private readonly PageDrawer _drawer;
    private readonly PageScreen _screen;
    private readonly Window _window;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private GpuDevice? _device;
    private GpuSwapchain? _swapchain;
    private bool _drawPending = true;
    private bool _throttled;
    private bool _textInputWanted;
    private (int X, int Y, int W, int H) _textInputArea;
    private bool _closed;

    private AppHost(AppOptions options)
    {
        var backend = options.Backend;
        OverrideBackend(ref backend);
        _app = PlatformApp.Create(new PlatformOptions { Backend = backend, DisplayName = options.DisplayName, EnableGamepadDevices = false });
        _ownsApp = true;
        try
        {
            _window = _app.CreateWindow(new WindowOptions { Title = options.Title, Width = options.Width, Height = options.Height });
            if (options.UseGpu)
            {
                try
                {
                    _device = GpuBackends.CreateDevice(new GpuDeviceOptions { ApplicationName = options.Title });
                }
                catch (GpuException ex)
                {
                    GpuUnavailable = ex.Message;
                }
            }

            _drawer = new PageDrawer(_device, options.Fonts);
            _screen = _drawer.CreateScreen(options.Html, options.Setup);
            AttachHarness(options);
        }
        catch
        {
            _drawer?.Dispose();
            _device?.Dispose();
            _app.Dispose();
            throw;
        }
    }

    /// <summary>Opens a window showing the page.</summary>
    /// <param name="options">What to show.</param>
    /// <returns>The running host; dispose it to close the window.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="PlatformException">The window system refused.</exception>
    public static AppHost Create(AppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new AppHost(options);
    }

    /// <summary>The platform connection: the injector for synthetic input and the clipboard.</summary>
    public PlatformApp Platform => _app;

    /// <summary>The window.</summary>
    public Window Window => _window;

    /// <summary>The page, or null until the first <see cref="Step"/> (or capture) has laid it out. It is replaced when the window's size or scale changes.</summary>
    public InteractivePage? Page => _screen.Interactive;

    /// <summary>Why the GPU is not used (no device could be made), or null.</summary>
    public string? GpuUnavailable { get; private set; }

    /// <summary>True once the window was closed or a quit was requested.</summary>
    public bool IsClosed => _closed || _window.IsClosed;

    /// <summary>How many frames were presented to the window.</summary>
    public int PresentedFrames { get; private set; }

    /// <summary>How many times the page was laid out and painted again after a change (the first layout counts).</summary>
    public int PageCreations => _screen.Creations;

    /// <summary>The text of an element by <c>id</c> (or a text control's value), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The text.</returns>
    public string? TextOf(string id) => _screen.TextOf(id);

    /// <summary>The box of an element by <c>id</c> in device pixels (X, Y, width, height), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The box.</returns>
    public (float X, float Y, float W, float H)? BoundsOf(string id) => _screen.BoundsOf(id);

    /// <summary>Tells the host the page was changed outside input handling (from a timer, say): it picks the change up and draws it.</summary>
    public void Invalidate()
    {
        _screen.Sync();
        _drawPending = true;
    }

    /// <summary>Runs until the window is closed.</summary>
    public void Run()
    {
        while (Step(IdleSleepMilliseconds))
        {
        }
    }

    /// <summary>
    /// One turn of the loop: waits for events, applies them, and draws if something changed.
    /// </summary>
    /// <param name="maxWaitMilliseconds">The longest to wait for an event or a page timer when nothing needs drawing; 0 does not wait.</param>
    /// <returns>False once the window is closed.</returns>
    public bool Step(int maxWaitMilliseconds = IdleSleepMilliseconds)
    {
        if (IsClosed)
        {
            return false;
        }

        EnsurePage();
        var wait = _drawPending ? (_throttled ? ThrottledRetryMilliseconds : 0) : Math.Min(maxWaitMilliseconds, WaitUntilPageNeedsAFrame());
        LimitHarnessWait(ref wait);
        _app.PumpEvents(Math.Max(0, wait));
        PumpHarness();

        var now = Now;
        EnsurePage();
        _screen.Advance(now);
        while (_app.TryGetEvent(out var e))
        {
            Handle(e);
        }

        if (_screen.TakeChanged())
        {
            _drawPending = true;
        }

        if (_drawPending && !IsClosed)
        {
            Present(grab: null);
        }

        return !IsClosed;
    }

    /// <summary>Paints the page with OneRender's rasterizer at the window's current size and scale. Needs no GPU.</summary>
    /// <returns>The frame.</returns>
    public CapturedFrame CaptureRasterized()
    {
        EnsurePage();
        var (w, h, scale) = _screen.Size;
        return PageDrawer.Rasterize(_screen, w, h, scale);
    }

    /// <summary>Draws the page on the GPU into an offscreen image at the window's current size and scale and reads it back.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">There is no GPU (<see cref="GpuUnavailable"/>).</exception>
    public CapturedFrame CaptureGpu()
    {
        EnsurePage();
        var (w, h, scale) = _screen.Size;
        return _drawer.CaptureGpu(_screen, w, h, scale);
    }

    /// <summary>Draws the page to the window and returns the image that was presented, read from the window's own back buffer.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">The window cannot present: it is headless, minimized, or has no GPU.</exception>
    public CapturedFrame CaptureWindow()
    {
        EnsurePage();
        CapturedFrame? grabbed = null;
        Present(grab: f => grabbed = f);
        return grabbed ?? throw new InvalidOperationException("No frame could be presented to the window" + (GpuUnavailable is null ? "." : ": " + GpuUnavailable));
    }

    /// <summary>Closes the window and releases the GPU.</summary>
    public void Dispose()
    {
        DetachHarness();
        _swapchain?.Dispose();
        _swapchain = null;
        _device?.WaitIdle();
        _drawer.Dispose();
        _device?.Dispose();
        _device = null;
        if (_ownsApp)
        {
            _app.Dispose();
        }
    }

    // Hooks for the development harness (Harness/AppHost.Harness.cs). A Release build has no implementation, so the calls are removed.
    static partial void OverrideBackend(ref PlatformBackendKind backend);

    partial void AttachHarness(AppOptions options);

    partial void LimitHarnessWait(ref int waitMilliseconds);

    partial void PumpHarness();

    partial void DetachHarness();

    private double Now => _clock.Elapsed.TotalMilliseconds;

    private void EnsurePage()
    {
        if (_window.Width > 0 && _window.Height > 0)
        {
            _screen.Prepare(_window.Width, _window.Height, _window.Scale > 0 ? _window.Scale : 1f, Now);
        }
    }

    private int WaitUntilPageNeedsAFrame()
    {
        var now = Now;
        var next = _screen.NextWake(now);
        if (double.IsPositiveInfinity(next))
        {
            return IdleSleepMilliseconds;
        }

        return (int)Math.Clamp(Math.Ceiling(next - now), 1, IdleSleepMilliseconds);
    }

    private void Handle(in PlatformEvent e)
    {
        switch (e.Kind)
        {
            case EventKind.QuitRequested:
            case EventKind.WindowCloseRequested:
                _closed = true;
                break;
            case EventKind.WindowResized:
                _swapchain?.Resize((uint)Math.Max(1, e.Width), (uint)Math.Max(1, e.Height));
                EnsurePage();
                _drawPending = true;
                break;
            case EventKind.WindowScaleChanged:
            case EventKind.SurfaceCreated:
                EnsurePage();
                _drawPending = true;
                break;
            case EventKind.SurfaceLost:
                DropSwapchain();
                break;
            case EventKind.PointerMoved:
                _screen.Pointer(PointerAction.Move, e.X, e.Y, 0);
                break;
            case EventKind.PointerButtonDown:
                _screen.Pointer(PointerAction.Down, e.X, e.Y, DomButton(e.Button));
                break;
            case EventKind.PointerButtonUp:
                _screen.Pointer(PointerAction.Up, e.X, e.Y, DomButton(e.Button));
                break;
            case EventKind.PointerWheel:
                // Wheel steps are lines; the page scrolls by CSS pixels, and DOM wheel deltas grow downwards.
                _screen.Wheel(e.X, e.Y, -e.DeltaX * 48f, -e.DeltaY * 48f);
                break;
            case EventKind.KeyDown or EventKind.KeyUp:
                var shift = (e.Modifiers & OnePlatform.KeyModifiers.Shift) != 0;
                var modifiers = DomModifiers.None;
                if (shift)
                {
                    modifiers |= DomModifiers.Shift;
                }

                if ((e.Modifiers & OnePlatform.KeyModifiers.Control) != 0)
                {
                    modifiers |= DomModifiers.Control;
                }

                if ((e.Modifiers & OnePlatform.KeyModifiers.Alt) != 0)
                {
                    modifiers |= DomModifiers.Alt;
                }

                if ((e.Modifiers & OnePlatform.KeyModifiers.Meta) != 0)
                {
                    modifiers |= DomModifiers.Meta;
                }

                _screen.Key(KeyNames.ToDomKey(e.Key, shift), null, e.Kind == EventKind.KeyDown, modifiers);
                break;
            case EventKind.TextInput when !string.IsNullOrEmpty(e.Text):
                _screen.Text(e.Text);
                break;
            case EventKind.TextComposition:
                _screen.Compose(e.Text ?? "", e.CursorStart, e.CursorEnd);
                break;
        }
    }

    private static int DomButton(MouseButton b) => b switch
    {
        MouseButton.Left => 0,
        MouseButton.Middle => 1,
        MouseButton.Right => 2,
        _ => 3,
    };

    private void DropSwapchain()
    {
        _swapchain?.Dispose();
        _swapchain = null;
        _drawPending = true;
    }

    private GpuSwapchain EnsureSwapchain()
    {
        if (_swapchain is not null)
        {
            return _swapchain;
        }

        var h = _window.NativeHandle;
        var source = h.Kind switch
        {
            NativeWindowKind.X11 => SurfaceSource.X11(h.Display, h.Window),
            NativeWindowKind.Wayland => SurfaceSource.Wayland(h.Display, h.Window),
            NativeWindowKind.Browser => SurfaceSource.Canvas("oneapp-canvas"),
            NativeWindowKind.Cocoa or NativeWindowKind.MetalLayer => SurfaceSource.MetalLayer(h.Window),
            NativeWindowKind.Android => SurfaceSource.Android(h.Window),
            _ => SurfaceSource.Win32(h.Display, h.Window),
        };

        // Wayland's own vsync (FIFO) waits inside the present for a frame callback that a covered or minimized window never gets, which
        // would park the loop. Presenting without waiting, and pacing by the window's frame callbacks instead, never blocks.
        var mode = h.Kind == NativeWindowKind.Wayland ? PresentMode.LowLatency : PresentMode.Vsync;
        return _swapchain = _device!.CreateSwapchain(source, new SwapchainDesc((uint)_window.Width, (uint)_window.Height) { Srgb = true, PresentMode = mode });
    }

    // Draws the page to the window, and hands the presented pixels to grab when asked.
    private void Present(Action<CapturedFrame>? grab)
    {
        if (_device is null || _window.IsClosed || _window.NativeHandle.Kind == NativeWindowKind.None || _window.IsMinimized)
        {
            // Nothing to show it on: the change stays recorded as drawn, since the next window or capture draws the page afresh.
            _drawPending = false;
            return;
        }

        var swapchain = EnsureSwapchain();
        if (grab is null && _window.PresentWouldBlock(strict: true))
        {
            _throttled = true;
            _drawPending = true;
            return;
        }

        _throttled = false;
        try
        {
            swapchain.AcquireTimeout = TimeSpan.FromMilliseconds(100);
            if (swapchain.TryAcquire(out var backbuffer) != AcquireStatus.Ready)
            {
                _drawPending = true;
                _throttled = true;
                return;
            }

            _window.OnPresenting();
            _drawer.Draw(_screen, backbuffer, _screen.Size.Scale);
            if (grab is not null)
            {
                grab(new CapturedFrame((int)backbuffer.Width, (int)backbuffer.Height, _drawer.Read(backbuffer), "window: " + _device.Adapter.Name));
            }

            swapchain.Present();
            PresentedFrames++;
            _drawPending = false;
            SyncTextInput();
        }
        catch (GpuSurfaceLostException)
        {
            // The system took the surface before its event reached us; the event follows and a new surface gets a new swapchain.
            DropSwapchain();
        }
    }

    // Tells the window system whether a text field has focus and where its caret is, so input methods can place their popup.
    private void SyncTextInput()
    {
        var area = _screen.TextCaretArea();
        var wanted = area is not null;
        var rect = area ?? default;
        if (wanted == _textInputWanted && rect == _textInputArea)
        {
            return;
        }

        _textInputWanted = wanted;
        _textInputArea = rect;
        _window.SetTextInput(wanted, rect.X, rect.Y, rect.W, rect.H);
    }
}
