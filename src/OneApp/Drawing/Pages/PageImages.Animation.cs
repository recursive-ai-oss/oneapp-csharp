using OneImage;
using OneRender.Image;
using OneRender.Painting;

namespace OneApp.Rendering;

// Animated pictures (GIF, animated WebP, APNG). Every frame has a handle of its own in the set, so showing another frame is an ordinary change of the
// display list: the page paints again, nothing is laid out. Only the frames some window is showing live in the atlas; the others are decoded from
// the composited frames the file kept when they are needed and leave the atlas again, so a long loop never grows the textures.
internal sealed partial class PageImages
{
    /// <summary>The most frames one picture may have; a longer one shows its first frame only.</summary>
    internal const int MaxAnimationFrames = 2048;

    private readonly Dictionary<int, Animation> _animations = [];
    private readonly List<WeakReference<AnimationView>> _views = [];

    /// <summary>The number of animated frames that are in the atlas right now (for tests).</summary>
    internal int ResidentFrames => _animations.Values.Sum(a => a.Resident.Count(r => r));

    /// <summary>Makes the clock and visibility of one window's animated pictures. Each window plays its own copy, so two windows never run time twice.</summary>
    internal AnimationView CreateView()
    {
        var view = new AnimationView(this);
        _views.Add(new WeakReference<AnimationView>(view));
        return view;
    }

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static bool MightAnimate(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("GIF8"u8))
        {
            return true;
        }

        if (data.StartsWith(PngSignature))
        {
            return HasAnimationControl(data);
        }

        // WebP: RIFF....WEBP, and an animation has an ANIM chunk in the first chunks.
        return data.Length > 16 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8) && data[..Math.Min(data.Length, 128)].IndexOf("ANIM"u8) >= 0;
    }

    // APNG: an acTL chunk comes before the first IDAT. The chunks are walked with their lengths checked; a file that lies about one is not animated.
    private static bool HasAnimationControl(ReadOnlySpan<byte> data)
    {
        var at = 8;
        while (data.Length - at >= 12)
        {
            var length = (uint)((data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3]);
            var type = data.Slice(at + 4, 4);
            if (type.SequenceEqual("acTL"u8))
            {
                return true;
            }

            if (type.SequenceEqual("IDAT"u8) || length > (uint)(data.Length - at - 12))
            {
                return false;
            }

            at += 12 + (int)length;
        }

        return false;
    }

    private void TryAnimate(int handle, ReadOnlyMemory<byte> data)
    {
        if (!MightAnimate(data.Span))
        {
            return;
        }

        OneImage.Image image;
        try
        {
            image = OneImage.Image.Load(data.ToArray());
        }
        catch (Exception e) when (e is ImageException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return; // a picture that does not decode here is the atlas's to report, as a still one
        }

        var frames = image.Frames.ToArray();
        if (frames.Length < 2 || frames.Length > MaxAnimationFrames || _entries.Count + frames.Length > MaxImages)
        {
            return;
        }

        var first = _entries[handle - 1];
        var animation = new Animation(frames, image.LoopCount, image.Width, image.Height);
        animation.Handles[0] = handle;
        for (var i = 1; i < frames.Length; i++)
        {
            var h = _entries.Count + 1;
            _entries.Add(new PageImageEntry("page-img:" + h, false, first.Width, first.Height));
            _addresses.Add("anim-frame:" + h);
            animation.Handles[i] = h;
        }

        // The first frame was registered from the file's bytes, which would also be the only way back to it: from here every frame comes from the composited canvases.
        _art.Remove(first.ArtId);
        _animations[handle] = animation;
    }

    private void DropAnimation(int handle)
    {
        if (!_animations.Remove(handle, out var animation))
        {
            return;
        }

        for (var i = 1; i < animation.Handles.Length; i++)
        {
            Evict(animation, i);
        }

        // Frame 0 keeps the handle and is re-registered by the caller.
        animation.Resident[0] = false;
    }

    // Puts a frame's pixels in the atlas when it is not there.
    private void Ensure(Animation animation, int index)
    {
        if (animation.Resident[index])
        {
            return;
        }

        var handle = animation.Handles[index];
        try
        {
            var single = animation.Frames[index].ToImage();
            var px = single.ToArray<Rgba32>();
            _art.AddPixels(_entries[handle - 1].ArtId, single.Width, single.Height, System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan()).ToArray());
            _decoded.Remove(handle);
            animation.Resident[index] = true;
        }
        catch (Exception e) when (e is ImageException or ArgumentException or OverflowException or InvalidOperationException or AtlasAssetException)
        {
            // A frame that cannot be decoded or stored shows nothing for its turn; the next one is tried when it comes.
        }
    }

    private void Evict(Animation animation, int index)
    {
        if (!animation.Resident[index])
        {
            return;
        }

        var handle = animation.Handles[index];
        _art.Remove(_entries[handle - 1].ArtId);
        _decoded.Remove(handle);
        animation.Resident[index] = false;
    }

    // Takes every frame out of the atlas that no window is on.
    private void Trim(Animation animation)
    {
        for (var i = 0; i < animation.Resident.Length; i++)
        {
            if (animation.Resident[i] && !IsShown(animation, i))
            {
                Evict(animation, i);
            }
        }
    }

    private bool IsShown(Animation animation, int index)
    {
        var live = false;
        for (var v = _views.Count - 1; v >= 0; v--)
        {
            if (!_views[v].TryGetTarget(out var view))
            {
                _views.RemoveAt(v);
                continue;
            }

            live |= view.Shows(animation, index);
        }

        return live;
    }

    // The frames of one picture, their display times and how many times they play.
    internal sealed class Animation
    {
        // A frame that asks for 20 ms or less shows for 100 ms, as in browsers (0, 10 and 20 ms files all change every 100 ms; 50 ms plays as written).
        private const double MinimumDelayMs = 20;
        private const double ClampedDelayMs = 100;

        private readonly double[] _ends;

        public Animation(OneImage.ImageFrame[] frames, int loops, int width, int height)
        {
            Frames = frames;
            Loops = loops;
            Width = width;
            Height = height;
            Handles = new int[frames.Length];
            Resident = new bool[frames.Length];
            _ends = new double[frames.Length];
            double sum = 0;
            for (var i = 0; i < frames.Length; i++)
            {
                var d = frames[i].Delay.TotalMilliseconds;
                sum += d <= MinimumDelayMs ? ClampedDelayMs : d;
                _ends[i] = sum;
            }
        }

        public OneImage.ImageFrame[] Frames { get; }

        /// <summary>How many times it plays; 0 plays forever.</summary>
        public int Loops { get; }

        public int Width { get; }

        public int Height { get; }

        public int[] Handles { get; }

        public bool[] Resident { get; }

        public double TotalMs => _ends[^1];

        /// <summary>The frame at a play time, and whether the picture has played its last loop by then.</summary>
        public int FrameAt(double elapsed, out bool finished)
        {
            var total = _ends[^1];
            finished = Loops > 0 && elapsed >= total * Loops;
            var within = finished ? total : elapsed % total;
            var frame = 0;
            while (frame < _ends.Length - 1 && within >= _ends[frame])
            {
                frame++;
            }

            return frame;
        }

        public double UntilNextFrame(int current, double elapsed) => _ends[current] - (elapsed % _ends[^1]);
    }

    /// <summary>What one window shows of the animated pictures: where each one is in its loop, and which of them nobody can see.</summary>
    internal sealed class AnimationView
    {
        private sealed class Track
        {
            public double Elapsed;
            public int Current;
            public bool Visible = true;
            public bool Finished;
        }

        private readonly PageImages _owner;
        private readonly Dictionary<Animation, Track> _tracks = [];
        private double _clock = double.NaN;

        internal AnimationView(PageImages owner) => _owner = owner;

        /// <summary>The handle of the frame this window is on, with the frame in the atlas.</summary>
        internal ImageHandle Show(Animation animation)
        {
            if (!_tracks.TryGetValue(animation, out var track))
            {
                _tracks[animation] = track = new Track();
            }

            _owner.Ensure(animation, track.Current);
            return new ImageHandle(animation.Handles[track.Current]);
        }

        internal bool Shows(Animation animation, int index) => _tracks.TryGetValue(animation, out var t) && t.Current == index;

        /// <summary>Moves the pictures on to the page's clock; true when one now shows another frame.</summary>
        internal bool Advance(double nowMs, bool paused, out double nextMs)
        {
            nextMs = double.PositiveInfinity;
            if (_tracks.Count == 0)
            {
                return false;
            }

            var dt = double.IsNaN(_clock) ? 0 : Math.Max(0, nowMs - _clock);
            if (double.IsNaN(_clock) || nowMs > _clock)
            {
                _clock = nowMs;
            }

            var changed = false;
            foreach (var (animation, track) in _tracks)
            {
                if (paused || !track.Visible || track.Finished)
                {
                    continue;
                }

                track.Elapsed += dt;
                var frame = animation.FrameAt(track.Elapsed, out var finished);
                track.Finished = finished;
                if (frame != track.Current)
                {
                    track.Current = frame;
                    changed = true;
                }

                if (!finished)
                {
                    nextMs = Math.Min(nextMs, _clock + animation.UntilNextFrame(track.Current, track.Elapsed));
                }
            }

            return changed;
        }

        /// <summary>Records which pictures the last paint drew and which of them are in view, and lets go of the frames nobody shows.</summary>
        internal void NoteVisibility(ReadOnlySpan<int> drawn, ReadOnlySpan<int> inView)
        {
            foreach (var (animation, track) in _tracks)
            {
                bool isDrawn = false, visible = false;
                foreach (var h in animation.Handles)
                {
                    isDrawn |= drawn.Contains(h);
                    visible |= inView.Contains(h);
                }

                // A picture no list draws (display: none, another document) keeps its place; only one drawn outside the view waits.
                track.Visible = isDrawn ? visible : track.Visible;
                _owner.Trim(animation);
            }
        }
    }
}
