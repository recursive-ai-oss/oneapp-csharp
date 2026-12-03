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
            inj.TouchDown(id, 1, (float)(x * s), (float)(y * s));
            _host.Step(0);
            inj.TouchUp(id, 1, (float)(x * s), (float)(y * s));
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
            inj.TouchDown(id, 1, (float)(x * s), (float)(y * s));
            _host.Step(0);
            for (var i = 1; i <= steps; i++)
            {
                // Real time passes between the moves: a fling's speed is distance over time.
                Thread.Sleep(duration / steps);
                inj.TouchMove(id, 1, (float)((x + (dx * i / steps)) * s), (float)((y + (dy * i / steps)) * s));
                _host.Step(0);
            }

            inj.TouchUp(id, 1, (float)((x + dx) * s), (float)((y + dy) * s));
            Settle();
            return PointResult(x + dx, y + dy, el);
        });
}
