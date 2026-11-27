using System.Numerics;

namespace MeowKey.Core.Desk;

public enum Hand : byte { Left, Right, Either }

/// <summary>
/// One key of the miniature keyboard, in the typist's (the cat's) frame: row 0 is farthest from
/// the cat, columns run from the cat's left. 1 unit = one letter key.
/// </summary>
public readonly record struct KeyDef(ushort Code, int Row, float Col, float Width, Hand Hand, string Label);

/// <summary>
/// Compact 4-row keyboard (big keys) keyed by PS/2 set-1 scancodes (extended keys = 0xE000 | code).
/// Keys that aren't on the mini keyboard (digits, F-keys, numpad, arrows…) alias to a nearby key on
/// the same side so the right paw still reacts.
/// </summary>
public static class KeyboardLayout
{
    public const int Rows = 4;
    public const float RowUnits = 12f;

    private static readonly Dictionary<ushort, KeyDef> Keys = new();
    private static readonly Dictionary<ushort, ushort> Aliases = new();
    private static readonly ushort[] LeftCodes;
    private static readonly ushort[] RightCodes;

    public static IReadOnlyCollection<KeyDef> All => Keys.Values;

    static KeyboardLayout()
    {
        const Hand L = Hand.Left, R = Hand.Right;
        var rows = new (ushort code, float w, Hand h, string label)[][]
        {
            [(0x01,1,L,"esc"),(0x10,1,L,"Q"),(0x11,1,L,"W"),(0x12,1,L,"E"),(0x13,1,L,"R"),(0x14,1,L,"T"),
             (0x15,1,R,"Y"),(0x16,1,R,"U"),(0x17,1,R,"I"),(0x18,1,R,"O"),(0x19,1,R,"P"),(0x0E,1,R,"⌫")],
            [(0x0F,1.25f,L,"tab"),(0x1E,1,L,"A"),(0x1F,1,L,"S"),(0x20,1,L,"D"),(0x21,1,L,"F"),(0x22,1,L,"G"),
             (0x23,1,R,"H"),(0x24,1,R,"J"),(0x25,1,R,"K"),(0x26,1,R,"L"),(0x1C,1.75f,R,"⏎")],
            [(0x2A,1.75f,L,"⇧"),(0x2C,1,L,"Z"),(0x2D,1,L,"X"),(0x2E,1,L,"C"),(0x2F,1,L,"V"),(0x30,1,L,"B"),
             (0x31,1,R,"N"),(0x32,1,R,"M"),(0x33,1,R,","),(0x34,1,R,"."),(0x36,1.25f,R,"⇧")],
            [(0x1D,1.5f,L,"ctrl"),(0x38,1.25f,L,"alt"),(0x39,6.5f,Hand.Either,""),(0xE038,1.25f,R,"alt"),(0xE01D,1.5f,R,"ctrl")],
        };
        for (int r = 0; r < rows.Length; r++)
        {
            float col = 0;
            foreach (var (code, w, h, label) in rows[r])
            {
                Keys[code] = new KeyDef(code, r, col, w, h, label);
                col += w;
            }
        }

        void Alias(ushort from, ushort to) => Aliases[from] = to;
        Alias(0x29, 0x01);                                              // ` → esc
        ushort[] digits = [0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B];
        ushort[] fkeys = [0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44];
        ushort[] topRow = [0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19];
        for (int i = 0; i < 10; i++) { Alias(digits[i], topRow[i]); Alias(fkeys[i], topRow[i]); } // 1..0, F1..F10 → Q..P
        Alias(0x0C, 0x0E); Alias(0x0D, 0x0E); Alias(0x57, 0x0E); Alias(0x58, 0x0E);           // - = F11 F12 → ⌫
        Alias(0x1A, 0x19); Alias(0x1B, 0x0E); Alias(0x2B, 0x1C);                                // [ ] \
        Alias(0x27, 0x26); Alias(0x28, 0x1C); Alias(0x35, 0x34);                                // ; ' /
        Alias(0x3A, 0x0F);                                                                      // caps → tab
        Alias(0xE05B, 0x38); Alias(0xE05C, 0xE038); Alias(0xE05D, 0xE038);                     // win, menu
        Alias(0xE036, 0x36); Alias(0xE02A, 0x2A);                                               // fake shifts
        Alias(0xE01C, 0x1C); Alias(0xE035, 0x34);                                               // numpad enter, /
        Alias(0x37, 0x19); Alias(0x4A, 0x0E); Alias(0x4E, 0x1C);                                // numpad * - +
        Alias(0x47, 0x16); Alias(0x48, 0x17); Alias(0x49, 0x18);                                // numpad 7 8 9
        Alias(0x4B, 0x24); Alias(0x4C, 0x25); Alias(0x4D, 0x26);                                // numpad 4 5 6
        Alias(0x4F, 0x32); Alias(0x50, 0x33); Alias(0x51, 0x34);                                // numpad 1 2 3
        Alias(0x52, 0x31); Alias(0x53, 0x34);                                                   // numpad 0 .
        Alias(0xE048, 0x36); Alias(0xE050, 0xE01D); Alias(0xE04B, 0xE038); Alias(0xE04D, 0xE01D); // arrows
        Alias(0xE047, 0x0E); Alias(0xE04F, 0x1C); Alias(0xE049, 0x0E); Alias(0xE051, 0x1C);     // home end pgup pgdn
        Alias(0xE052, 0x0E); Alias(0xE053, 0x0E);                                               // ins del
        Alias(0x45, 0x0E); Alias(0x46, 0x0E); Alias(0xE037, 0x0E);                              // numlock scrlk prtsc

        LeftCodes = Keys.Values.Where(k => k.Hand == Hand.Left).Select(k => k.Code).Order().ToArray();
        RightCodes = Keys.Values.Where(k => k.Hand == Hand.Right).Select(k => k.Code).Order().ToArray();
    }

    /// <summary>Combines a raw make code with the E0 prefix flag.</summary>
    public static ushort Combine(ushort makeCode, bool e0) => (ushort)(e0 ? 0xE000 | makeCode : makeCode);

    /// <summary>The mini-keyboard key a scancode lands on, or null for unknown codes.</summary>
    public static KeyDef? Find(ushort code)
    {
        if (Keys.TryGetValue(code, out var k)) return k;
        if (Aliases.TryGetValue(code, out var to) && Keys.TryGetValue(to, out k)) return k;
        return null;
    }

    public static ReadOnlySpan<ushort> CodesFor(Hand hand) => hand == Hand.Left ? LeftCodes : RightCodes;
}
