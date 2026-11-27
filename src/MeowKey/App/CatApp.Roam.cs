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
    /// <summary>The roaming cat is drawn smaller than the desk scene.</summary>
    private const float RoamScale = 0.55f;
    private const float RoamWidth = 300f, RoamHeight = 270f;
    private static readonly Vector2 RoamAnchor = new(150f, 258f);

    private bool _roaming;
    private double _lastScan = double.NegativeInfinity;
    private nint _tracked;
    private Box _trackedBox;
    /// <summary>Sub-pixel part of the cat's position, drawn inside the window.</summary>
    private Vector2 _sub;

    private int ExtraDip => ShowPerf ? PerfHeightDip : 0;

    private Vector2 RoamAnchorPx => RoamAnchor * _window.PixelsPerUnit + new Vector2(0f, _window.ExtraHeightPx);

    private void ApplyWindowScene()
    {
        if (_s.Roam && !_roaming) EnterRoam();
        else if (!_s.Roam && _roaming) ExitRoam();
        else if (_roaming) _window.SetScene(_s.Scale * RoamScale, RoamWidth, RoamHeight, ExtraDip);
        else _window.SetScale(_s.Scale, ExtraDip);
    }

    private void EnterRoam()
    {
        // Start where the cat sits now, and let it drop onto whatever is below.
        var b = _window.Bounds();
        float deskPpu = _window.PixelsPerUnit;
        var feet = new Vector2((b.Left + b.Right) / 2f, b.Top + _window.ExtraHeightPx + (_desk.Layout.CatOffset.Y + 236f) * deskPpu);
        _roaming = true;
        _window.SetScene(_s.Scale * RoamScale, RoamWidth, RoamHeight, ExtraDip);
        _roam.Place(feet, _window.PixelsPerUnit);
        _tracked = 0;
        _lastScan = double.NegativeInfinity;
        _fullRate = true;
    }

    private void ExitRoam()
    {
        _roaming = false;
        _cat.TailLift = 0f;
        _cat.TailCurlBias = 0f;
        _window.SetScene(_s.Scale, SceneLayout.Width, SceneLayout.Height, ExtraDip);
        if (_s.PosX is { } x && _s.PosY is { } y) _window.MoveTo(x, y);
        _lastBounds = _window.Bounds();
        _fullRate = true;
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
        _roam.SetLedges(LedgeScanner.Scan(_window.Handle, RoamRig.Room * ppu, (2f * RoamRig.EdgeMargin + 20f) * ppu));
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

        var pointer = new Vector2(cursor.X, cursor.Y);
        var head = _roam.Feet + RoamFigure.HeadCenter(_roam.Pose) * ppu;
        _mood.Update(dt, new Senses
        {
            Input = _inputThisFrame,
            PetHeld = _petHeld,
            KeysPressed = _keysThisFrame,
            Clicks = _clicksThisFrame,
            Cursor = (pointer - head) / ppu,
        });
        _inputThisFrame = false;
        _keysThisFrame = _clicksThisFrame = 0;
        if (_mood.TakeMeow()) _sound.Meow();
        _sound.Loop(_mood.IsPurring ? LoopSound.Purr : _mood.IsSnoring ? LoopSound.Snore : LoopSound.None);
        _cat.Apply(_mood.Output with { Paw = null, KneadBlend = 0f, StretchBlend = 0f });

        _roam.Update(dt, ppu, new RoamSenses
        {
            Cursor = pointer,
            CursorMoved = cursorMoved && !_window.IsInteracting,
            Asleep = _mood.IsAsleep,
            Sleepy = _mood.State == Core.Behavior.Activity.Sleepy,
            Petted = _petHeld || _mood.IsPurring,
            Follow = _s.RoamFollow,
        });
        var rp = _roam.Pose;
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
        _fullRate = cursorMoved || _roam.NeedsFullRate || _cat.NeedsFullRate || _window.IsInteracting;

        var ctx = _gpu.Ctx;
        var world = Matrix3x2.CreateScale(ppu) * Matrix3x2.CreateTranslation(anchor + _sub);
        ctx.BeginDraw();
        ClearTarget();
        _scene.Cat.DrawRoam(_cat.Pose, rp, world, _cat.Particles);
        _perf?.Draw(_window.Dpi / 96f, _gpu.Width, _window.ExtraHeightPx);
        double workMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        _gpu.EndDrawAndPresent();
        _lastRender = _clock.Elapsed.TotalSeconds;
        _perf?.FrameDone(workMs);
        if (now - _lastStatsSave > 30) { _stats.Save(); _lastStatsSave = now; }
    }
}
