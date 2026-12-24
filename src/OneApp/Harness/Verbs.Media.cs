using System.Text.Json;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// The verb that reads and drives the page's audio and video elements.
internal sealed partial class Verbs
{
    private Verb MediaVerb => new("media",
        "Reads, and with arguments drives, the page's audio and video elements. Without 'selector' it lists every media element; with one it works on the match (see 'index'). Result {media: [{selector, tag, src, paused, ended, seeking, currentTime, duration, "
        + "readyState (0 nothing to 4 enough data), networkState, error (null, or {code (aborted, network, decode, srcNotSupported), message}), volume, muted, playbackRate, loop, controls, videoWidth, videoHeight, fullscreen, "
        + "picturesShown, picturesDropped (video pictures the player gave the page, and the due ones a newer picture replaced), soundDevice (true: sound goes to the system output; false: a silent clock stands in)}]}. "
        + "The actions run in this order: 'volume', 'muted', 'rate', 'loop', 'seek', then 'play' or 'pause'; they need a selector. Errors: no_match, invalid (an action on a page element that is no audio or video). "
        + "'pictureInPicture' per element says whether it floats, and 'pictureInPictureWindow' (top level) is the id of the small window or null; 'pip' (a video; runs after the other actions) floats it (true) or brings it back (false), "
        + "and fails with 'unavailable' where the window system cannot keep a window above the others.",
        Schema(Props(
            SelectorProp,
            IndexProp,
            Prop("play", "boolean", "Play (true) or pause (false)."),
            Prop("seek", "number", "Set currentTime to this many seconds.", ",\"minimum\":0"),
            Prop("volume", "number", "Set the volume, 0 to 1.", ",\"minimum\":0,\"maximum\":1"),
            Prop("muted", "boolean", "Mute or unmute."),
            Prop("rate", "number", "Set the playback rate, above 0 up to 16.", ",\"exclusiveMinimum\":0,\"maximum\":16"),
            Prop("loop", "boolean", "Set the loop attribute's state."),
            Prop("pip", "boolean", "Float the video in the small always-on-top window (true), or close that window (false)."))), true,
        a =>
        {
            var page = Page;
            var selector = a.String("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var play = a.Bool("play");
            var seek = a.Number("seek");
            var volume = a.Number("volume");
            var muted = a.Bool("muted");
            var rate = a.Number("rate");
            var loop = a.Bool("loop");
            var pip = a.Bool("pip");
            var acts = pip is not null || play is not null || seek is not null || volume is not null || muted is not null || rate is not null || loop is not null;
            if (acts && selector is null)
            {
                throw HarnessException.Invalid("'media': an action needs a 'selector'.");
            }

            var nodes = new List<(string Selector, Node Node)>();
            if (selector is null)
            {
                foreach (var el in FindAll("audio, video"))
                {
                    nodes.Add((Describe(el), el));
                }
            }
            else
            {
                var el = Find(selector, index, out _);
                nodes.Add((selector, el));
            }

            // A handler of the events an action raises may change the page, after which the element has a new node; its place in the mutable document stays.
            var acted = acts ? page.MutableNodeOf(nodes[0].Node) : default;
            void Refresh() => nodes[0] = (nodes[0].Selector, page.NodeOf(acted));

            if (acts)
            {
                var m = page.GetMedia(nodes[0].Node) ?? throw HarnessException.Invalid($"'{selector}' is not an audio or video element.");
                if (volume is { } v)
                {
                    m.Volume = v;
                }

                if (muted is { } mu)
                {
                    m.Muted = mu;
                }

                if (rate is { } r)
                {
                    m.PlaybackRate = r;
                }

                if (loop is { } l)
                {
                    m.Loop = l;
                }

                if (seek is { } s)
                {
                    m.CurrentTime = s;
                }

                if (play == true)
                {
                    m.Play();
                }
                else if (play == false)
                {
                    m.Pause();
                }

                if (pip is { } want)
                {
                    Refresh();
                    if (!want)
                    {
                        _host.ExitPictureInPicture();
                    }
                    else
                    {
                        try
                        {
                            W.RequestPictureInPicture(page.GetAttribute(nodes[0].Node, "id") is { Length: > 0 } id ? id : throw HarnessException.Invalid("'media' with 'pip' needs a video with an id."));
                        }
                        catch (PictureInPictureUnavailableException ex)
                        {
                            throw new HarnessException("unavailable", ex.Message);
                        }
                    }
                }

                Settle();
                Refresh();
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("media");
            foreach (var (sel, node) in nodes)
            {
                if (page.GetMedia(node) is { } m)
                {
                    WriteMedia(w, page, sel, node, m);
                }
                else if (selector is not null)
                {
                    throw HarnessException.Invalid($"'{selector}' is not an audio or video element.");
                }
            }

            w.WriteEndArray();
            if (_host.PictureInPictureWindow is { } pipWindow)
            {
                w.WriteNumber("pictureInPictureWindow", pipWindow.Window.Id);
            }
            else
            {
                w.WriteNull("pictureInPictureWindow");
            }

            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private void WriteMedia(Utf8JsonWriter w, InteractivePage page, string selector, Node node, HtmlMediaElement m)
    {
        w.WriteStartObject();
        w.WriteString("selector", selector);
        w.WriteString("tag", node.LocalName);
        w.WriteString("src", m.CurrentSrc);
        w.WriteBoolean("paused", m.Paused);
        w.WriteBoolean("ended", m.Ended);
        w.WriteBoolean("seeking", m.Seeking);
        w.WriteNumber("currentTime", m.CurrentTime);
        w.WriteNumber("duration", double.IsFinite(m.Duration) ? m.Duration : 0);
        w.WriteNumber("readyState", (int)m.ReadyState);
        w.WriteNumber("networkState", (int)m.NetworkState);
        if (m.Error == MediaErrorCode.None)
        {
            w.WriteNull("error");
        }
        else
        {
            w.WriteStartObject("error");
            w.WriteString("code", char.ToLowerInvariant(m.Error.ToString()[0]) + m.Error.ToString()[1..]);
            w.WriteString("message", m.ErrorMessage);
            w.WriteEndObject();
        }

        w.WriteNumber("volume", m.Volume);
        w.WriteBoolean("muted", m.Muted);
        w.WriteNumber("playbackRate", m.PlaybackRate);
        w.WriteBoolean("loop", m.Loop);
        w.WriteBoolean("controls", m.Controls);
        w.WriteNumber("videoWidth", m.VideoWidth);
        w.WriteNumber("videoHeight", m.VideoHeight);
        w.WriteBoolean("fullscreen", m.Fullscreen);
        w.WriteBoolean("pictureInPicture", W.PictureInPictureElementId is { } floating && floating == page.GetAttribute(node, "id"));
        var player = _host.Media.Players.FirstOrDefault(p => p.ElementKey != 0 ? p.ElementKey == page.MutableNodeOf(node).Key : p.Element == node);
        w.WriteNumber("picturesShown", player?.FramesShown ?? 0);
        w.WriteNumber("picturesDropped", player?.FramesDropped ?? 0);
        w.WriteBoolean("soundDevice", player?.UsesDevice ?? false);
        w.WriteEndObject();
    }
}
