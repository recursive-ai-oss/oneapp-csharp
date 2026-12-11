using OnePlatform;

namespace OneApp.Harness;

// Touch verbs: the same finger input a phone gives, through the platform's injector, so the page sees pointer events of type touch,
// scrolls and flings exactly as it does under a real finger.
internal sealed partial class Verbs
{
    private Verb Tap => new("tap",
        "Taps like a finger: touch down and up at the element's centre (or at x, y). The page gets pointer events of type 'touch' and then a click. Fails with 'obscured' when something else covers that point.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps), true,
        a =>
        {
            var (x, y, el) = Target(a, needVisible: true);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            inj.TouchDown(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            _host.Step(0);
            inj.TouchUp(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            Settle();
            return PointResult(x, y, el);
        });

    private Verb Swipe => new("swipe",
        "Drags one finger from the element's centre (or x, y) by dx, dy CSS pixels over durationMs (default 300), then lifts it. A moving finger scrolls the box under it, and a fast lift flings; "
        + "the content follows the finger, so a negative dy scrolls down. Use 'wait' afterwards to let a fling finish.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("dx", "number", "Horizontal distance in CSS px (default 0).") + "," + Prop("dy", "number", "Vertical distance in CSS px (default 0).")
            + "," + Prop("durationMs", "integer", "How long the finger moves (default 300, at most 5000).", ",\"minimum\":16,\"maximum\":5000")), true,
        a =>
        {
            var dx = a.Number("dx") ?? 0;
            var dy = a.Number("dy") ?? 0;
            var duration = a.Int("durationMs", 16, 5000) ?? 300;
            var (x, y, el) = Target(a, needVisible: false);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            var steps = Math.Max(2, duration / 16);
            inj.TouchDown(id, 1, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            _host.Step(0);
            for (var i = 1; i <= steps; i++)
            {
                // Real time passes between the moves: a fling's speed is distance over time.
                Thread.Sleep(duration / steps);
                inj.TouchMove(id, 1, (float)((x + (dx * i / steps)) * s) + OriginX, (float)((y + (dy * i / steps)) * s) + OriginY);
                _host.Step(0);
            }

            inj.TouchUp(id, 1, (float)((x + dx) * s) + OriginX, (float)((y + dy) * s) + OriginY);
            Settle();
            return PointResult(x + dx, y + dy, el);
        });

    private Verb Pinch => new("pinch",
        "Two fingers either side of the element's centre (or x, y), moved from startDistance to endDistance CSS pixels apart over durationMs and lifted. A window that follows its zoom shortcuts zooms by the ratio "
        + "(endDistance over startDistance) from the zoom it had; the result reports the zoom before and after. Distances are CSS pixels as laid out when the fingers land.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("startDistance", "number", "Distance between the fingers when they land, CSS px (default 100).", ",\"minimum\":10")
            + "," + Prop("endDistance", "number", "Distance between them when they lift, CSS px (default 200).", ",\"minimum\":1")
            + "," + Prop("durationMs", "integer", "How long the fingers move (default 300, at most 5000).", ",\"minimum\":16,\"maximum\":5000")), true,
        a =>
        {
            var d0 = a.Number("startDistance") ?? 100;
            var d1 = a.Number("endDistance") ?? 200;
            var duration = a.Int("durationMs", 16, 5000) ?? 300;
            var (x, y, el) = Target(a, needVisible: false);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            var before = W.Zoom;
            var cx = (float)(x * s) + OriginX;
            var cy = (float)(y * s) + OriginY;
            var start = (float)(d0 * s);
            var end = (float)(d1 * s);
            var steps = Math.Max(2, duration / 16);
            inj.TouchDown(id, 1, cx - (start / 2), cy);
            inj.TouchDown(id, 2, cx + (start / 2), cy);
            _host.Step(0);
            for (var i = 1; i <= steps; i++)
            {
                Thread.Sleep(duration / steps);
                var d = start + ((end - start) * i / steps);
                inj.TouchMove(id, 1, cx - (d / 2), cy);
                inj.TouchMove(id, 2, cx + (d / 2), cy);
                _host.Step(0);
            }

            inj.TouchUp(id, 1, cx - (end / 2), cy);
            inj.TouchUp(id, 2, cx + (end / 2), cy);
            Settle();
            return PointResult(x, y, el, w =>
            {
                w.WriteNumber("zoomBefore", Math.Round(before, 3));
                w.WriteNumber("zoomAfter", Math.Round(W.Zoom, 3));
            });
        });

    private Verb Touchpad => new("touchpad",
        "A touchpad gesture at the element's centre (or x, y), through the platform's injector: 'pinch' spreads (scale above 1) or closes (below 1) two fingers over durationMs, 'smartMagnify' is macOS's two-finger double tap. "
        + "A window that follows its zoom shortcuts zooms by the scale from the zoom it had; the result reports the zoom before and after. 'cancel' takes the pinch back at the end instead of finishing it.",
        Schema(SelectorProp + "," + IndexProp + "," + PointProps + "," + Prop("gesture", "string", "pinch (default) or smartMagnify.", ",\"enum\":[\"pinch\",\"smartMagnify\"]")
            + "," + Prop("scale", "number", "The pinch's final size against its start (default 2).", ",\"minimum\":0.01,\"maximum\":100")
            + "," + Prop("cancel", "boolean", "End the pinch with Cancel instead of End (default false).")
            + "," + Prop("durationMs", "integer", "How long the pinch moves (default 300, at most 5000).", ",\"minimum\":16,\"maximum\":5000")), true,
        a =>
        {
            var smart = a.Choice("gesture", "pinch", "smartMagnify") == "smartMagnify";
            var scale = a.Number("scale") ?? 2;
            var cancel = a.Bool("cancel") ?? false;
            var duration = a.Int("durationMs", 16, 5000) ?? 300;
            var (x, y, el) = Target(a, needVisible: false);
            var inj = _host.Platform.Injector;
            var id = W.Window.Id;
            var s = Scale;
            var before = W.Zoom;
            inj.PointerMove(id, (float)(x * s) + OriginX, (float)(y * s) + OriginY);
            _host.Step(0);
            if (smart)
            {
                inj.Gesture(id, GestureKind.SmartMagnify, GesturePhase.Update, fingers: 2);
            }
            else
            {
                var steps = Math.Max(2, duration / 16);
                inj.Gesture(id, GestureKind.Pinch, GesturePhase.Begin, fingers: 2, scale: 1f);
                _host.Step(0);
                for (var i = 1; i <= steps; i++)
                {
                    Thread.Sleep(duration / steps);
                    inj.Gesture(id, GestureKind.Pinch, GesturePhase.Update, fingers: 2, scale: (float)(1 + ((scale - 1) * i / steps)));
                    _host.Step(0);
                }

                inj.Gesture(id, GestureKind.Pinch, cancel ? GesturePhase.Cancel : GesturePhase.End, fingers: 2, scale: (float)scale);
            }

            Settle();
            return PointResult(x, y, el, w =>
            {
                w.WriteNumber("zoomBefore", Math.Round(before, 3));
                w.WriteNumber("zoomAfter", Math.Round(W.Zoom, 3));
            });
        });
}
