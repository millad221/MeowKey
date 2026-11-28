using System.Numerics;
using MeowKey.Core.Care;
using MeowKey.Core.Roam;
using MeowKey.Localization;
using MeowKey.Platform;
using MeowKey.Rendering;
using static MeowKey.Platform.Win32;

namespace MeowKey.App;

/// <summary>
/// Care: bowls and a litter box the user puts anywhere on the screen, and the cat's needs. When
/// hungry, thirsty or in need of the litter box the cat gets up (leaving its desk if it is
/// sitting there), walks to the right spot, eats, drinks or goes, and comes back. If a bowl is
/// empty, the box is dirty or there is none, it asks with a thought bubble and a meow; it also
/// asks to be petted now and then.
/// </summary>
internal sealed unsafe partial class CatApp : IItemHost
{
    private const int IdItemRefill = 1, IdItemRemove = 2;
    private const float ErrandTimeout = 90f;

    private readonly CatNeeds _needs = new();
    private readonly List<ItemWindow> _items = new();
    private CareArt _careArt = null!;
    private List<Ledge> _ledgeCache = new();
    private double _lastCareScan = double.NegativeInfinity, _nextAsk, _lastNeedsSave;

    private Need? _errand;
    private ItemWindow? _errandItem;
    private float _approachSide = 1f, _errandTime, _actLeft;
    private RoamAct _act;
    /// <summary>The cat left its desk for an errand and goes back afterwards.</summary>
    private bool _visiting, _goingHome;
    private Vector2 _deskFeet;
    private Need? _wish;
    private float _wishAlpha, _itemPpu, _actStart, _ropeWiggle;
    /// <summary>Not to use the item but to complain about it: paw at an empty bowl, glare at a dirty box.</summary>
    private RoamAct _special;
    private double _nextDemand, _nextAngry;
    private float _actTime, _stink;
    private int _actCue;
    private bool _poop, _ropeHidden;
    private readonly List<Grain> _grains = new();

    /// <summary>A grain of litter kicked up while digging (cat units, feet at the origin).</summary>
    private record struct Grain(Vector2 At, Vector2 Velocity, float Age);

    public CatNeeds Needs => _needs;
    public IReadOnlyList<ItemWindow> Items => _items;

    private void InitCare()
    {
        _careArt = new CareArt(_gpu);
        _gpu.DeviceRecreated += () => { _careArt.Dispose(); _careArt = new CareArt(_gpu); RenderItems(); };
        for (int i = 0; i < CatNeeds.Count; i++) _needs[(Need)i] = _s.NeedLevels[i];
        foreach (var item in _s.Items) _items.Add(new ItemWindow(item, this));
        ScanForCare();
        _itemPpu = ItemPpu;
        RenderItems();
        _window.SetTopMost(_s.TopMost);
    }

    private float ItemPpu => _s.Scale * RoamScale * _window.Dpi / 96f;

    private ItemWindow? ItemFor(Need n) => _items.FirstOrDefault(w => CareItem.NeedOf(w.Item.Kind) == n && n != Need.Love);

    public bool HasItem(ItemKind k) => _items.Any(w => w.Item.Kind == k);

    // ======================================================================================
    // Placing, refilling and removing
    // ======================================================================================

    /// <summary>Puts a bowl or the litter box on the taskbar near the cat; the user drags it anywhere.</summary>
    public void PlaceItem(ItemKind kind)
    {
        if (HasItem(kind)) return;
        var b = _window.Bounds();
        RECT work;
        SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
        float ppu = ItemPpu;
        float x = Math.Clamp((b.Left + b.Right) / 2f - (140f + 140f * ((int)kind % 3)) * ppu * 1.4f - ((int)kind / 3) * 70f * ppu,
                             work.Left + 80f * ppu, work.Right - 80f * ppu);
        var item = new CareItem { Kind = kind, X = x, Y = work.Top + 40f };
        _s.Items.Add(item);
        var w = new ItemWindow(item, this) { FallSpeed = 0f };
        // A new toy is tried out right away.
        if (CareItem.IsToy(kind)) _needs[CareItem.NeedOf(kind)] = 1f;
        _items.Add(w);
        RenderItem(w);
        _window.SetTopMost(_s.TopMost);
        SaveCare();
    }

    public void RemoveItem(ItemKind kind)
    {
        var w = _items.FirstOrDefault(i => i.Item.Kind == kind);
        if (w is null) return;
        if (_errandItem == w) CancelErrand();
        _items.Remove(w);
        _s.Items.Remove(w.Item);
        w.Dispose();
        SaveCare();
    }

    public void RefillItem(ItemKind kind)
    {
        var w = _items.FirstOrDefault(i => i.Item.Kind == kind);
        if (w is null) return;
        w.Item.Level = 1f;
        w.Item.Pee = w.Item.Poop = 0;
        RenderItem(w);
        SaveCare();
    }

    /// <summary>Clicking a bowl refills it; clicking a toy invites the cat to come and use it.</summary>
    public void ItemClicked(ItemWindow w)
    {
        if (!CareItem.IsToy(w.Item.Kind))
        {
            RefillItem(w.Item.Kind);
            return;
        }
        _needs[CareItem.NeedOf(w.Item.Kind)] = 1f;
        if (w.Item.Kind == ItemKind.Rope) _ropeWiggle = 0.8f;
        _fullRate = true;
    }

    public void ItemHover(ItemWindow w, bool hover) => RenderItem(w, hover);

    public void ItemDropped(ItemWindow w)
    {
        var r = w.Bounds();
        float ppu = ItemPpu;
        var anchor = CareArt.AnchorOf(w.Item.Kind);
        w.Item.X = r.Left + anchor.X * ppu;
        w.Item.Y = r.Top + anchor.Y * ppu;
        w.Owner = 0;
        w.FallSpeed = 0f;
        _lastCareScan = double.NegativeInfinity;
        _fullRate = true;
    }

    public void ItemMenu(ItemWindow w, int x, int y)
    {
        nint menu = CreatePopupMenu();
        uint rtl = Strings.Rtl ? MFT_RIGHTORDER | MFT_RIGHTJUSTIFY : 0;
        if (!CareItem.IsToy(w.Item.Kind))
            AppendMenuW(menu, rtl | MF_STRING, IdItemRefill, Strings.T(w.Item.Kind == ItemKind.Litter ? "cleanLitter" : "refill"));
        AppendMenuW(menu, rtl | MF_STRING, IdItemRemove, Strings.T("removeItem"));
        SetForegroundWindow(_window.Handle);
        int cmd = TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | (Strings.Rtl ? TPM_LAYOUTRTL : 0), x, y, 0, _window.Handle, 0);
        DestroyMenu(menu);
        if (cmd == IdItemRefill) RefillItem(w.Item.Kind);
        else if (cmd == IdItemRemove) RemoveItem(w.Item.Kind);
        _settingsWindow?.Refresh();
    }

    private void RenderItems()
    {
        foreach (var w in _items) RenderItem(w);
    }

    /// <param name="shake">Seconds into being pawed at: the bowl rocks and rattles.</param>
    private void RenderItem(ItemWindow w, bool hover = false, float play = 0f, float shake = 0f)
    {
        float ppu = ItemPpu;
        var size = CareArt.SizeOf(w.Item.Kind);
        int pw = (int)MathF.Ceiling(size.X * ppu), ph = (int)MathF.Ceiling(size.Y * ppu);
        var rock = Matrix3x2.Identity;
        if (shake > 0f)
        {
            // Each time the paw comes down the bowl tips and slides a little.
            float u = shake * 1.7f % 1f;
            float hit = u > 0.85f ? MathF.Sin(MathF.PI * (u - 0.85f) / 0.15f) : 0f;
            rock = Matrix3x2.CreateRotation(-_approachSide * 0.09f * hit + 0.02f * MathF.Sin(shake * 30f) * hit)
                 * Matrix3x2.CreateTranslation(_approachSide * 2.5f * hit, 0f);
        }
        var world = rock * Matrix3x2.CreateTranslation(CareArt.AnchorOf(w.Item.Kind)) * Matrix3x2.CreateScale(ppu);
        var it = w.Item;
        var px = _gpu.RenderToPixels(pw, ph, _ => _careArt.DrawItem(it.Kind, it.Level, world, hover, play, it.Pee, it.Poop), out int stride);
        var (x, y) = ItemTopLeft(w);
        w.Show(px, stride, pw, ph, x, y);
    }

    private (int x, int y) ItemTopLeft(ItemWindow w)
    {
        float ppu = ItemPpu;
        var anchor = CareArt.AnchorOf(w.Item.Kind);
        return ((int)MathF.Round(w.Item.X - anchor.X * ppu), (int)MathF.Round(w.Item.Y - anchor.Y * ppu));
    }

    private void SaveCare()
    {
        for (int i = 0; i < CatNeeds.Count; i++) _s.NeedLevels[i] = _needs[(Need)i];
        SaveSettings();
        _settingsWindow?.Refresh();
    }

    // ======================================================================================
    // Per frame
    // ======================================================================================

    private void ScanForCare()
    {
        float ppu = ItemPpu;
        _ledgeCache = LedgeScanner.Scan(_window.Handle, RoamRig.Room * ppu, (2f * RoamRig.EdgeMargin + 20f) * ppu);
    }

    /// <summary>Bowls stand on the window or taskbar below them, ride along when that window moves, and fall when it goes.</summary>
    private void UpdateItems(float dt, double now)
    {
        if (_items.Count == 0) return;
        if (!_roaming && now - _lastCareScan > 0.5)
        {
            _lastCareScan = now;
            ScanForCare();
        }
        float ppu = ItemPpu;
        foreach (var w in _items)
        {
            if (w.Dragging) continue;
            var it = w.Item;
            bool moved = false;
            if (w.Owner != 0)
            {
                if (LedgeScanner.TryBounds(w.Owner, out var box))
                {
                    float dx = box.Left - w.OwnerBox.Left, dy = box.Top - w.OwnerBox.Top;
                    if (dx != 0 || dy != 0)
                    {
                        it.X += dx;
                        it.Y += dy;
                        w.OwnerBox = box;
                        moved = true;
                    }
                }
                else
                {
                    w.Owner = 0;
                }
            }

            Ledge? support = null;
            foreach (var l in _ledgeCache)
                if (MathF.Abs(l.Y - it.Y) <= 2.5f && l.Covers(it.X)) { support = l; break; }
            if (support is { } s)
            {
                if (w.FallSpeed > 0f) { w.FallSpeed = 0f; SaveCare(); }
                it.Y = s.Y;
                if (s.Owner != w.Owner)
                {
                    w.Owner = s.Owner;
                    if (s.Owner != 0 && LedgeScanner.TryBounds(s.Owner, out var box)) w.OwnerBox = box;
                }
            }
            else if (_ledgeCache.Count > 0)
            {
                // Falling: land on the first surface crossed.
                float prev = it.Y;
                w.FallSpeed += 2600f * ppu * dt;
                it.Y += w.FallSpeed * dt;
                Ledge? hit = null;
                foreach (var l in _ledgeCache)
                    if (l.Y >= prev - 1f && l.Y <= it.Y && l.Covers(it.X) && (hit is null || l.Y < hit.Value.Y)) hit = l;
                float floor = _ledgeCache.Where(l => l.IsFloor).Select(l => l.Y).DefaultIfEmpty(it.Y).Max();
                if (hit is { } h) it.Y = h.Y;
                else if (it.Y > floor) it.Y = floor;
                moved = true;
                _fullRate = true;
            }
            if (moved)
            {
                var (x, y) = ItemTopLeft(w);
                w.MoveTo(x, y);
            }
        }
    }

    /// <summary>Needs grow; a pressing one sends the cat off on an errand, or makes it ask.</summary>
    private void UpdateCare(float dt, double now)
    {
        UpdateItems(dt, now);
        UpdateRopeWiggle(dt);
        _needs.Update(dt, Petted || _mood.IsPurring, _s.NeedsPace);
        if (now - _lastNeedsSave > 60) { _lastNeedsSave = now; SaveCare(); }

        if (!_s.Needs)
        {
            if (_errand is not null || _goingHome) CancelErrand();
            _wish = null;
        }
        else if (_errand is null && !_goingHome && !_mood.IsAsleep && !_window.IsInteracting)
        {
            var need = _needs.MostPressing(n => ItemFor(n) is { Item.Usable: true });
            if (need is { } n) StartErrand(n);
            else if (now >= _nextDemand && (Complaint(Need.Food) ?? Complaint(Need.Water)) is { } bowl)
            {
                // An empty bowl: go and paw at it, rattling it, and meow.
                _nextDemand = now + 75;
                StartErrand(bowl, RoamAct.Demand);
            }
            else if (now >= _nextAngry && Complaint(Need.Litter) is { } box)
            {
                // A dirty litter box: go over, glare at it and growl.
                _nextAngry = now + 90;
                StartErrand(box, RoamAct.Angry);
            }
            else if (_mood.Excitement < 0.3f && _items.Any(w => CareItem.IsToy(w.Item.Kind)) && Random.Shared.NextDouble() < dt / 200.0)
            {
                // Now and then, just because: a game with the rope or a go at the post.
                var toys = _items.Where(w => CareItem.IsToy(w.Item.Kind)).ToList();
                StartErrand(CareItem.NeedOf(toys[Random.Shared.Next(toys.Count)].Item.Kind));
            }
        }

        // Ask for what it can't get by itself: an empty bowl, a dirty box, a missing one, or love.
        Need? wish = null;
        if (_s.Needs && !_mood.IsAsleep)
        {
            for (int i = 0; i < 3 && wish is null; i++)
            {
                var n = (Need)i;
                if (_needs.IsPressing(n) && _errand != n && ItemFor(n) is not { Item.Usable: true }) wish = n;
            }
            if (wish is null && _needs.IsPressing(Need.Love) && !Petted) wish = Need.Love;
        }
        _wish = wish ?? (_wishAlpha > 0.02f ? _wish : null);
        _wishAlpha = Math.Clamp(_wishAlpha + (wish is null ? -3f : 3f) * dt, 0f, 1f);
        if (wish is not null && now >= _nextAsk)
        {
            _nextAsk = now + 40;
            _sound.Meow();
        }
        if (_wishAlpha > 0f && _wishAlpha < 1f) _fullRate = true;

        if (_errand is not null || _goingHome)
        {
            _errandTime += dt;
            if (_errandTime > ErrandTimeout) CancelErrand();
        }
        UpdateGrains(dt);
    }

    /// <summary>A pressing need whose item is there but empty or dirty.</summary>
    private Need? Complaint(Need n) => _needs.IsPressing(n) && ItemFor(n) is { Item.Usable: false } ? n : null;

    private void UpdateGrains(float dt)
    {
        _stink = MathF.Max(0f, _stink - dt * 0.25f);
        if (_grains.Count == 0) return;
        for (int i = _grains.Count - 1; i >= 0; i--)
        {
            var g = _grains[i];
            g = g with { Velocity = g.Velocity + new Vector2(0f, 420f * dt), Age = g.Age + dt };
            g = g with { At = g.At + g.Velocity * dt };
            if (g.Age > 0.9f || g.At.Y > 0f) _grains.RemoveAt(i);
            else _grains[i] = g;
        }
        _fullRate = true;
    }

    private void StartErrand(Need n, RoamAct special = RoamAct.None)
    {
        var w = ItemFor(n);
        if (w is null) return;
        _special = special;
        if (!_roaming)
        {
            _visiting = true;
            EnterRoam();
            _deskFeet = _roam.Feet;
        }
        _errand = n;
        _errandItem = w;
        _errandTime = 0f;
        _act = RoamAct.None;
        _approachSide = w.Item.X >= _roam.Feet.X ? 1f : -1f;
    }

    private void CancelErrand()
    {
        ShowRope();
        _errand = null;
        _errandItem = null;
        _act = RoamAct.None;
        _special = RoamAct.None;
        _errandTime = 0f;
        if (_visiting)
        {
            _goingHome = false;
            _visiting = false;
            if (!_s.Roam) ExitRoam();
        }
    }

    /// <summary>Where the cat stands for its errand: beside a bowl with its head over it, or in the litter box.</summary>
    private Vector2? ErrandSpot()
    {
        if (_goingHome) return _deskFeet;
        if (_errandItem is not { } w) return null;
        var it = w.Item;
        float ppu = ItemPpu;
        // Beside a bowl with its head over it, in the litter box (or glaring at it from beside), next to
        // the rope, or up against the post.
        float off = it.Kind switch
        {
            ItemKind.Litter => _special == RoamAct.Angry ? 95f : 0f, ItemKind.Rope => 85f, ItemKind.Scratcher => 52f,
            _ => _special == RoamAct.Demand ? 70f : 72f,
        };
        return new Vector2(it.X - _approachSide * off * ppu, it.Y);
    }

    /// <summary>Called by the roaming frame: steer to the errand, act there, then go home.</summary>
    private void ErrandSenses(ref RoamSenses s, float dt)
    {
        var spot = ErrandSpot();
        if (spot is not { } at) return;
        s.Goal = at;
        s.GoalNear = 5f;
        s.Follow = false;
        s.Asleep = false;
        s.Sleepy = false;

        if (_goingHome)
        {
            // Back at the desk: sit down facing you in its place, then the desk takes over.
            bool there = _roam.IsGrounded && _roam.State == RoamState.Sit && MathF.Abs(_roam.Feet.X - at.X) < 10f * _window.PixelsPerUnit;
            s.FaceViewer |= there;
            if (there && _roam.Pose.Front > 0.97f)
            {
                _goingHome = false;
                _visiting = false;
                _errandTime = 0f;
                if (!_s.Roam) ExitRoam();
            }
            return;
        }

        var w = _errandItem!;
        if (_special == RoamAct.None ? !w.Item.Usable && _act == RoamAct.None : w.Item.Usable)
        {
            // Emptied before the cat got there (give up and ask instead), or filled while it went to complain.
            CancelErrand();
            return;
        }
        if (_act == RoamAct.None && _roam.IsAt(at, 10f))
        {
            _act = _special != RoamAct.None ? _special : w.Item.Kind switch
            {
                ItemKind.Food => RoamAct.Eat, ItemKind.Water => RoamAct.Drink, ItemKind.Rope => RoamAct.Play,
                ItemKind.Scratcher => RoamAct.Scratch, _ => RoamAct.Litter,
            };
            // Number two takes longer than a wee.
            _poop = _act == RoamAct.Litter && Random.Shared.NextDouble() < 0.4;
            _actLeft = _act switch
            {
                RoamAct.Litter => _poop ? 9.5f : 6f, RoamAct.Play => 11f, RoamAct.Scratch => 5f,
                RoamAct.Demand => 6.5f, RoamAct.Angry => 5f, _ => 7f,
            };
            _actStart = (float)_clock.Elapsed.TotalSeconds;
            _actTime = 0f;
            _actCue = 0;
            if (_act == RoamAct.Angry) _sound.Play("angry");
            if (_act == RoamAct.Play) _sound.Play("play");
        }
        if (_act != RoamAct.None)
        {
            s.Act = _act;
            s.FaceX = w.Item.X;
            _actLeft -= dt;
            _actTime += dt;
            switch (_act)
            {
                case RoamAct.Play:
                    // First it bats at the rope sitting up, then pounces on it, rolls onto its back
                    // and wrestles it with all four paws.
                    bool lie = _actTime > 3.5f && _actLeft > 0.8f;
                    s.PlayLie = lie;
                    if (lie && !_ropeHidden && _roam.Pose.Roll > 0.35f)
                    {
                        w.SetVisible(false);
                        _ropeHidden = true;
                        _sound.Play("play");
                    }
                    else if (!lie && _ropeHidden && _roam.Pose.Roll < 0.45f) ShowRope();
                    if (!_ropeHidden && !lie) RenderItem(w, play: _actTime + 0.01f);
                    break;
                case RoamAct.Demand:
                    RenderItem(w, shake: _actTime + 0.01f);
                    if (_actCue == 0 && _actTime > 0.5f || _actCue == 1 && _actTime > 3.6f)
                    {
                        _actCue++;
                        _sound.Meow();
                    }
                    break;
                case RoamAct.Angry:
                    if (_actCue == 0 && _actTime > 3f)
                    {
                        _actCue++;
                        _sound.Play("angry");
                    }
                    break;
                case RoamAct.Litter:
                    s.Strain = _poop && !Digging;
                    if (Digging)
                    {
                        // Covering it up: litter flies from under the scraping paws.
                        if (_poop) _stink = MathF.Max(_stink, 1f);
                        if (Random.Shared.NextDouble() < dt * 22)
                        {
                            float side = Random.Shared.NextDouble() < 0.5 ? -1f : 1f;
                            _grains.Add(new Grain(new Vector2(side * (14f + 14f * Random.Shared.NextSingle()), -30f),
                                                  new Vector2(side * (40f + 60f * Random.Shared.NextSingle()), -120f - 90f * Random.Shared.NextSingle()), 0f));
                        }
                    }
                    break;
            }
            if (_actLeft <= 0f)
            {
                var item = w.Item;
                ShowRope();
                if (_act is RoamAct.Demand or RoamAct.Angry)
                {
                    RenderItem(w);
                }
                else
                {
                    float cost = _act == RoamAct.Litter ? (_poop ? 0.42f : 0.25f) : CareItem.UseCost(item.Kind);
                    item.Level = MathF.Max(0f, item.Level - cost);
                    if (_act == RoamAct.Litter)
                    {
                        if (_poop) item.Poop++;
                        else item.Pee++;
                    }
                    RenderItem(w);
                    _needs.Satisfy(CareItem.NeedOf(item.Kind));
                    // A good wash after a meal or a drink.
                    if (item.Kind is ItemKind.Food or ItemKind.Water) _mood.Groom();
                }
                _act = RoamAct.None;
                _special = RoamAct.None;
                _errand = null;
                _errandItem = null;
                _errandTime = 0f;
                if (_visiting) _goingHome = true;
                SaveCare();
            }
        }
    }

    /// <summary>The last part of a visit to the litter box: scraping litter over it.</summary>
    private bool Digging => _act == RoamAct.Litter && _actLeft < (_poop ? 3f : 2.2f);

    /// <summary>Puts the rope back on the ground where the cat let go of it after wrestling it.</summary>
    private void ShowRope()
    {
        if (!_ropeHidden) return;
        _ropeHidden = false;
        if (_items.FirstOrDefault(i => i.Item.Kind == ItemKind.Rope) is not { } rope) return;
        var (front, hind) = HeldRope(_roam.Pose);
        float ppu = _window.PixelsPerUnit;
        rope.Item.X = _roam.Feet.X + (front.X + hind.X) / 2f * ppu;
        rope.Item.Y = _roam.Feet.Y;
        RenderItem(rope);
        rope.SetVisible(true);
        SaveCare();
    }

    /// <summary>Where the paws hold the rope while the cat plays on its back (cat units, feet at the origin).</summary>
    private (Vector2 front, Vector2 hind) HeldRope(in RoamPose rp)
    {
        var f = RoamFigure.Side(rp, _scene.Cat.Look.BodyWidth);
        float sx = (rp.Face >= 0f ? 1f : -1f) * RoamFigure.SideScale, sy = RoamFigure.SideScale;
        return (new Vector2(f.FrontNear.Paw.X * sx, f.FrontNear.Paw.Y * sy), new Vector2(f.HindNear.Paw.X * sx, f.HindNear.Paw.Y * sy));
    }

    /// <summary>What goes with an act in the cat's own window: the rope in its paws, the front of the bowl over its muzzle.</summary>
    private void DrawActProps(in RoamPose rp, float ppu, float time, Matrix3x2 world)
    {
        if (_ropeHidden)
        {
            var (front, hind) = HeldRope(rp);
            _careArt.DrawRopeHeld(front, hind, time, world);
        }
        if (_act is RoamAct.Eat or RoamAct.Drink && _errandItem is { } bowl && rp.Dip > 0.02f)
        {
            var at = new Vector2(bowl.Item.X - _roam.Feet.X, bowl.Item.Y - _roam.Feet.Y) / ppu;
            _careArt.DrawBowlFront(bowl.Item.Kind, Matrix3x2.CreateTranslation(at) * world);
        }
    }

    /// <summary>Face and mouth while eating (chewing), drinking (lapping), in the litter box, playing or complaining.</summary>
    private Core.Behavior.ActivityOutput ActMood(Core.Behavior.ActivityOutput o, float t)
    {
        // Only once the head is down in the bowl does the chewing or lapping start.
        float down = Math.Clamp((_roam.Pose.Dip - 0.7f) / 0.3f, 0f, 1f);
        return _act switch
        {
            RoamAct.Eat => o with
            {
                MouthOpen = down * (0.1f + 0.16f * MathF.Max(0f, MathF.Sin(t * 8f))), LidFloor = MathF.Max(o.LidFloor, 0.5f),
                TiltBias = 0.06f * MathF.Sin(t * 2.6f), Paw = null,
            },
            RoamAct.Drink => o with
            {
                Tongue = down * (0.35f + 0.65f * MathF.Max(0f, MathF.Sin(t * 22f))), MouthOpen = 0.18f * down,
                LidFloor = MathF.Max(o.LidFloor, 0.6f), Paw = null,
            },
            RoamAct.Litter => LitterMood(o, t),
            RoamAct.Scratch => o with { LidFloor = MathF.Max(o.LidFloor, 0.45f), Happy = 0.3f, TailSway = 1.4f, Paw = null },
            RoamAct.Play => _roam.Pose.Roll > 0.3f
                ? o with { DilationBoost = 1f, EarPerk = 0.6f, EarBack = 0.3f, MouthOpen = 0.2f, TailSway = 2.6f, TailSpeed = 4f, Paw = null }
                : PlayMood(o, t),
            RoamAct.Demand => o with
            {
                EarPerk = 0.8f, DilationBoost = 0.5f, Gaze = new Vector2(_approachSide * 70f, 90f),
                MouthOpen = _actTime is > 0.5f and < 1.3f or > 3.6f and < 4.4f ? 0.5f : 0f, Paw = null,
            },
            RoamAct.Angry => o with
            {
                EarBack = 1f, EarPerk = 0f, LidFloor = 0.4f, LidDirect = false, Happy = 0f, DilationBoost = 0.6f,
                TailSway = 3.2f, TailSpeed = 5f, TailPuff = 0.3f, TailBase = MathF.Min(o.TailBase, 0f),
                MouthOpen = _actTime < 1.2f || _actTime is > 3f and < 4f ? 0.35f : 0f, Gaze = new Vector2(_approachSide * 70f, 80f), Paw = null,
            },
            _ => o,
        };
    }

    /// <summary>
    /// In the litter box: a wee is quick and calm; number two is a long strain with the tail straight
    /// up and eyes squeezed nearly shut. Then the paws scrape litter over it.
    /// </summary>
    private Core.Behavior.ActivityOutput LitterMood(Core.Behavior.ActivityOutput o, float t)
    {
        if (Digging)
        {
            bool left = t * 3.2f % 1f < 0.5f;
            float u = t * 6.4f % 1f;
            var hand = left ? Core.Desk.Hand.Left : Core.Desk.Hand.Right;
            float side = left ? 1f : -1f;
            var target = new Vector2(side * (12f + 12f * u), 112f + 26f * u);
            return o with
            {
                Paw = new Core.Behavior.PawRequest(hand, target, 0.6f, InFront: false),
                LidFloor = 0.3f, EarBack = 0.1f, Gaze = new Vector2(0f, 120f), TailBase = 0.1f, TailSway = 1.6f,
            };
        }
        if (_poop)
            return o with
            {
                LidFloor = 0.8f, EarBack = 0.45f, HeadDroop = 5f, TailBase = -0.95f, TailCurl = 0.05f, TailSway = 0.25f,
                Gaze = new Vector2(0f, 40f), Paw = null,
            };
        return o with { LidFloor = MathF.Max(o.LidFloor, 0.35f), EarBack = 0.2f, TailBase = -0.3f, Paw = null };
    }

    /// <summary>Batting at the rope: eyes wide, ears up, one paw after the other swiping down beside it.</summary>
    private Core.Behavior.ActivityOutput PlayMood(Core.Behavior.ActivityOutput o, float t)
    {
        float side = _approachSide;                                // the rope is on this side of the cat
        var hand = side > 0f ? Core.Desk.Hand.Left : Core.Desk.Hand.Right;
        float swipe = MathF.Sin(t * 7f);
        var target = new Vector2(side * (62f + 8f * swipe), 146f - 46f * MathF.Max(0f, swipe));
        return o with
        {
            Paw = new Core.Behavior.PawRequest(hand, target, 0.8f, InFront: true),
            DilationBoost = 1f, EarPerk = 1f, TailSway = 2.5f, TailSpeed = 3.5f, Gaze = new Vector2(side * 60f, 120f),
        };
    }

    /// <summary>The rope gives a little jump when clicked, as an invitation to play.</summary>
    private void UpdateRopeWiggle(float dt)
    {
        if (_ropeWiggle <= 0f) return;
        _ropeWiggle -= dt;
        if (_items.FirstOrDefault(i => i.Item.Kind == ItemKind.Rope) is { } rope)
            RenderItem(rope, play: _ropeWiggle > 0f ? 0.8f - _ropeWiggle + 0.01f : 0f);
        _fullRate = true;
    }

    /// <summary>The thought bubble near the head, in the frame's own units.</summary>
    private void DrawWish(Vector2 head, float side, Matrix3x2 world)
    {
        if (_wish is not { } w || _wishAlpha <= 0.01f) return;
        _careArt.DrawWish(w, head + new Vector2(side * 62f, -64f), _wishAlpha, world);
    }

    private void DisposeCare()
    {
        SaveCare();
        foreach (var w in _items) w.Dispose();
        _items.Clear();
        _deskGhost?.Dispose();
        _careArt?.Dispose();
    }
}
