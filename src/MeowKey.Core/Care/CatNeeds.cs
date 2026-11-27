namespace MeowKey.Core.Care;

public enum Need : byte { Food, Water, Litter, Love }

public enum ItemKind : byte { Food, Water, Litter }

/// <summary>A bowl or litter box the user put somewhere on the screen.</summary>
public sealed class CareItem
{
    public ItemKind Kind { get; set; }
    /// <summary>Bottom centre in screen pixels (where it stands).</summary>
    public float X { get; set; }
    public float Y { get; set; }
    /// <summary>Food or water left (1 = full), or how clean the litter is (1 = fresh).</summary>
    public float Level { get; set; } = 1f;

    /// <summary>Enough left for one more visit.</summary>
    public bool Usable => Level >= UseCost(Kind) * 0.5f;

    public static float UseCost(ItemKind k) => k switch { ItemKind.Food => 0.34f, ItemKind.Water => 0.25f, _ => 0.34f };

    public static Need NeedOf(ItemKind k) => k switch { ItemKind.Food => Need.Food, ItemKind.Water => Need.Water, _ => Need.Litter };
}

/// <summary>
/// Hunger, thirst, the litter box and the wish to be petted. Each grows slowly over time; past
/// <see cref="Threshold"/> the cat goes and does something about it (or asks you).
/// </summary>
public sealed class CatNeeds
{
    public const float Threshold = 0.7f;

    /// <summary>Hours from satisfied until the need becomes pressing.</summary>
    public static readonly float[] HoursToPressing = [1.5f, 1.0f, 2.0f, 0.75f];

    private readonly float[] _v = new float[4];

    public float this[Need n]
    {
        get => _v[(int)n];
        set => _v[(int)n] = Math.Clamp(value, 0f, 1f);
    }

    /// <param name="petted">Being petted right now fills the need for love.</param>
    /// <param name="pace">1 = normal; higher makes every need come sooner.</param>
    public void Update(float dt, bool petted, float pace = 1f)
    {
        if (dt <= 0f) return;
        for (int i = 0; i < 4; i++)
            _v[i] = Math.Clamp(_v[i] + dt * pace * Threshold / (HoursToPressing[i] * 3600f), 0f, 1f);
        if (petted) _v[(int)Need.Love] = MathF.Max(0f, _v[(int)Need.Love] - dt * 0.2f);
    }

    public bool IsPressing(Need n) => _v[(int)n] >= Threshold;

    /// <summary>The most pressing bodily need (food, water, litter), if any is over the threshold.</summary>
    public Need? MostPressing(Func<Need, bool>? allowed = null)
    {
        Need? best = null;
        for (int i = 0; i < 3; i++)
        {
            var n = (Need)i;
            if (_v[i] < Threshold || allowed?.Invoke(n) == false) continue;
            if (best is null || _v[i] > _v[(int)best]) best = n;
        }
        return best;
    }

    public void Satisfy(Need n) => _v[(int)n] = 0f;
}
