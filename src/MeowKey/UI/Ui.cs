using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using DRect = System.Drawing.RectangleF;

namespace MeowKey.UI;

/// <summary>
/// Tiny immediate-mode UI on Direct2D/DirectWrite. Layout is written left-to-right in DIPs;
/// in right-to-left mode every rectangle is mirrored inside the current region.
/// </summary>
internal sealed class Ui : IDisposable
{
    // Palette: warm, soft, readable.
    public static readonly RgbaColor Bg = RgbaColor.FromHex("#FFF7EF");
    public static readonly RgbaColor Panel = RgbaColor.FromHex("#FFFFFF");
    public static readonly RgbaColor Accent = RgbaColor.FromHex("#FF8A5B");
    public static readonly RgbaColor AccentSoft = RgbaColor.FromHex("#FFE3D6");
    public static readonly RgbaColor Text = RgbaColor.FromHex("#3B2A24");
    public static readonly RgbaColor Muted = RgbaColor.FromHex("#8A7A72");
    public static readonly RgbaColor Border = RgbaColor.FromHex("#EADFD6");
    public static readonly RgbaColor Hover = RgbaColor.FromHex("#FFF0E6");

    private readonly ID2D1DeviceContext _ctx;
    private readonly IDWriteFactory _dw;
    private readonly ID2D1SolidColorBrush _brush;
    private readonly Dictionary<(float, bool, int), IDWriteTextFormat> _formats = new();
    private ID2D1LinearGradientBrush? _hueBrush;

    // Input state (fed by the window procedure).
    public Vector2 Mouse;
    public bool Down, Pressed, Released;
    public float Wheel;
    public readonly List<char> Typed = new();
    public readonly List<(uint vk, bool ctrl, bool alt, bool shift)> Keys = new();

    public string? Active;      // widget being dragged / focused
    public string? Focus;       // text field / hotkey field with keyboard focus
    public bool Rtl;
    public float RegionX, RegionW;   // mirroring region
    public Vector2 Offset;           // scroll offset applied to hit tests and drawing

    public Ui(ID2D1DeviceContext ctx)
    {
        _ctx = ctx;
        _dw = DWrite.DWriteCreateFactory<IDWriteFactory>();
        _brush = ctx.CreateSolidColorBrush(new Color4(0, 0, 0, 1));
    }

    /// <summary>Clears per-frame input; call after drawing every frame.</summary>
    public void EndFrame()
    {
        Pressed = false;
        Released = false;
        Wheel = 0;
        Typed.Clear();
        Keys.Clear();
        if (!Down && Active is not null && !(Focus == Active)) Active = null;
    }

    public ID2D1SolidColorBrush B(RgbaColor c, float alpha = 1f)
    {
        _brush.Color = new Color4(c.R, c.G, c.B, c.A * alpha);
        return _brush;
    }

    /// <summary>Mirrors a layout rect for right-to-left, and applies scroll.</summary>
    public RectF R(float x, float y, float w, float h)
    {
        float rx = Rtl ? RegionX + (RegionX + RegionW) - (x + w) : x;
        return new RectF(rx + Offset.X, y + Offset.Y, w, h);
    }

    public bool Hovered(RectF r) => r.Contains(Mouse);

    private static DRect D(RectF r) => new(r.X, r.Y, r.W, r.H);

    public void Fill(RectF r, RgbaColor c, float radius = 8f, float alpha = 1f) =>
        _ctx.FillRoundedRectangle(new RoundedRectangle(D(r), radius, radius), B(c, alpha));

    public void Stroke(RectF r, RgbaColor c, float radius = 8f, float width = 1.2f) =>
        _ctx.DrawRoundedRectangle(new RoundedRectangle(D(r), radius, radius), B(c), width);

    private IDWriteTextFormat Format(float size, bool bold, TextAlignment align)
    {
        var key = (size, bold, (int)align + (Rtl ? 10 : 0));
        if (_formats.TryGetValue(key, out var f)) return f;
        f = _dw.CreateTextFormat("Segoe UI", null, bold ? FontWeight.SemiBold : FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, size, Rtl ? "fa-ir" : "en-us");
        f.ReadingDirection = Rtl ? ReadingDirection.RightToLeft : ReadingDirection.LeftToRight;
        f.TextAlignment = align;
        f.ParagraphAlignment = ParagraphAlignment.Center;
        f.WordWrapping = WordWrapping.Wrap;
        _formats[key] = f;
        return f;
    }

    public void Label(RectF r, string text, float size = 13f, RgbaColor? color = null, bool bold = false, TextAlignment align = TextAlignment.Leading) =>
        _ctx.DrawText(text, Format(size, bold, align), new Rect(r.X, r.Y, r.W, r.H), B(color ?? Text));

    public bool Button(string id, RectF r, string text, bool selected = false, bool primary = false)
    {
        bool hover = Hovered(r);
        if (hover && Pressed) Active = id;
        bool clicked = hover && Released && Active == id;
        var bg = primary ? Accent : selected ? AccentSoft : hover ? Hover : Panel;
        Fill(r, bg, 9f);
        Stroke(r, selected || primary ? Accent : Border, 9f, selected ? 1.8f : 1.2f);
        Label(r, text, 13f, primary ? new RgbaColor(1, 1, 1) : Text, selected || primary, TextAlignment.Center);
        return clicked;
    }

    /// <summary>A pill toggle with a label beside it.</summary>
    public bool Toggle(string id, float x, float y, float w, string label, ref bool value)
    {
        var row = R(x, y, w, 32);
        var pill = R(x + w - 48, y + 5, 44, 22);
        bool hover = Hovered(row);
        if (hover && Pressed) Active = id;
        bool changed = hover && Released && Active == id;
        if (changed) value = !value;
        Fill(pill, value ? Accent : Border, 11f);
        float knobX = (value ^ Rtl) ? pill.Right - 19 : pill.X + 3;
        _ctx.FillEllipse(new Ellipse(new Vector2(knobX + 8, pill.Y + 11), 8, 8), B(new RgbaColor(1, 1, 1)));
        Label(R(x, y, w - 56, 32), label);
        return changed;
    }

    public bool Slider(string id, float x, float y, float w, string label, ref float value, float min, float max, string valueText)
    {
        Label(R(x, y, w * 0.45f, 32), label);
        Label(R(x + w - 60, y, 60, 32), valueText, 12f, Muted, align: TextAlignment.Trailing);
        var track = R(x + w * 0.47f, y + 14, w * 0.53f - 68, 4);
        var hit = new RectF(track.X - 8, track.Y - 12, track.W + 16, 28);
        if (Hovered(hit) && Pressed) Active = id;
        bool changed = false;
        if (Active == id && Down)
        {
            float t = Math.Clamp((Mouse.X - track.X) / track.W, 0f, 1f);
            if (Rtl) t = 1f - t;
            float nv = min + (max - min) * t;
            if (MathF.Abs(nv - value) > 1e-4f) { value = nv; changed = true; }
        }
        float f = (value - min) / (max - min);
        Fill(track, Border, 2f);
        var filled = Rtl ? new RectF(track.Right - track.W * f, track.Y, track.W * f, 4) : new RectF(track.X, track.Y, track.W * f, 4);
        Fill(filled, Accent, 2f);
        float kx = Rtl ? track.Right - track.W * f : track.X + track.W * f;
        _ctx.FillEllipse(new Ellipse(new Vector2(kx, track.Y + 2), 8, 8), B(new RgbaColor(1, 1, 1)));
        _ctx.DrawEllipse(new Ellipse(new Vector2(kx, track.Y + 2), 8, 8), B(Active == id ? Accent : Muted), 1.6f);
        return changed;
    }

    public bool Swatch(string id, RectF r, RgbaColor c, bool selected)
    {
        bool hover = Hovered(r);
        if (hover && Pressed) Active = id;
        bool clicked = hover && Released && Active == id;
        _ctx.FillEllipse(new Ellipse(r.Center, r.W / 2, r.H / 2), B(c));
        _ctx.DrawEllipse(new Ellipse(r.Center, r.W / 2, r.H / 2), B(selected ? Accent : Border), selected ? 3f : 1.2f);
        return clicked;
    }

    /// <summary>A selectable tile; <paramref name="draw"/> paints its content.</summary>
    public bool Card(string id, RectF r, string label, bool selected, Action<RectF>? draw = null)
    {
        bool hover = Hovered(r);
        if (hover && Pressed) Active = id;
        bool clicked = hover && Released && Active == id;
        Fill(r, selected ? AccentSoft : hover ? Hover : Panel, 12f);
        Stroke(r, selected ? Accent : Border, 12f, selected ? 2f : 1.2f);
        draw?.Invoke(new RectF(r.X + 6, r.Y + 6, r.W - 12, r.H - 30));
        Label(new RectF(r.X + 4, r.Bottom - 26, r.W - 8, 22), label, 12f, Text, selected, TextAlignment.Center);
        return clicked;
    }

    public bool TextField(string id, RectF r, ref string text, int maxLen = 40)
    {
        bool hover = Hovered(r);
        if (hover && Pressed) { Active = id; Focus = id; }
        else if (Pressed && !hover && Focus == id) Focus = null;
        bool changed = false;
        if (Focus == id)
        {
            foreach (var ch in Typed)
            {
                if (ch == '\b') { if (text.Length > 0) { text = text[..^1]; changed = true; } }
                else if (!char.IsControl(ch) && text.Length < maxLen) { text += ch; changed = true; }
            }
        }
        Fill(r, Panel, 8f);
        Stroke(r, Focus == id ? Accent : Border, 8f, Focus == id ? 1.8f : 1.2f);
        var inner = new RectF(r.X + 10, r.Y, r.W - 20, r.H);
        string shown = text + (Focus == id && Environment.TickCount64 / 500 % 2 == 0 ? "|" : "");
        Label(inner, shown, 13f);
        return changed;
    }

    /// <summary>Click, then press a key combination to record it.</summary>
    public bool HotkeyField(string id, RectF r, ref string hotkey, string waitingText)
    {
        bool hover = Hovered(r);
        if (hover && Pressed) { Active = id; Focus = id; }
        else if (Pressed && !hover && Focus == id) Focus = null;
        bool changed = false;
        if (Focus == id)
        {
            foreach (var (vk, ctrl, alt, shift) in Keys)
            {
                if (vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C) continue; // modifiers alone
                if (vk == 0x1B) { Focus = null; break; }               // Esc cancels
                uint mods = (ctrl ? Core.Settings.Hotkey.Control : 0) | (alt ? Core.Settings.Hotkey.Alt : 0) | (shift ? Core.Settings.Hotkey.Shift : 0);
                var name = Core.Settings.Hotkey.KeyName(vk);
                if (mods == 0 || name.Length == 0) continue;
                hotkey = new Core.Settings.Hotkey(mods, vk).ToString();
                changed = true;
                Focus = null;
                break;
            }
        }
        Fill(r, Focus == id ? AccentSoft : Panel, 8f);
        Stroke(r, Focus == id ? Accent : Border, 8f, Focus == id ? 1.8f : 1.2f);
        Label(r, Focus == id ? waitingText : hotkey, 13f, Text, Focus != id, TextAlignment.Center);
        return changed;
    }

    /// <summary>HSV picker: saturation/value square + hue bar. <paramref name="hsv"/> keeps hue stable for greys.</summary>
    public bool ColorPicker(string id, RectF r, ref Vector3 hsv)
    {
        var sq = new RectF(r.X, r.Y, r.W, r.H - 30);
        var bar = new RectF(r.X, r.Bottom - 20, r.W, 16);
        bool changed = false;
        if (Hovered(sq) && Pressed) Active = id + ".sv";
        if (Hovered(bar) && Pressed) Active = id + ".h";
        if (Down && Active == id + ".sv")
        {
            hsv.Y = Math.Clamp((Mouse.X - sq.X) / sq.W, 0, 1);
            hsv.Z = 1f - Math.Clamp((Mouse.Y - sq.Y) / sq.H, 0, 1);
            changed = true;
        }
        if (Down && Active == id + ".h")
        {
            hsv.X = Math.Clamp((Mouse.X - bar.X) / bar.W, 0, 0.999f);
            changed = true;
        }

        // Square: white → pure hue horizontally, transparent → black vertically.
        var hue = DeskRenderer.Hsv(hsv.X, 1, 1);
        using (var stops = _ctx.CreateGradientStopCollection([new GradientStop(0, new Color4(1, 1, 1, 1)), new GradientStop(1, new Color4(hue.R, hue.G, hue.B, 1))]))
        using (var g = _ctx.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(sq.X, 0), new Vector2(sq.Right, 0)), stops))
            _ctx.FillRoundedRectangle(new RoundedRectangle(D(sq), 6, 6), g);
        using (var stops = _ctx.CreateGradientStopCollection([new GradientStop(0, new Color4(0, 0, 0, 0)), new GradientStop(1, new Color4(0, 0, 0, 1))]))
        using (var g = _ctx.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, sq.Y), new Vector2(0, sq.Bottom)), stops))
            _ctx.FillRoundedRectangle(new RoundedRectangle(D(sq), 6, 6), g);
        var knob = new Vector2(sq.X + hsv.Y * sq.W, sq.Y + (1 - hsv.Z) * sq.H);
        _ctx.DrawEllipse(new Ellipse(knob, 6, 6), B(new RgbaColor(1, 1, 1)), 2.5f);
        _ctx.DrawEllipse(new Ellipse(knob, 7.5f, 7.5f), B(new RgbaColor(0, 0, 0, 0.4f)), 1f);

        if (_hueBrush is null)
        {
            var hs = new GradientStop[7];
            for (int i = 0; i < 7; i++)
            {
                var c = DeskRenderer.Hsv(i / 6f % 1f, 1, 1);
                hs[i] = new GradientStop(i / 6f, new Color4(c.R, c.G, c.B, 1));
            }
            using var stops = _ctx.CreateGradientStopCollection(hs);
            _hueBrush = _ctx.CreateLinearGradientBrush(new LinearGradientBrushProperties(Vector2.Zero, new Vector2(1, 0)), stops);
        }
        _hueBrush.StartPoint = new Vector2(bar.X, 0);
        _hueBrush.EndPoint = new Vector2(bar.Right, 0);
        _ctx.FillRoundedRectangle(new RoundedRectangle(D(bar), 8, 8), _hueBrush);
        var hk = new Vector2(bar.X + hsv.X * bar.W, bar.Y + bar.H / 2);
        _ctx.FillEllipse(new Ellipse(hk, 9, 9), B(new RgbaColor(1, 1, 1)));
        _ctx.DrawEllipse(new Ellipse(hk, 9, 9), B(Muted), 1.4f);
        return changed;
    }

    public static Vector3 ToHsv(RgbaColor c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B)), min = MathF.Min(c.R, MathF.Min(c.G, c.B));
        float d = max - min, h = 0;
        if (d > 1e-5f)
        {
            if (max == c.R) h = (c.G - c.B) / d % 6f;
            else if (max == c.G) h = (c.B - c.R) / d + 2f;
            else h = (c.R - c.G) / d + 4f;
            h /= 6f;
            if (h < 0) h += 1f;
        }
        return new Vector3(h, max <= 0 ? 0 : d / max, max);
    }

    public void PushClip(RectF r) => _ctx.PushAxisAlignedClip(new Rect(r.X, r.Y, r.W, r.H), AntialiasMode.Aliased);
    public void PopClip() => _ctx.PopAxisAlignedClip();

    public void Dispose()
    {
        foreach (var f in _formats.Values) f.Dispose();
        _formats.Clear();
        _hueBrush?.Dispose();
        _brush.Dispose();
        _dw.Dispose();
    }
}
