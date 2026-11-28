using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Cat;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>
/// Draws a cat in a flat style: silhouettes are plain colour, overlapping parts are separated only
/// by a thin line a shade darker than the fur. Static outlines, coat markings and accessories are
/// cached as GPU geometry once per appearance; each frame only transforms change plus a few small
/// dynamic shapes (tail, legs, lids, pupils).
/// </summary>
internal sealed partial class CatRenderer : IDisposable
{
    private const float ArmShoulderR = 15f, ArmWristR = 5.6f;
    /// <summary>The head is drawn a little smaller than its design so the body carries the figure.</summary>
    private const float HeadScale = 0.86f;
    // Vortice Rect is (x, y, width, height); a huge finite box acts as "no content bounds".
    private static readonly Rect LayerBounds = new(-1e6f, -1e6f, 2e6f, 2e6f);

    private readonly GpuContext _gpu;
    private CatAppearance _look;
    private CatShapes _shapes = null!;
    private CoatMarks _marks = null!;
    private AccessoryShapes _acc = null!;
    private readonly List<IDisposable> _res = new();
    private readonly List<Mark> _frameMarks = new();

    private ID2D1Geometry _body = null!, _belly = null!, _hatches = null!, _head = null!, _muzzle = null!, _bristle = null!;
    private ID2D1Geometry _earL = null!, _earR = null!, _earInL = null!, _earInR = null!;
    private ID2D1Geometry _tufts = null!, _wrinkles = null!, _foldLines = null!;
    private ID2D1Geometry _nose = null!, _mouth = null!, _whiskers = null!;
    private ID2D1Geometry _eyeL = null!, _eyeR = null!, _lidMaskL = null!, _lidMaskR = null!;
    private List<(ID2D1Geometry g, Mark m)> _headMarks = null!, _bodyMarks = null!, _earLMarks = null!, _earRMarks = null!;
    private List<(ID2D1Geometry g, AccPart p)> _accBack = null!, _accFront = null!, _accFace = null!, _accNeck = null!;
    private ID2D1StrokeStyle1 _round = null!;
    private ID2D1SolidColorBrush _brush = null!;

    /// <summary>Colour for facial lines, light on dark cats and dark on light cats.</summary>
    private RgbaColor _line, _whiskerColor, _edge, _armTone, _hatch;
    private bool _darkCat;

    public CatRenderer(GpuContext gpu, CatAppearance look)
    {
        _gpu = gpu;
        _look = look;
        CreateResources();
        _gpu.DeviceRecreated += OnDeviceRecreated;
    }

    public CatShapes Shapes => _shapes;
    public CatAppearance Look => _look;

    public void SetAppearance(CatAppearance look)
    {
        _look = look;
        ReleaseResources();
        CreateResources();
    }

    private void OnDeviceRecreated()
    {
        ReleaseResources();
        CreateResources();
    }

    private T Track<T>(T r) where T : IDisposable { _res.Add(r); return r; }

    private ID2D1Geometry Geo(PathData p, bool filled = true) => Track(D2DPath.ToGeometry(_gpu.Factory, p, filled));

    private void CreateResources()
    {
        var a = _look;
        var s = _shapes = CatShapes.Build(a);
        _marks = CoatPattern.Build(a, s);
        _acc = Accessories.Build(a, s);
        var f = _gpu.Factory;

        _body = Geo(s.Body);
        _belly = Geo(s.Belly);
        _hatches = Geo(s.Hatches);
        _bristle = Geo(s.Bristle);
        _head = Geo(s.Head);
        _muzzle = Geo(s.Muzzle);
        _earL = Geo(s.EarLeft);
        _earR = Geo(s.EarRight);
        _earInL = Geo(s.EarInnerLeft);
        _earInR = Geo(s.EarInnerRight);
        _tufts = Geo(s.EarTufts, filled: false);
        _wrinkles = Geo(s.Wrinkles, filled: false);
        _foldLines = Geo(s.EarFoldLines, filled: false);

        _eyeL = Track(f.CreateEllipseGeometry(new Ellipse(s.EyeLeft, s.EyeRx, s.EyeRy)));
        _eyeR = Track(f.CreateEllipseGeometry(new Ellipse(s.EyeRight, s.EyeRx, s.EyeRy)));
        _lidMaskL = Track(f.CreateEllipseGeometry(new Ellipse(s.EyeLeft, s.EyeRx + 1.8f, s.EyeRy + 1.8f)));
        _lidMaskR = Track(f.CreateEllipseGeometry(new Ellipse(s.EyeRight, s.EyeRx + 1.8f, s.EyeRy + 1.8f)));

        var n = s.Nose;
        _nose = Geo(CatShapesHelpers.RoundedTriangle(n + new Vector2(-4.2f, -2.4f), n + new Vector2(4.2f, -2.4f), n + new Vector2(0, 2.6f), 1.8f));
        _mouth = Geo(new PathData()
            .MoveTo(n + new Vector2(0, 2.6f)).LineTo(n + new Vector2(0, 5.2f))
            .MoveTo(n + new Vector2(-6.5f, 4.8f))
            .CubicTo(n + new Vector2(-5.8f, 8.6f), n + new Vector2(-0.8f, 8.6f), n + new Vector2(0, 5.2f))
            .CubicTo(n + new Vector2(0.8f, 8.6f), n + new Vector2(5.8f, 8.6f), n + new Vector2(6.5f, 4.8f)), filled: false);

        var w = new PathData();
        int count = a.Hairless ? 2 : 3;
        float len = a.Hairless ? 18f : 26f;
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < count; i++)
            {
                float y = n.Y + 4f + i * 3.5f;
                var p0 = new Vector2(n.X + side * 15f * a.MuzzleSize, y);
                var p1 = new Vector2(p0.X + side * len, y - 5f + i * 6f);
                var mid = (p0 + p1) / 2f + new Vector2(0, -2f);
                w.MoveTo(p0).CubicTo(p0 + (mid - p0) * 0.66f, p1 + (mid - p1) * 0.66f, p1);
            }
        _whiskers = Geo(w, filled: false);

        List<(ID2D1Geometry, Mark)> MarkGeos(List<Mark> ms) => ms.Select(m => (Geo(m.Path), m)).ToList();
        _headMarks = MarkGeos(_marks.Head);
        _bodyMarks = MarkGeos(_marks.Body);
        _earLMarks = MarkGeos(_marks.EarLeft);
        _earRMarks = MarkGeos(_marks.EarRight);

        List<(ID2D1Geometry, AccPart)> AccGeos(List<AccPart> ps) => ps.Select(p => (Geo(p.Path, !p.Stroke), p)).ToList();
        _accBack = AccGeos(_acc.HeadBack);
        _accFront = AccGeos(_acc.HeadFront);
        _accFace = AccGeos(_acc.Face);
        _accNeck = AccGeos(_acc.Neck);

        _round = Track(f.CreateStrokeStyle(new StrokeStyleProperties1
        {
            StartCap = CapStyle.Round, EndCap = CapStyle.Round, DashCap = CapStyle.Round, LineJoin = LineJoin.Round, MiterLimit = 10f,
        }, Array.Empty<float>()));
        _brush = Track(_gpu.Ctx.CreateSolidColorBrush(new Color4(1, 1, 1, 1)));

        var baseColor = Slot(_marks.BaseSlot);
        _darkCat = CatRandomizer.Luminance(baseColor) < 0.28f;
        _line = _darkCat ? baseColor.Mix(new RgbaColor(1, 1, 1), 0.42f) : a.Outline.Mix(baseColor, 0.25f);
        _whiskerColor = _darkCat ? new RgbaColor(1, 1, 1, 0.55f) : a.Outline.WithAlpha(0.32f);
        _edge = _darkCat ? baseColor.Mix(new RgbaColor(1, 1, 1), 0.12f) : baseColor.Darker(0.2f);
        _hatch = _darkCat ? baseColor.Mix(new RgbaColor(1, 1, 1), 0.5f) : baseColor.Darker(0.32f);
        _armTone = _darkCat ? baseColor.Mix(new RgbaColor(1, 1, 1), 0.06f) : baseColor.Darker(0.035f);
        CreateRoamResources(baseColor);
    }

    private void ReleaseResources()
    {
        foreach (var r in _res) r.Dispose();
        _res.Clear();
    }

    private RgbaColor Slot(ColorSlot s) => CoatPattern.Resolve(_look, s);

    private ID2D1SolidColorBrush B(RgbaColor c, float alpha = 1f)
    {
        _brush.Color = new Color4(c.R, c.G, c.B, c.A * alpha);
        return _brush;
    }

    private static Matrix3x2 RotateAround(Vector2 pivot, float radians) =>
        Matrix3x2.CreateTranslation(-pivot) * Matrix3x2.CreateRotation(radians) * Matrix3x2.CreateTranslation(pivot);

    /// <summary>Fills a part and paints its markings clipped to it.</summary>
    private void Part(ID2D1Geometry g, ColorSlot fill, IEnumerable<(ID2D1Geometry g, Mark m)> marks, Matrix3x2? markTransform = null)
    {
        var ctx = _gpu.Ctx;
        ctx.FillGeometry(g, B(Slot(fill)));
        bool any = false;
        foreach (var (mg, m) in marks)
        {
            if (!any)
            {
                PushClip(g);
                any = true;
                if (markTransform is { } mt) ctx.Transform = mt;
            }
            DrawMark(mg, m);
        }
        if (any) ctx.PopLayer();
    }

    private void DrawMark(ID2D1Geometry g, Mark m)
    {
        var ctx = _gpu.Ctx;
        var color = m.Color ?? Slot(m.Slot);
        if (!m.Soft)
        {
            ctx.FillGeometry(g, B(color, m.Alpha));
            return;
        }
        // Soft edge: stacked, shrinking copies with low alpha approximate a radial fade.
        var bounds = g.GetBounds();
        var c = new Vector2((bounds.Left + bounds.Right) / 2f, (bounds.Top + bounds.Bottom) / 2f);
        var saved = ctx.Transform;
        foreach (float sc in stackalloc[] { 1.12f, 0.98f, 0.84f, 0.7f })
        {
            ctx.Transform = Matrix3x2.CreateScale(sc, c) * saved;
            ctx.FillGeometry(g, B(color, m.Alpha * 0.3f));
        }
        ctx.Transform = saved;
    }

    private void FrameMarks(ID2D1Geometry clip)
    {
        if (_frameMarks.Count == 0) return;
        PushClip(clip);
        foreach (var m in _frameMarks)
        {
            using var g = D2DPath.ToGeometry(_gpu.Factory, m.Path);
            DrawMark(g, m);
        }
        _gpu.Ctx.PopLayer();
        _frameMarks.Clear();
    }

    /// <summary>The whole body leaning and shifting its weight (cat design space).</summary>
    /// <remarks>
    /// Mostly a shear around the seat, so the bottom stays planted while the chest and head swing
    /// over toward the working paw; a little rotation keeps it from looking like a slanted card.
    /// </remarks>
    public Matrix3x2 LeanMatrix(in CatPose pose)
    {
        var pivot = _shapes.BodyPivot;
        var shear = new Matrix3x2(1f, 0f, -0.85f * pose.BodyLean, 1f, 0f, 0f);
        return Matrix3x2.CreateTranslation(-pivot) * shear * Matrix3x2.CreateRotation(0.3f * pose.BodyLean)
             * Matrix3x2.CreateTranslation(pivot) * Matrix3x2.CreateTranslation(pose.BodyShift);
    }

    /// <summary>The head rides on the leaning neck without being sheared: it moves and tilts only.</summary>
    private Matrix3x2 HeadFollow(in CatPose pose)
    {
        var neck = _shapes.HeadPivot;
        return RotateAround(neck, 0.45f * pose.BodyLean) * Matrix3x2.CreateTranslation(BodyPoint(neck, pose) - neck);
    }

    /// <summary>Where a point of the body (cat design units) is after the lean.</summary>
    public Vector2 BodyPoint(Vector2 catPoint, in CatPose pose) => Vector2.Transform(catPoint, LeanMatrix(pose));

    private Matrix3x2 BodyMatrix(in CatPose pose, Matrix3x2 world)
    {
        var s = _shapes;
        float b = pose.Breath;
        return Matrix3x2.CreateTranslation(-s.BodyPivot)
             * Matrix3x2.CreateScale(1f + 0.012f * b, 1f + 0.03f * b)
             * Matrix3x2.CreateTranslation(s.BodyPivot) * LeanMatrix(pose) * world;
    }

    /// <summary>Tail and body (everything behind the keyboard).</summary>
    /// <param name="world">Cat design units → target pixels.</param>
    public void DrawBack(in CatPose pose, Matrix3x2 world)
    {
        var ctx = _gpu.Ctx;
        var s = _shapes;

        DrawTail(pose, Matrix3x2.CreateTranslation(s.TailBase) * LeanMatrix(pose) * world);

        ctx.Transform = BodyMatrix(pose, world);
        // Frightened: the fur along the sides and shoulders stands on end.
        if (pose.TailPuff > 0.03f && !_look.Hairless)
        {
            float k = Math.Clamp(pose.TailPuff, 0f, 1f);
            ctx.Transform = Matrix3x2.CreateScale(0.93f + 0.09f * k, 0.97f + 0.04f * k, s.BodyCenter) * BodyMatrix(pose, world);
            ctx.FillGeometry(_bristle, B(Slot(_marks.BaseSlot), Math.Clamp(k * 1.6f, 0f, 1f)));
            ctx.Transform = BodyMatrix(pose, world);
        }
        // Flat: one plain silhouette, no shading; a few tapered fur strokes hint at the legs.
        Part(_body, _marks.BaseSlot, _bodyMarks);
        if (_marks.ShowBelly) ctx.FillGeometry(_belly, B(Slot(_marks.BellySlot)));
        ctx.FillGeometry(_hatches, B(_hatch));
    }

    private void DrawTail(in CatPose pose, Matrix3x2 transform)
    {
        if (_look.TailLength < 0.1f) return;
        var ctx = _gpu.Ctx;
        ctx.Transform = transform;
        // Frightened: a bottle-brush tail, twice as thick and ragged.
        float puff = Math.Clamp(pose.TailPuff, 0f, 1f);
        float fluff = (_look.Hairless ? 0.55f : 0.95f * _look.TailFluff * (1f + 0.15f * _look.FurLength)) * (1f + (_look.Hairless ? 0.3f : 0.8f) * puff);
        using var tail = D2DPath.ToGeometry(_gpu.Factory, pose.Tail.BuildOutline(fluff, _look.TailLength, _look.Hairless ? 0f : puff));
        ctx.FillGeometry(tail, B(Slot(_marks.TailSlot)));
        CoatPattern.TailMarks(_marks, pose.Tail.Points[..pose.Tail.VisiblePoints(_look.TailLength)], _frameMarks);
        FrameMarks(tail);
    }

    /// <summary>Neck accessories, drawn over the legs (on the chest) and under the head.</summary>
    public void DrawNeck(in CatPose pose, Matrix3x2 world)
    {
        if (_accNeck.Count == 0 && _acc.BellAnchor is null) return;
        var ctx = _gpu.Ctx;
        var bodyM = BodyMatrix(pose, world);
        ctx.Transform = bodyM;
        DrawAccessories(_accNeck);
        if (_acc.BellAnchor is { } anchor)
        {
            // Bell swings like a pendulum.
            ctx.Transform = RotateAround(anchor, pose.BellAngle) * bodyM;
            var gold = Accessories.Resolve(_look, AccSlot.Gold);
            var bell = new Ellipse(anchor + new Vector2(0, 5.5f), 5f, 5f);
            ctx.FillEllipse(bell, B(gold));
            ctx.DrawEllipse(bell, B(gold.Darker(0.3f)), 1.2f);
            ctx.DrawLine(anchor + new Vector2(-2.6f, 7.2f), anchor + new Vector2(2.6f, 7.2f), B(gold.Darker(0.45f)), 1.1f, _round);
            ctx.FillEllipse(new Ellipse(anchor + new Vector2(-1.5f, 4f), 1.2f, 1.2f), B(new RgbaColor(1, 1, 1), 0.8f));
        }
    }

    /// <summary>One front leg reaching from the shoulder to the paw (scene units).</summary>
    /// <param name="bend">Elbow bend in design units (+ bows toward the screen's right).</param>
    /// <param name="overFace">The paw is raised in front of the face (grooming, swatting).</param>
    public void DrawArm(Vector2 shoulder, Vector2 paw, float lift, float press, float bend, Matrix3x2 sceneWorld, bool overFace = false)
    {
        var ctx = _gpu.Ctx;
        var p = paw + new Vector2(0, -6f * lift + 1f * press);
        if (overFace)
        {
            // Fur against fur of the same colour: a soft shadow under the forearm keeps a raised
            // paw readable over the face without drawing any line around it.
            ctx.Transform = Matrix3x2.CreateTranslation(1.4f, 2.6f) * sceneWorld;
            var shade = (_darkCat ? Slot(_marks.BaseSlot).Darker(0.45f) : Slot(_marks.BaseSlot).Darker(0.3f)).WithAlpha(0.4f);
            using var fore = D2DPath.ToGeometry(_gpu.Factory, PathData.Limb(Vector2.Lerp(shoulder, p, 0.5f), p, bend * 0.5f, 9f, ArmWristR, 1.2f, 0f));
            ctx.FillGeometry(fore, B(shade));
            ctx.FillEllipse(new Ellipse(p + new Vector2(0, 1.4f), 7.6f, 5.2f), B(shade));
        }
        ctx.Transform = sceneWorld;
        // The leg is part of the silhouette: it leaves the body broad at the shoulder, where its
        // outer edge continues the flank, and thins toward the wrist. Same colour as the body and
        // no lines, so it only shows where it reaches past the body or crosses the chest patch.
        using (var arm = D2DPath.ToGeometry(_gpu.Factory, PathData.Limb(shoulder, p, bend, ArmShoulderR, ArmWristR, 1.8f, 0f)))
        {
            ctx.FillGeometry(arm, B(Slot(_marks.BaseSlot)));
            CoatPattern.ArmMarks(_marks, shoulder, p, _frameMarks);
            FrameMarks(arm);
        }

        // Paw: a small mitten a little wider than the wrist; squashes when pressing.
        float sx = 1f + 0.08f * press, sy = 1f - 0.12f * press;
        var pawEllipse = new Ellipse(p + new Vector2(0, 1.4f), 7.4f * sx, 5f * sy);
        var pawColor = Slot(_marks.PawSlot);
        ctx.FillEllipse(pawEllipse, B(pawColor == Slot(_marks.BaseSlot) ? _armTone : pawColor));
    }

    /// <summary>
    /// How far the mouth has moved from where it sits at rest (cat design units): the head leans,
    /// tilts, droops and turns, and a paw raised to be licked has to follow it.
    /// </summary>
    public Vector2 MouthMotion(in CatPose pose)
    {
        var s = _shapes;
        var mouth = s.Nose + new Vector2(0f, 9f);
        var rest = Vector2.Transform(mouth, Matrix3x2.CreateScale(HeadScale, s.HeadPivot));
        var headM = Matrix3x2.CreateScale(HeadScale, s.HeadPivot) * RotateAround(s.HeadPivot, pose.HeadTilt)
                  * Matrix3x2.CreateTranslation(pose.HeadOffset + new Vector2(0, -2.2f * pose.Breath)) * HeadFollow(pose);
        var faceM = Matrix3x2.CreateTranslation(pose.HeadLook.X * 7f, pose.HeadLook.Y * 5.5f) * headM;
        return Vector2.Transform(mouth, faceM) - rest;
    }

    /// <summary>Head, ears, face and head/face accessories (in front of the legs).</summary>
    public void DrawHead(in CatPose pose, Matrix3x2 world)
    {
        var ctx = _gpu.Ctx;
        var s = _shapes;
        float b = pose.Breath;

        var headM = Matrix3x2.CreateScale(HeadScale, s.HeadPivot) * RotateAround(s.HeadPivot, pose.HeadTilt)
                  * Matrix3x2.CreateTranslation(pose.HeadOffset + new Vector2(0, -2.2f * b))
                  * HeadFollow(pose) * world;
        var faceM = Matrix3x2.CreateTranslation(pose.HeadLook.X * 7f, pose.HeadLook.Y * 5.5f) * headM;
        var markM = Matrix3x2.CreateTranslation(pose.HeadLook.X * 4.5f, pose.HeadLook.Y * 3.5f) * headM;

        ctx.Transform = headM;
        DrawAccessories(_accBack);

        // Ears behind the head; they shift a little with the head turn (parallax).
        var earShift = Matrix3x2.CreateTranslation(pose.HeadLook.X * 2f, pose.HeadLook.Y * 1.2f);
        DrawEar(RotateAround(s.EarLeftPivot, pose.EarLeft) * earShift * headM, _earL, _earInL, _marks.EarLeftSlot, _earLMarks);
        DrawEar(RotateAround(s.EarRightPivot, pose.EarRight) * earShift * headM, _earR, _earInR, _marks.EarRightSlot, _earRMarks);

        ctx.Transform = headM;
        Part(_head, _marks.BaseSlot, _headMarks, markM);
        if (_look.Hairless) ctx.DrawGeometry(_wrinkles, B(_line, 0.35f), 1.3f, _round);

        ctx.Transform = faceM;
        ctx.FillEllipse(new Ellipse(s.BlushLeft, 7f, 4.2f), B(_look.Blush, _darkCat ? 0.12f : 0.25f));
        ctx.FillEllipse(new Ellipse(s.BlushRight, 7f, 4.2f), B(_look.Blush, _darkCat ? 0.12f : 0.25f));
        var muzzle = Slot(_marks.MuzzleSlot);
        if (muzzle != Slot(_marks.BaseSlot)) ctx.FillGeometry(_muzzle, B(muzzle));

        DrawEye(s.EyeLeft, _eyeL, _lidMaskL, _look.Iris, pose);
        DrawEye(s.EyeRight, _eyeR, _lidMaskR, _look.IrisRightOrLeft, pose);

        ctx.DrawGeometry(_whiskers, B(_whiskerColor), 1f, _round);
        DrawMouth(pose);
        ctx.FillGeometry(_nose, B(_look.Nose));
        DrawSnoreBubble(pose);

        DrawAccessories(_accFace);
        ctx.Transform = headM;
        DrawAccessories(_accFront);
    }

    /// <summary>Closed mouth line, an open yawning mouth, and/or a licking tongue.</summary>
    private void DrawMouth(in CatPose pose)
    {
        var ctx = _gpu.Ctx;
        var n = _shapes.Nose;
        float m = pose.MouthOpen, tg = pose.Tongue;
        if (m < 0.06f)
        {
            ctx.DrawGeometry(_mouth, B(_line, 0.9f), 1.4f, _round);
        }
        else
        {
            // Open mouth: dark oval with a pink tongue at the bottom and two little fangs.
            var c = n + new Vector2(0, 7f + 3.5f * m);
            var mouth = new Ellipse(c, 4.5f + 3f * m, 1.5f + 6f * m);
            ctx.FillEllipse(mouth, B(RgbaColor.FromHex("#5E2329")));
            ctx.FillEllipse(new Ellipse(c + new Vector2(0, mouth.RadiusY * 0.45f), mouth.RadiusX * 0.72f, mouth.RadiusY * 0.5f), B(RgbaColor.FromHex("#E98A97")));
            if (m > 0.45f)
            {
                float fy = c.Y - mouth.RadiusY + 0.5f;
                foreach (float sx in stackalloc[] { -1f, 1f })
                {
                    var f0 = new Vector2(c.X + sx * mouth.RadiusX * 0.55f, fy);
                    var fang = new PathData().MoveTo(f0 + new Vector2(-1.3f, 0)).LineTo(f0 + new Vector2(1.3f, 0)).LineTo(f0 + new Vector2(0, 2.6f * m)).Close();
                    using var g = D2DPath.ToGeometry(_gpu.Factory, fang);
                    ctx.FillGeometry(g, B(new RgbaColor(1, 1, 1)));
                }
            }
        }
        if (tg > 0.05f)
        {
            // Tongue out for grooming licks.
            var tc = n + new Vector2(0, 9f + 2.5f * tg + 3f * m);
            var tongue = new Ellipse(tc, 2.9f, 1.8f + 2.1f * tg);
            ctx.FillEllipse(tongue, B(RgbaColor.FromHex("#E98A97")));
            ctx.DrawLine(tc + new Vector2(0, -tongue.RadiusY * 0.6f), tc + new Vector2(0, tongue.RadiusY * 0.3f), B(RgbaColor.FromHex("#B85A68"), 0.6f), 0.8f, _round);
        }
    }

    /// <summary>A bubble that swells and shrinks with each snore.</summary>
    private void DrawSnoreBubble(in CatPose pose)
    {
        if (pose.SnoreBubble < 0.03f) return;
        var ctx = _gpu.Ctx;
        float r = 1.2f + 6.5f * pose.SnoreBubble;
        var c = _shapes.Nose + new Vector2(4f + r * 0.8f, 1.5f + r * 0.3f);
        ctx.FillEllipse(new Ellipse(c, r, r), B(RgbaColor.FromHex("#CDEBFF"), 0.45f));
        ctx.DrawEllipse(new Ellipse(c, r, r), B(RgbaColor.FromHex("#8FB8D8"), 0.6f), 0.9f);
        ctx.FillEllipse(new Ellipse(c + new Vector2(-r * 0.35f, -r * 0.35f), r * 0.25f, r * 0.18f), B(new RgbaColor(1, 1, 1), 0.8f));
    }

    private void DrawEar(Matrix3x2 m, ID2D1Geometry ear, ID2D1Geometry inner, ColorSlot slot, List<(ID2D1Geometry, Mark)> marks)
    {
        var ctx = _gpu.Ctx;
        ctx.Transform = m;
        Part(ear, slot, marks);
        if (_shapes.HasInnerEars)
        {
            var c = slot == ColorSlot.Pattern || _darkCat ? _look.InnerEar.Mix(Slot(slot), 0.55f) : _look.InnerEar;
            ctx.FillGeometry(inner, B(c));
        }
        ctx.DrawGeometry(_tufts, B(Slot(slot).Mix(_line, 0.3f)), 1.4f, _round);
        ctx.DrawGeometry(_foldLines, B(_edge), 1.3f, _round);
    }

    private void DrawAccessories(List<(ID2D1Geometry g, AccPart p)> parts)
    {
        var ctx = _gpu.Ctx;
        foreach (var (g, p) in parts)
        {
            var c = Accessories.Resolve(_look, p.Slot);
            if (p.Stroke)
            {
                ctx.DrawGeometry(g, B(c.Darker(0.3f), p.Alpha), p.Width + 1.2f, _round);
                ctx.DrawGeometry(g, B(c, p.Alpha), p.Width, _round);
            }
            else
            {
                ctx.FillGeometry(g, B(c, p.Alpha));
                if (p.Alpha > 0.5f) ctx.DrawGeometry(g, B(c.Darker(0.25f)), 1.1f, _round);
            }
        }
    }

    private void DrawEye(Vector2 c, ID2D1Geometry eye, ID2D1Geometry lidMask, RgbaColor iris, in CatPose pose)
    {
        var ctx = _gpu.Ctx;
        var s = _shapes;
        float rx = s.EyeRx, ry = s.EyeRy;

        ctx.FillGeometry(eye, B(iris));
        PushClip(eye);
        // Vertical slit pupil that widens to round when the cat is excited, startled or the pointer is near.
        float d = Math.Clamp(pose.PupilDilation, 0f, 1f);
        var pc = c + pose.Pupil * new Vector2(rx * 0.32f, ry * 0.22f);
        float pw = rx * (0.4f + 0.32f * d), ph = ry * (0.66f + 0.12f * d);
        ctx.FillEllipse(new Ellipse(pc, pw, ph), B(_look.Pupil));
        // One small highlight, fixed relative to the eye (light comes from one direction).
        ctx.FillEllipse(new Ellipse(c + new Vector2(-rx * 0.3f, -ry * 0.36f), rx * 0.17f, ry * 0.16f), B(new RgbaColor(1, 1, 1), 0.9f));
        ctx.PopLayer();
        ctx.DrawGeometry(eye, B(_look.Pupil, 0.3f), 1f);

        float k = Math.Clamp(pose.LidClosure, 0f, 1f);
        if (k <= 0.001f) return;

        var lid = Slot(_marks.LidSlot);
        PushClip(lidMask);
        float lidRy = ry * 1.4f;
        float upperEdge = Lerp(c.Y - ry - 2f, c.Y + ry * 0.25f, k);
        // Lower lid overshoots the upper lid's centre so the corners close fully.
        float lowerEdge = Lerp(c.Y + ry + 2f, c.Y - ry * 0.35f, k * k);
        var upper = new Ellipse(new Vector2(c.X, upperEdge - lidRy), rx * 1.7f, lidRy);
        var lower = new Ellipse(new Vector2(c.X, lowerEdge + lidRy), rx * 1.7f, lidRy);
        ctx.FillEllipse(upper, B(lid));
        ctx.FillEllipse(lower, B(lid));
        bool happy = pose.Happy > 0.5f && k > 0.9f;
        if (!happy) ctx.DrawEllipse(upper, B(_line), 1.6f);
        ctx.PopLayer();

        if (happy)
        {
            // Content "^^" eyes: an upward arc instead of the lash line.
            var a = c + new Vector2(-rx * 0.85f, ry * 0.25f);
            var e = c + new Vector2(rx * 0.85f, ry * 0.25f);
            var path = new PathData().MoveTo(a)
                .CubicTo(a + new Vector2(rx * 0.2f, -ry * 0.9f), e + new Vector2(-rx * 0.2f, -ry * 0.9f), e);
            using var g = D2DPath.ToGeometry(_gpu.Factory, path, filled: false);
            ctx.DrawGeometry(g, B(_line), 1.8f, _round);
        }
    }

    /// <summary>Floating Zs (sleep) and hearts (petting), in cat design space.</summary>
    public void DrawParticles(Particles particles, Matrix3x2 world)
    {
        if (particles.Count == 0) return;
        var ctx = _gpu.Ctx;
        ctx.Transform = world;
        var s = _shapes;
        var zColor = _darkCat ? _line : _look.Outline;
        foreach (var p in particles.Items)
        {
            float a = p.Alpha;
            if (a <= 0.01f) continue;
            if (p.Kind == ParticleKind.Z)
            {
                var c = s.ZOrigin + p.Position;
                float h = p.Size * (0.8f + 0.4f * p.Age / p.Life) / 2f;
                var br = B(zColor, a * 0.75f);
                ctx.DrawLine(c + new Vector2(-h, -h), c + new Vector2(h, -h), br, 2f, _round);
                ctx.DrawLine(c + new Vector2(h, -h), c + new Vector2(-h, h), br, 2f, _round);
                ctx.DrawLine(c + new Vector2(-h, h), c + new Vector2(h, h), br, 2f, _round);
            }
            else
            {
                var c = s.HeartOrigin + p.Position;
                float r = p.Size / 2f;
                var heart = new PathData()
                    .MoveTo(c + new Vector2(0, r * 0.9f))
                    .CubicTo(c + new Vector2(-r * 1.6f, -r * 0.2f), c + new Vector2(-r * 0.8f, -r * 1.4f), c + new Vector2(0, -r * 0.45f))
                    .CubicTo(c + new Vector2(r * 0.8f, -r * 1.4f), c + new Vector2(r * 1.6f, -r * 0.2f), c + new Vector2(0, r * 0.9f))
                    .Close();
                using var g = D2DPath.ToGeometry(_gpu.Factory, heart);
                ctx.FillGeometry(g, B(new RgbaColor(1f, 0.45f, 0.58f), a));
            }
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Clips subsequent drawing to a geometry (in the current transform) until PopLayer.</summary>
    private void PushClip(ID2D1Geometry mask)
    {
        // D2D 1.1 allows a null layer: the context manages layer resources itself.
        _gpu.Ctx.PushLayer(new LayerParameters1
        {
            ContentBounds = LayerBounds,
            GeometricMask = mask,
            MaskAntialiasMode = AntialiasMode.PerPrimitive,
            MaskTransform = Matrix3x2.Identity,
            Opacity = 1f,
            LayerOptions = LayerOptions1.None,
        }, null!);
    }

    public void Dispose()
    {
        _gpu.DeviceRecreated -= OnDeviceRecreated;
        ReleaseResources();
    }
}

internal static class CatShapesHelpers
{
    public static PathData RoundedTriangle(Vector2 a, Vector2 b, Vector2 c, float r)
    {
        Span<Vector2> pts = [a, b, c];
        var path = new PathData();
        for (int i = 0; i < 3; i++)
        {
            Vector2 v = pts[i], prev = pts[(i + 2) % 3], next = pts[(i + 1) % 3];
            var entry = v + Vector2.Normalize(prev - v) * r;
            var exit = v + Vector2.Normalize(next - v) * r;
            if (i == 0) path.MoveTo(entry); else path.LineTo(entry);
            path.CubicTo(entry + (v - entry) * 0.55f, exit + (v - exit) * 0.55f, exit);
        }
        return path.Close();
    }
}
