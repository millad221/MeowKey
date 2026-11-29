using System.Diagnostics;
using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Desk;
using MeowKey.Core.Roam;
using MeowKey.Platform;
using static MeowKey.Platform.Win32;

namespace MeowKey.App;

/// <summary>
/// Roaming mode: the window shrinks to just the cat and follows it around the screen while it
/// walks along window tops and the taskbar.
/// </summary>
internal sealed partial class CatApp
{
    /// <summary>The roaming cat is the same size as at its desk, so getting up doesn't make it shrink.</summary>
    private const float RoamScale = 1f;
    private const float RoamWidth = 380f, RoamHeight = 270f;
    private static readonly Vector2 RoamAnchor = new(190f, 258f);

    private bool _roaming;
    private double _lastScan = double.NegativeInfinity;
    private nint _tracked;
    private Box _trackedBox;
    /// <summary>Sub-pixel part of the cat's position, drawn inside the window.</summary>
    private Vector2 _sub;
    private readonly RoamPaws _paws = new();

    private int ExtraDip => ShowPerf ? PerfHeightDip : 0;

    private Vector2 RoamAnchorPx => RoamAnchor * _window.PixelsPerUnit + new Vector2(0f, _window.ExtraHeightPx);

    private void ApplyWindowScene()
    {
        bool want = _s.Roam || _visiting;
        if (want && !_roaming) EnterRoam();
        else if (!want && _roaming) ExitRoam();
        else if (_roaming) _window.SetScene(_s.Scale * RoamScale, RoamWidth, RoamHeight, ExtraDip);
        else
        {
            _window.SetScale(_s.Scale, ExtraDip);
            _window.KeepOnScreen();
            RememberDeskPosition();
        }
    }

    /// <summary>The desk is restored at its top-left corner, so keep that in step with size changes.</summary>
    private void RememberDeskPosition()
    {
        var b = _window.Bounds();
        if (_s.PosX == b.Left && _s.PosY == b.Top) return;
        _s.PosX = b.Left;
        _s.PosY = b.Top;
        SaveSettings();
    }

    private void EnterRoam()
    {
        // Start sitting exactly where the desk cat sits; on an errand the empty desk stays behind.
        var b = _window.Bounds();
        float deskPpu = _window.PixelsPerUnit;
        var feet = new Vector2((b.Left + b.Right) / 2f, b.Top + _window.ExtraHeightPx + (_desk.Layout.CatOffset.Y + RoamFigure.FrontFeet.Y) * deskPpu);
        if (_visiting) ShowDeskGhost(b);
        _roaming = true;
        _window.SetScene(_s.Scale * RoamScale, RoamWidth, RoamHeight, ExtraDip);
        float ppu = _window.PixelsPerUnit;
        _ledgeCache = LedgeScanner.Scan(_window.Handle, RoamRig.Room * ppu, (2f * RoamRig.EdgeMargin + 20f) * ppu);
        _roam.PlaceSitting(feet, ppu, _ledgeCache);
        // Put the window under the paws right away so nothing jumps on the first frame.
        var tl = feet - RoamAnchorPx;
        _window.MoveTo((int)MathF.Floor(tl.X), (int)MathF.Floor(tl.Y));
        _tracked = 0;
        _lastScan = double.NegativeInfinity;
        _fullRate = true;
    }

    private void ExitRoam()
    {
        _roaming = false;
        _deskGhost?.Hide();
        _cat.TailLift = 0f;
        _cat.TailCurlBias = 0f;
        _window.SetScene(_s.Scale, SceneLayout.Width, SceneLayout.Height, ExtraDip);
        if (_s.PosX is { } x && _s.PosY is { } y) _window.MoveTo(x, y);
        _window.KeepOnScreen();
        RememberDeskPosition();
        _lastBounds = _window.Bounds();
        _fullRate = true;
    }

    private StillWindow? _deskGhost;

    /// <summary>A still picture of the desk, keyboard and mouse left where they are while the cat is away.</summary>
    private void ShowDeskGhost(RECT b)
    {
        float ppu = _window.PixelsPerUnit;
        var layout = _desk.Layout;
        var world = Matrix3x2.CreateScale(ppu) * Matrix3x2.CreateTranslation(0, _window.ExtraHeightPx);
        _scene.Prepare(layout, world);
        float time = (float)_clock.Elapsed.TotalSeconds;
        var px = _gpu.RenderToPixels(b.Width, b.Height, _ => _scene.Desk.Draw(layout, _desk, world, time), out int stride);
        _deskGhost ??= new StillWindow();
        _deskGhost.Show(px, stride, b.Width, b.Height, b.Left, b.Top);
    }

    private HitPart RoamHitTest(int screenX, int screenY)
    {
        var b = _window.Bounds();
        float ppu = _window.PixelsPerUnit;
        var local = (new Vector2(screenX - b.Left, screenY - b.Top) - RoamAnchorPx - _sub) / ppu;
        return RoamFigure.HitTest(local, _roam.Pose, _scene.Cat.Look.BodyWidth);
    }

    private void ScanLedges()
    {
        float ppu = _window.PixelsPerUnit;
        _ledgeCache = LedgeScanner.Scan(_window.Handle, RoamRig.Room * ppu, (2f * RoamRig.EdgeMargin + 20f) * ppu);
        _roam.SetLedges(_ledgeCache);
    }

    /// <summary>Keeps the cat on a window that is being moved, between full scans.</summary>
    private void TrackGround()
    {
        nint owner = _roam.Ground is { } g ? g.Owner : 0;
        if (owner != _tracked)
        {
            _tracked = owner;
            if (owner != 0 && !LedgeScanner.TryBounds(owner, out _trackedBox)) _tracked = 0;
            return;
        }
        if (owner == 0) return;
        if (!LedgeScanner.TryBounds(owner, out var box))
        {
            // Minimized or closed under the cat's paws.
            _tracked = 0;
            ScanLedges();
            return;
        }
        var d = new Vector2(box.Left - _trackedBox.Left, box.Top - _trackedBox.Top);
        _trackedBox = box;
        if (d != Vector2.Zero)
        {
            _roam.Carry(owner, d);
            _fullRate = true;
        }
    }

    private void RenderRoamFrame(long t0, double now, float dt, POINT cursor, bool cursorMoved)
    {
        float ppu = _window.PixelsPerUnit;
        if (now - _lastScan > (_mood.IsAsleep ? 1.0 : 0.25))
        {
            _lastScan = now;
            ScanLedges();
        }
        TrackGround();

        var bounds = _window.Bounds();
        var anchor = RoamAnchorPx;
        var moved = new Vector2(bounds.Left - _lastBounds.Left, bounds.Top - _lastBounds.Top);
        _lastBounds = bounds;
        if (_window.IsDragging)
        {
            _roam.Hold(new Vector2(bounds.Left, bounds.Top) + anchor, dt);
            if (moved != Vector2.Zero && dt > 0) _cat.Nudge(moved / ppu / dt);
        }
        else
        {
            UpdateLift(now, dt, ppu);
        }

        var pointer = new Vector2(cursor.X, cursor.Y);
        var head = _roam.Feet + RoamFigure.HeadCenter(_roam.Pose) * ppu;
        _mood.Update(dt, new Senses
        {
            Input = _inputThisFrame,
            PetHeld = Petted,
            KeysPressed = _keysThisFrame,
            Clicks = _clicksThisFrame,
            Cursor = (pointer - head) / ppu,
        });
        _inputThisFrame = false;
        _keysThisFrame = _clicksThisFrame = 0;
        if (_mood.TakeMeow()) _sound.Meow();
        // Chewing or lapping only once the head is down in the bowl.
        bool inBowl = _roam.Pose.Dip > 0.7f;
        UpdateSounds(now, _act == RoamAct.Scratch ? LoopSound.Scratch
                        : _act == RoamAct.Eat && inBowl ? LoopSound.Eat
                        : _act == RoamAct.Drink && inBowl ? LoopSound.Drink
                        : _mood.IsPurring ? LoopSound.Purr : _mood.IsSnoring ? LoopSound.Snore : LoopSound.None);
        var mood = _mood.Output;
        var senses = new RoamSenses
        {
            Cursor = pointer,
            CursorMoved = cursorMoved && !_window.IsInteracting,
            Asleep = _mood.IsAsleep,
            Sleepy = _mood.State == Core.Behavior.Activity.Sleepy,
            Busy = _mood.State == Core.Behavior.Activity.Grooming,
            // Petted, or its name was called: it stops, sits and looks at you.
            Petted = Petted || _mood.IsPurring || _mood.IsCalled,
            Follow = _s.RoamFollow,
            // Turns to face you to wash, wave or swat, so the paw can be seen.
            FaceViewer = mood.Paw is not null,
            Fear = mood.Fear,
            // Washing its body: side-on, head turned back to the flank.
            Lick = mood.LickBody > 0.5f,
            RumpPet = _petRump && Petted,
        };
        if (Shy)
        {
            // A password is being typed: it stops, sits facing you and covers its eyes.
            senses.FaceViewer = true;
            senses.Busy = true;
            senses.Follow = false;
            senses.Lick = false;
        }
        if (_wish == Core.Care.Need.Love && _errand is null && !_goingHome)
        {
            // Wants to be petted: come over to the pointer.
            senses.Follow = true;
            senses.CursorMoved = true;
        }
        ErrandSenses(ref senses, dt);
        var shown = Shy ? Bashful(mood) : mood with { KneadBlend = 0f, StretchBlend = 0f };
        // Stroked at the base of the tail: tail straight up, eyes closed with pleasure.
        if (_petRump && Petted) shown = shown with { TailBase = -0.95f, TailCurl = -0.1f, TailSway = 0.4f, Happy = 1f, LidFloor = 1f };
        _cat.Apply(ActMood(shown, (float)now));
        _roam.Update(dt, ppu, senses);
        var rp = _roam.Pose;
        var pawMood = _act == RoamAct.Play ? ActMood(mood, (float)now).Paw : _act == RoamAct.None ? mood.Paw : null;
        if (pawMood is { InFront: true } raised)
        {
            // Follow the face (as drawn sitting: a gentler lean, no shift) so a licked paw meets the tongue.
            var drawn = _cat.Pose;
            drawn.BodyLean *= 0.4f;
            drawn.BodyShift = Vector2.Zero;
            pawMood = raised with { Target = raised.Target + _scene.Cat.MouthMotion(drawn) };
        }
        PawRequest? otherPaw = null;
        if (Shy)
        {
            var drawn = _cat.Pose;
            drawn.BodyLean *= 0.4f;
            drawn.BodyShift = Vector2.Zero;
            var face = _scene.Cat.MouthMotion(drawn);
            pawMood = new PawRequest(Hand.Left, EyeCover(Hand.Left) + face, 1f, InFront: true);
            otherPaw = new PawRequest(Hand.Right, EyeCover(Hand.Right) + face, 1f, InFront: true);
        }
        _paws.Update(dt, pawMood, rp.State == RoamState.Sit && rp.Front > 0.9f, otherPaw);
        (_cat.TailLift, _cat.TailCurlBias) = RoamFigure.Tail(rp);
        _cat.SetBodyInfluence(0f, Vector2.Zero);
        _cat.Update(dt, (pointer - head) / ppu, new Vector2(_roam.Facing * 300f, 0f), rp.Front < 0.5f ? 0.85f : 0f);
        _stats.Tick(now);

        // The window follows the paws; the sub-pixel remainder is drawn inside it so motion stays smooth.
        if (!_window.IsDragging)
        {
            var tl = _roam.Feet - anchor;
            int x = (int)MathF.Floor(tl.X), y = (int)MathF.Floor(tl.Y);
            _sub = new Vector2(tl.X - x, tl.Y - y);
            if (x != bounds.Left || y != bounds.Top)
            {
                _window.MoveTo(x, y);
                _lastBounds = _window.Bounds();
            }
        }
        else
        {
            _sub = Vector2.Zero;
        }

        _window.SetClickThrough(_s.Locked || RoamHitTest(cursor.X, cursor.Y) == HitPart.None);
        _fullRate = cursorMoved || _roam.NeedsFullRate || _cat.NeedsFullRate || _paws.IsMoving || _window.IsInteracting;

        var ctx = _gpu.Ctx;
        var world = Matrix3x2.CreateScale(ppu) * Matrix3x2.CreateTranslation(anchor + _sub);
        ctx.BeginDraw();
        ClearTarget();
        _scene.Cat.DrawRoam(_cat.Pose, rp, world, _cat.Particles, _paws);
        DrawActProps(rp, ppu, (float)now, world);
        if (rp.Litter > 0.3f) _careArt.DrawLitterFront(world);
        if (_grains.Count > 0) _careArt.DrawGrains(_grains.Select(g => (g.At, Math.Clamp(1f - g.Age / 0.9f, 0f, 1f))), world);
        if (_stink > 0f) _careArt.DrawStink(new Vector2((rp.Face >= 0f ? -1f : 1f) * 70f, -40f), (float)now, Math.Clamp(_stink, 0f, 1f), world);
        DrawWish(RoamFigure.HeadCenter(rp), rp.Front >= 0.5f || rp.Face >= 0f ? 1f : -1f, world);
        _perf?.Draw(_window.Dpi / 96f, _gpu.Width, _window.ExtraHeightPx);
        double workMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        _gpu.EndDrawAndPresent();
        _lastRender = _clock.Elapsed.TotalSeconds;
        _perf?.FrameDone(workMs);
        if (now - _lastStatsSave > 30) { _stats.Save(); _lastStatsSave = now; }
    }
}
