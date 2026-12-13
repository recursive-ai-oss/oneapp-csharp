using System.Numerics;
using RecursiveAI.OneGpu;
using OneRender.Painting;

namespace OneApp.Rendering;

/// <summary>
/// Turns one display list (format 1.3) into a <see cref="PagePlan"/>: instanced primitives for the leaf items, and layers with composite steps for
/// everything that has to be drawn apart and combined (groups, masks, filters, backdrop filters, projections, path clips, host scopes).
/// The walk keeps one stack with an entry per open push and never recurses.
/// </summary>
internal sealed partial class PageWalker
{
    private enum ScopeKind : byte
    {
        Skip,
        Suppress,
        Clip,
        ClipPath,
        Transform,
        Transform3D,
        Group,
        Filter,
        Mask,
        MaskLayer,
        HostLayer,
        HostAdd,
        HostMaterial,
    }

    private struct ClipState
    {
        public int Id;
        public int X0;
        public int Y0;
        public int X1;
        public int Y1;

        public readonly bool IsEmpty => X1 <= X0 || Y1 <= Y0;
    }

    private struct Scope
    {
        public ScopeKind Kind;
        public int Item;
        public int ParentCur;
        public int Child;
        public Matrix3x2 Ctm;
        public ClipState Clip;
        public int Layer;
        public int Aux;
        public float Value;
        public GpuTexture? Coverage;
        public int CovX;
        public int CovY;
        public int CovW;
        public int CovH;
        public float Alpha;
    }

    private readonly PageRenderer _renderer;
    private PagePlan _plan = null!;
    private DisplayList _list = null!;
    private PageImages? _images;
    private PageScopes _scopes = null!;
    private Scope[] _stack = new Scope[32];
    private int _sp;
    private Matrix3x2 _ctm;
    private ClipState _clip;
    private ClipState _full;
    private int _cur;
    private int _openDraw = -1;
    private int _suppress;
    private int _layerNow;
    private int _layerFilter;
    private float _scale;
    private float _alpha = 1f;
    private float _viewScale;

    private RectI[]? _damage;

    public PageWalker(PageRenderer renderer) => _renderer = renderer;

    /// <summary>
    /// Limits the next walks to these device rectangles: a primitive that touches none of them is not queued and every layer is cut to their
    /// bounding box, so one walk serves all of them. <see langword="null"/> draws everything.
    /// </summary>
    public RectI[]? Damage
    {
        get => _damage;
        set => _damage = value is { Length: > 0 } ? value : null;
    }

    /// <summary>
    /// True when the last walk met something whose pixels depend on pixels outside the damage (a blur, a drop shadow, a backdrop filter, a
    /// projected layer) and stopped. The plan is incomplete then; walk again without damage.
    /// </summary>
    public bool NeedsFullFrame { get; private set; }

    private bool HitsDamage(float minX, float minY, float maxX, float maxY)
    {
        var d = _damage;
        if (d is null)
        {
            return true;
        }

        for (var i = 0; i < d.Length; i++)
        {
            ref readonly var r = ref d[i];
            if (maxX >= r.X && minX <= r.Right && maxY >= r.Y && minY <= r.Bottom)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The layer slot the walk left as the page's result.</summary>
    public int Cur => _cur;

    private bool Emitting => _suppress == 0 && _layerNow == _layerFilter;

    /// <summary>Adds one screen's items to the plan. All screens of a plan share its root layer.</summary>
    public void Walk(PagePlan plan, DisplayList list, PageImages? images, PageScopes scopes, float scale, int layer, int originX = 0, int originY = 0, int clipWidth = 0, int clipHeight = 0)
    {
        if (list.RequiredMinor > DisplayList.FormatMinor)
        {
            throw new NotSupportedException($"The display list needs format 1.{list.RequiredMinor}; this renderer draws up to 1.{DisplayList.FormatMinor}.");
        }

        _plan = plan;
        _list = list;
        _images = images;
        _scopes = scopes;
        _viewScale = scale;
        _layerFilter = layer;
        _layerNow = 0;
        _suppress = 0;
        _sp = 0;
        _alpha = 1f;
        _ctm = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(originX, originY);
        _scale = scale;
        _full = clipWidth > 0 && clipHeight > 0
            ? new ClipState { Id = 0, X0 = Math.Max(0, originX), Y0 = Math.Max(0, originY), X1 = Math.Min(plan.Width, originX + clipWidth), Y1 = Math.Min(plan.Height, originY + clipHeight) }
            : new ClipState { Id = 0, X0 = 0, Y0 = 0, X1 = plan.Width, Y1 = plan.Height };
        NeedsFullFrame = false;
        if (_damage is { } rects)
        {
            var bx0 = int.MaxValue;
            var by0 = int.MaxValue;
            var bx1 = int.MinValue;
            var by1 = int.MinValue;
            foreach (var r in rects)
            {
                bx0 = Math.Min(bx0, r.X);
                by0 = Math.Min(by0, r.Y);
                bx1 = Math.Max(bx1, r.Right);
                by1 = Math.Max(by1, r.Bottom);
            }

            _full = _full with { X0 = Math.Max(_full.X0, bx0), Y0 = Math.Max(_full.Y0, by0), X1 = Math.Min(_full.X1, bx1), Y1 = Math.Min(_full.Y1, by1) };
        }

        _clip = _full;
        _cur = plan.Root;
        _openDraw = -1;
        if (_damage is not null && layer == 0 && !plan.SlotWritten[_cur])
        {
            // Draw nothing yet but clear the page layer: the frame is presented only inside the damage, and where nothing is drawn there the
            // background must still be written.
            ref var clear = ref NewStep(StepKind.Draw, _cur);
            clear.Clear = true;
            clear.BatchFirst = _plan.BatchCount;
            clear.Name = "page.layer";
            _plan.SlotWritten[_cur] = true;
            _openDraw = -1;
        }

        var count = list.Count;
        for (var i = 0; i < count; i++)
        {
            if (NeedsFullFrame)
            {
                return;
            }

            var it = list[i];
            switch (it.Kind)
            {
                case ItemKind.FillRect:
                case ItemKind.FillRoundedRect:
                    if (Emitting)
                    {
                        FillBox(it);
                    }

                    break;
                case ItemKind.FillPath:
                    if (Emitting)
                    {
                        FillPath(it);
                    }

                    break;
                case ItemKind.Border:
                    if (Emitting)
                    {
                        DrawBorder(it);
                    }

                    break;
                case ItemKind.BoxShadow:
                    if (Emitting)
                    {
                        DrawShadow(it);
                    }

                    break;
                case ItemKind.Image:
                    if (Emitting)
                    {
                        DrawImage(it);
                    }

                    break;
                case ItemKind.GlyphRun:
                    if (Emitting)
                    {
                        DrawGlyphs(it);
                    }

                    break;
                case ItemKind.SvgImage:
                    if (Emitting)
                    {
                        DrawSvg(it);
                    }

                    break;
                case ItemKind.BackdropFilter:
                    if (Emitting)
                    {
                        DrawBackdrop(it);
                    }

                    break;
                case ItemKind.PushClipRect:
                case ItemKind.PushClipRoundedRect:
                    PushClip(it);
                    break;
                case ItemKind.PushClipPath:
                    PushClipPath(it, i);
                    break;
                case ItemKind.PopClip:
                    PopClip();
                    break;
                case ItemKind.PushTransform:
                    Push(ScopeKind.Transform, i);
                    _ctm = it.Matrix * _ctm;
                    _scale = ScaleOf(_ctm);
                    break;
                case ItemKind.PushTransform3D:
                    PushTransform3D(it, i);
                    break;
                case ItemKind.PopTransform:
                    PopTransform();
                    break;
                case ItemKind.PushGroup:
                    PushGroup(it, i);
                    break;
                case ItemKind.PopGroup:
                    PopGroup();
                    break;
                case ItemKind.PushFilter:
                    PushLayerScope(ScopeKind.Filter, i);
                    break;
                case ItemKind.PopFilter:
                    PopFilter();
                    break;
                case ItemKind.PushMask:
                    PushMask(i);
                    break;
                case ItemKind.PopMask:
                    PopMask();
                    break;
                case ItemKind.PushMaskLayer:
                    PushMaskLayer(it, i);
                    break;
                case ItemKind.PopMaskLayer:
                    PopMaskLayer();
                    break;
                case ItemKind.PushHostScope:
                    PushHostScope(it, i);
                    break;
                case ItemKind.PopHostScope:
                    PopHostScope();
                    break;
                default:
                    // Tags carry structure for other backends.
                    break;
            }
        }

        if (_sp != 0)
        {
            throw new InvalidOperationException("The display list ended with scopes still open.");
        }
    }

    private static float ScaleOf(in Matrix3x2 m) => MathF.Max(MathF.Sqrt(MathF.Abs((m.M11 * m.M22) - (m.M12 * m.M21))), 1e-4f);

    private ref Scope Push(ScopeKind kind, int item)
    {
        if (_sp == _stack.Length)
        {
            Array.Resize(ref _stack, _sp * 2);
        }

        ref var s = ref _stack[_sp++];
        s = default;
        s.Kind = kind;
        s.Item = item;
        s.ParentCur = _cur;
        s.Ctm = _ctm;
        s.Clip = _clip;
        s.Layer = _layerNow;
        s.Alpha = _alpha;
        return ref s;
    }

    private ref Scope Pop(ScopeKind kind)
    {
        if (_sp == 0 || _stack[_sp - 1].Kind != kind)
        {
            throw new InvalidOperationException($"Unbalanced display list: expected the end of a {kind} scope.");
        }

        return ref _stack[--_sp];
    }

    // ---- plan helpers ----

    /// <summary>Starts a pass of a plan; it closes the open draw run, whose batches must stay contiguous.</summary>
    private ref Step NewStep(StepKind kind, int dst)
    {
        _openDraw = -1;
        ref var s = ref _plan.AddStep();
        s.Kind = kind;
        s.Dst = dst;
        s.Src = -1;
        s.Src2 = -1;
        return ref s;
    }

    internal void EnsureWritten(int slot)
    {
        if (_plan.SlotWritten[slot])
        {
            return;
        }

        ref var s = ref NewStep(StepKind.Draw, slot);
        s.Clear = true;
        s.Name = "page.layer";
        _plan.SlotWritten[slot] = true;
    }

    private int OpenLayer()
    {
        var slot = _plan.NewSlot();
        _cur = slot;
        _clip = _full;
        _openDraw = -1;
        return slot;
    }

    /// <summary>Adds an instance for a primitive in the current layer and returns its index, or -1 when it is outside the clip.</summary>
    private int BeginPrim(uint kind, in RectF rect, float padLocal, out int x0, out int y0, out int x1, out int y1) =>
        BeginPrim(kind, rect, padLocal, _ctm, out x0, out y0, out x1, out y1);

    private int BeginPrim(uint kind, in RectF rect, float padLocal, in Matrix3x2 m, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = y0 = x1 = y1 = 0;
        if (_clip.IsEmpty)
        {
            return -1;
        }

        var ax = rect.X - padLocal;
        var ay = rect.Y - padLocal;
        var bx = rect.X + rect.Width + padLocal;
        var by = rect.Y + rect.Height + padLocal;
        var p0 = Vector2.Transform(new Vector2(ax, ay), m);
        var p1 = Vector2.Transform(new Vector2(bx, ay), m);
        var p2 = Vector2.Transform(new Vector2(ax, by), m);
        var p3 = Vector2.Transform(new Vector2(bx, by), m);
        var minX = MathF.Min(MathF.Min(p0.X, p1.X), MathF.Min(p2.X, p3.X));
        var minY = MathF.Min(MathF.Min(p0.Y, p1.Y), MathF.Min(p2.Y, p3.Y));
        var maxX = MathF.Max(MathF.Max(p0.X, p1.X), MathF.Max(p2.X, p3.X));
        var maxY = MathF.Max(MathF.Max(p0.Y, p1.Y), MathF.Max(p2.Y, p3.Y));
        if (!float.IsFinite(minX + minY + maxX + maxY) || maxX < _clip.X0 || minX > _clip.X1 || maxY < _clip.Y0 || minY > _clip.Y1 || !HitsDamage(minX, minY, maxX, maxY))
        {
            return -1;
        }

        x0 = (int)MathF.Floor(minX);
        y0 = (int)MathF.Floor(minY);
        x1 = (int)MathF.Ceiling(maxX);
        y1 = (int)MathF.Ceiling(maxY);
        if (_plan.InstanceCount >= PageRenderer.MaxInstances)
        {
            _plan.Dropped++;
            return -1;
        }

        var index = _plan.InstanceCount;
        ref var i = ref _plan.AddInstance();
        i.Rect = new Vector4(rect.X, rect.Y, rect.Width, rect.Height);
        i.M = new Vector4(m.M11, m.M12, m.M21, m.M22);
        i.T = new Vector2(m.M31, m.M32);
        i.Kind = kind;
        i.ClipId = (uint)_clip.Id;
        i.Pad = padLocal;
        return index;
    }

    /// <summary>
    /// Moves an instance's local origin to its own rectangle's corner. The shader compares and interpolates local coordinates in 32-bit floats, which
    /// near 400 000 px hold only a 32nd of a pixel: an edge on a whole device pixel would be tinted. Relative to the corner the values stay small at any
    /// document offset, and the translation that carries them to the device absorbs the offset in double precision here.
    /// </summary>
    private static void Rebase(ref PageInstance i)
    {
        var ox = i.Rect.X;
        var oy = i.Rect.Y;
        if (ox == 0f && oy == 0f)
        {
            return;
        }

        switch (i.Kind)
        {
            case 0 when i.Sub == 1:
                i.Grad -= new Vector4(ox, oy, ox, oy);
                break;
            case 0 when i.Sub is 2 or 3:
                i.Grad -= new Vector4(ox, oy, 0, 0);
                break;
            case 2 or 5:
                // The shadow's own box and a tile's first cell are positions in the same local space.
                i.Widths -= new Vector4(ox, oy, 0, 0);
                break;
            default:
                break;
        }

        i.T = new Vector2(
            (float)(i.T.X + ((double)ox * i.M.X) + ((double)oy * i.M.Z)),
            (float)(i.T.Y + ((double)ox * i.M.Y) + ((double)oy * i.M.W)));
        i.Rect = new Vector4(0f, 0f, i.Rect.Z, i.Rect.W);
    }

    /// <summary>Queues a primitive instance for drawing with a bind group, merging it into the open batch when it can.</summary>
    private void Commit(int instance, GpuBindGroup group, int x0, int y0, int x1, int y1)
    {
        Rebase(ref _plan.Instances[instance]);
        var sx = Math.Max(_clip.X0, 0);
        var sy = Math.Max(_clip.Y0, 0);
        var ex = Math.Min(_clip.X1, _plan.Width);
        var ey = Math.Min(_clip.Y1, _plan.Height);
        _plan.GrowBounds(_cur, Math.Max(x0, sx), Math.Max(y0, sy), Math.Min(x1, ex), Math.Min(y1, ey));
        if (_openDraw < 0 || _plan.Steps[_openDraw].Dst != _cur)
        {
            var wasWritten = _plan.SlotWritten[_cur];
            ref var s = ref NewStep(StepKind.Draw, _cur);
            s.Clear = !wasWritten;
            s.BatchFirst = _plan.BatchCount;
            s.Name = "page.layer";
            _plan.SlotWritten[_cur] = true;
            _openDraw = _plan.StepCount - 1;
        }

        ref var step = ref _plan.Steps[_openDraw];
        if (step.BatchCount > 0)
        {
            ref var last = ref _plan.Batches[step.BatchFirst + step.BatchCount - 1];
            if (ReferenceEquals(last.Group, group) && last.Sx == sx && last.Sy == sy && last.Sw == ex - sx && last.Sh == ey - sy
                && last.First + last.Count == instance)
            {
                last.Count++;
                return;
            }
        }

        ref var b = ref _plan.AddBatch();
        b.Group = group;
        b.First = instance;
        b.Count = 1;
        b.Sx = sx;
        b.Sy = sy;
        b.Sw = ex - sx;
        b.Sh = ey - sy;
        step.BatchCount++;
    }
}
