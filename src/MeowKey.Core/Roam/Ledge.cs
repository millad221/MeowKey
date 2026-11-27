namespace MeowKey.Core.Roam;

/// <summary>
/// A horizontal surface the cat can stand on, in screen pixels: the visible part of a window's
/// top edge, or the floor of a monitor's work area (the top of the taskbar).
/// </summary>
/// <param name="Owner">The window whose top edge this is; 0 for a floor.</param>
public readonly record struct Ledge(float X0, float X1, float Y, nint Owner)
{
    public float Width => X1 - X0;
    public bool IsFloor => Owner == 0;
    public bool Covers(float x, float margin = 0f) => x >= X0 + margin && x <= X1 - margin;
    public Ledge Shifted(float dx, float dy) => this with { X0 = X0 + dx, X1 = X1 + dx, Y = Y + dy };
}

/// <summary>An axis-aligned screen rectangle (pixels).</summary>
public readonly record struct Box(float Left, float Top, float Right, float Bottom)
{
    public float Width => Right - Left;
    public float Height => Bottom - Top;
}

public static class Ledges
{
    /// <summary>
    /// Builds the walkable surfaces from top-level windows in z-order (topmost first) and the
    /// monitors' work areas. A window's top edge counts only where no window above it covers
    /// the edge, and only where the cat has room above it on screen.
    /// </summary>
    /// <param name="windows">Visible windows, topmost first.</param>
    /// <param name="workAreas">Each monitor's work area.</param>
    /// <param name="room">Height the cat needs above a ledge (pixels).</param>
    /// <param name="minWidth">Narrower pieces are dropped.</param>
    public static List<Ledge> Build(IReadOnlyList<(Box box, nint owner)> windows, IReadOnlyList<Box> workAreas,
                                    float room, float minWidth)
    {
        var result = new List<Ledge>();
        var pieces = new List<(float a, float b)>();
        for (int i = 0; i < windows.Count; i++)
        {
            var (w, owner) = windows[i];
            if (w.Width < minWidth || w.Height < 40f) continue;
            float y = w.Top;
            var area = AreaAt(workAreas, (w.Left + w.Right) / 2f, y);
            if (area is not { } wa || y - room < wa.Top || y >= wa.Bottom - 2f) continue;

            pieces.Clear();
            pieces.Add((MathF.Max(w.Left, wa.Left), MathF.Min(w.Right, wa.Right)));
            for (int j = 0; j < i && pieces.Count > 0; j++)
            {
                var c = windows[j].box;
                if (c.Top <= y && c.Bottom > y) Subtract(pieces, c.Left, c.Right);
            }
            foreach (var (a, b) in pieces)
                if (b - a >= minWidth) result.Add(new Ledge(a, b, y, owner));
        }
        foreach (var f in Floors(workAreas)) result.Add(f);
        return result;
    }

    /// <summary>One floor per work area; floors at the same height that touch are joined.</summary>
    public static List<Ledge> Floors(IReadOnlyList<Box> workAreas)
    {
        var floors = workAreas.Select(w => new Ledge(w.Left, w.Right, w.Bottom, 0)).OrderBy(f => f.X0).ToList();
        for (int i = floors.Count - 1; i > 0; i--)
        {
            var a = floors[i - 1];
            var b = floors[i];
            if (MathF.Abs(a.Y - b.Y) < 1f && b.X0 - a.X1 < 2f)
            {
                floors[i - 1] = a with { X1 = MathF.Max(a.X1, b.X1) };
                floors.RemoveAt(i);
            }
        }
        return floors;
    }

    private static Box? AreaAt(IReadOnlyList<Box> areas, float x, float y)
    {
        foreach (var a in areas)
            if (x >= a.Left && x < a.Right && y >= a.Top && y < a.Bottom) return a;
        return null;
    }

    /// <summary>Removes [l, r] from a set of disjoint intervals.</summary>
    public static void Subtract(List<(float a, float b)> pieces, float l, float r)
    {
        for (int k = pieces.Count - 1; k >= 0; k--)
        {
            var (a, b) = pieces[k];
            if (r <= a || l >= b) continue;
            pieces.RemoveAt(k);
            if (l > a) pieces.Add((a, l));
            if (r < b) pieces.Add((r, b));
        }
    }
}
