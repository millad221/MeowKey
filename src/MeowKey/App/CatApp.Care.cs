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
    private float _wishAlpha, _itemPpu;

    public CatNeeds Needs => _needs;
    public IReadOnlyList<ItemWindow> Items => _items;

    private void InitCare()
    {
        _careArt = new CareArt(_gpu);
        _gpu.DeviceRecreated += () => { _careArt.Dispose(); _careArt = new CareArt(_gpu); RenderItems(); };
        for (int i = 0; i < 4; i++) _needs[(Need)i] = _s.NeedLevels[i];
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
        float x = Math.Clamp((b.Left + b.Right) / 2f - (140f + 140f * (int)kind) * ppu * 1.4f, work.Left + 80f * ppu, work.Right - 80f * ppu);
        var item = new CareItem { Kind = kind, X = x, Y = work.Top + 40f };
        _s.Items.Add(item);
        var w = new ItemWindow(item, this) { FallSpeed = 0f };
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
        RenderItem(w);
        SaveCare();
    }

    public void ItemClicked(ItemWindow w) => RefillItem(w.Item.Kind);

    public void ItemHover(ItemWindow w, bool hover) => RenderItem(w, hover);

    public void ItemDropped(ItemWindow w)
    {
        var r = w.Bounds();
        float ppu = ItemPpu;
        w.Item.X = r.Left + CareArt.ItemAnchor.X * ppu;
        w.Item.Y = r.Top + CareArt.ItemAnchor.Y * ppu;
        w.Owner = 0;
        w.FallSpeed = 0f;
        _lastCareScan = double.NegativeInfinity;
        _fullRate = true;
    }

    public void ItemMenu(ItemWindow w, int x, int y)
    {
        nint menu = CreatePopupMenu();
        uint rtl = Strings.Rtl ? MFT_RIGHTORDER | MFT_RIGHTJUSTIFY : 0;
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

    private void RenderItem(ItemWindow w, bool hover = false)
    {
        float ppu = ItemPpu;
        int pw = (int)MathF.Ceiling(CareArt.ItemWidth * ppu), ph = (int)MathF.Ceiling(CareArt.ItemHeight * ppu);
        var world = Matrix3x2.CreateTranslation(CareArt.ItemAnchor) * Matrix3x2.CreateScale(ppu);
        var px = _gpu.RenderToPixels(pw, ph, _ => _careArt.DrawItem(w.Item.Kind, w.Item.Level, world, hover), out int stride);
        var (x, y) = ItemTopLeft(w);
        w.Show(px, stride, pw, ph, x, y);
    }

    private (int x, int y) ItemTopLeft(ItemWindow w)
    {
        float ppu = ItemPpu;
        return ((int)MathF.Round(w.Item.X - CareArt.ItemAnchor.X * ppu), (int)MathF.Round(w.Item.Y - CareArt.ItemAnchor.Y * ppu));
    }

    private void SaveCare()
    {
        for (int i = 0; i < 4; i++) _s.NeedLevels[i] = _needs[(Need)i];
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
    }

    private void StartErrand(Need n)
    {
        var w = ItemFor(n);
        if (w is null) return;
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
        _errand = null;
        _errandItem = null;
        _act = RoamAct.None;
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
        return it.Kind == ItemKind.Litter ? new Vector2(it.X, it.Y) : new Vector2(it.X - _approachSide * 50f * ppu, it.Y);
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
            s.FaceViewer = there;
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
        if (!w.Item.Usable && _act == RoamAct.None)
        {
            // Emptied before the cat got there: give up and ask instead.
            CancelErrand();
            return;
        }
        if (_act == RoamAct.None && _roam.IsAt(at, 10f))
        {
            _act = w.Item.Kind switch { ItemKind.Food => RoamAct.Eat, ItemKind.Water => RoamAct.Drink, _ => RoamAct.Litter };
            _actLeft = w.Item.Kind == ItemKind.Litter ? 5f : 6f;
        }
        if (_act != RoamAct.None)
        {
            s.Act = _act;
            s.FaceX = w.Item.X;
            _actLeft -= dt;
            if (_actLeft <= 0f)
            {
                var item = w.Item;
                item.Level = MathF.Max(0f, item.Level - CareItem.UseCost(item.Kind));
                RenderItem(w);
                _needs.Satisfy(CareItem.NeedOf(item.Kind));
                _act = RoamAct.None;
                _errand = null;
                _errandItem = null;
                _errandTime = 0f;
                if (_visiting) _goingHome = true;
                SaveCare();
            }
        }
    }

    /// <summary>Face and mouth while eating (chewing), drinking (lapping) or in the litter box.</summary>
    private Core.Behavior.ActivityOutput ActMood(Core.Behavior.ActivityOutput o, float t) => _act switch
    {
        RoamAct.Eat => o with { MouthOpen = 0.12f + 0.12f * MathF.Max(0f, MathF.Sin(t * 9f)), LidFloor = MathF.Max(o.LidFloor, 0.45f), Paw = null },
        RoamAct.Drink => o with { Tongue = 0.4f + 0.6f * MathF.Max(0f, MathF.Sin(t * 13f)), MouthOpen = 0.2f, LidFloor = MathF.Max(o.LidFloor, 0.55f), Paw = null },
        RoamAct.Litter => o with { LidFloor = MathF.Max(o.LidFloor, 0.3f), EarBack = 0.2f, Paw = null },
        _ => o,
    };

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
