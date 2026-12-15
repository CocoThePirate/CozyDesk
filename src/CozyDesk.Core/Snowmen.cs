namespace CozyDesk.Core;

public enum SnowmanState : byte { Rolling, Stacking, Standing, Drifting, Pushed }

public struct Snowman
{
    /// <summary>Feet, in screen pixels.</summary>
    public float X, Y;
    public SnowmanState State;
    /// <summary>0 to 1 through rolling, then through stacking.</summary>
    public float Progress;
    public float Vx, Alpha, Age;
    /// <summary>Picks the scarf colour and whether there is a hat.</summary>
    public byte Look;
    public float RollFrom, RollTo;
}

/// <summary>
/// Now and then, when there is snow about, a companion rolls a snowball along the ground until it is big enough,
/// and a snowman goes up beside it. Snowmen drift away when the weather changes, and the tractor pushes them along.
/// </summary>
public sealed class Snowmen(uint seed = 0x51A7E11)
{
    public const int Max = 2;
    const float RollSeconds = 7, StackSeconds = 9;

    readonly Snowman[] _all = new Snowman[Max + 1];
    uint _rng = seed == 0 ? 1 : seed;
    double _next = double.NaN;

    public int Count { get; private set; }
    public ReadOnlySpan<Snowman> All => _all.AsSpan(0, Count);

    /// <summary>The snowball being rolled, for the companions to run after, or NaN.</summary>
    public float RollingX
    {
        get
        {
            foreach (var s in All) if (s.State == SnowmanState.Rolling) return s.X;
            return float.NaN;
        }
    }

    public void Clear() => Count = 0;

    /// <summary>Starts one straight away beside the given spot, if there is room. For trying it out.</summary>
    public bool Build(float x, float ground, float left, float right, float scale)
    {
        if (Count >= Max) return false;
        float reach = Range(70, 110) * scale;
        bool rightwards = x - left < right - x;
        float to = Math.Clamp(x + (rightwards ? reach : -reach), left + 30 * scale, right - 30 * scale);
        foreach (var s in All) if (MathF.Abs(s.X - to) < 50 * scale) return false;
        _all[Count++] = new() { X = x, Y = ground, State = SnowmanState.Rolling, RollFrom = x, RollTo = to, Alpha = 1, Look = (byte)(Next() * 255) };
        return true;
    }

    /// <param name="snowing">Snow on screen that settles: the only weather snowmen are made in.</param>
    /// <param name="builderX">Where a companion is sitting about on the ground, or NaN if nobody is free.</param>
    /// <param name="sweepX">Where the tractor's blade is, or NaN.</param>
    public void Update(double now, float dt, bool snowing, float builderX, float ground, float left, float right, float scale, float sweepX)
    {
        if (!snowing) _next = double.NaN;
        else if (double.IsNaN(_next)) _next = now + Range(90, 240);
        else if (now >= _next && !float.IsNaN(builderX))
        {
            _next = now + Range(240, 540);
            Build(builderX, ground, left, right, scale);
        }

        for (int i = Count - 1; i >= 0; i--)
        {
            ref var s = ref _all[i];
            s.Age += dt;
            s.Y = ground;
            if (!snowing && s.State is not (SnowmanState.Drifting or SnowmanState.Pushed))
                (s.State, s.Vx) = (SnowmanState.Drifting, (Next() < 0.5f ? -1 : 1) * 40 * scale);
            if (!float.IsNaN(sweepX) && s.State != SnowmanState.Pushed && sweepX > s.X - 14 * scale && sweepX < s.X + 40 * scale)
                (s.State, s.Vx) = (SnowmanState.Pushed, 330 * scale);
            switch (s.State)
            {
                case SnowmanState.Rolling:
                    s.Progress = Math.Min(1, s.Progress + dt / RollSeconds);
                    float eased = s.Progress * s.Progress * (3 - 2 * s.Progress);
                    s.X = s.RollFrom + (s.RollTo - s.RollFrom) * eased;
                    if (s.Progress >= 1) (s.State, s.Progress) = (SnowmanState.Stacking, 0);
                    break;
                case SnowmanState.Stacking:
                    s.Progress = Math.Min(1, s.Progress + dt / StackSeconds);
                    if (s.Progress >= 1) s.State = SnowmanState.Standing;
                    break;
                case SnowmanState.Drifting:
                    // Off it goes on the breeze, fading as it goes.
                    s.X += s.Vx * dt;
                    s.Alpha -= dt / 3;
                    break;
                case SnowmanState.Pushed:
                    s.X += s.Vx * dt;
                    s.Alpha -= dt / 1.6f;
                    break;
            }
            if (s.Alpha <= 0 || s.X < left - 60 * scale || s.X > right + 60 * scale) _all[i] = _all[--Count];
        }
    }

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }

    float Range(float min, float max) => min + (max - min) * Next();
}

/// <summary>Snowmen, snow forts and piles of leaves, drawn on the companions' pixel grid.</summary>
public static class ObstacleArt
{
    public const int Width = 21, Height = 30;
    const uint Snow = 0xFFFDFEFF, Shade = 0xFFC9DAEE, Edge = 0xFF8FA9C8, Coal = 0xFF2E2B33, Carrot = 0xFFF08A2C, Stick = 0xFF7A4B32;
    static readonly uint[] Scarves = [0xFFD9474B, 0xFF4F8FD9, 0xFF5DAA4F, 0xFFE8B04B];

    /// <summary>A snowman as far as it has got, feet at the bottom middle of a <see cref="Width"/> by <see cref="Height"/> picture.</summary>
    /// <param name="rolling">Only the snowball, which has grown with <paramref name="progress"/>.</param>
    public static void Snowman(Span<uint> px, bool rolling, float progress, byte look)
    {
        px[..(Width * Height)].Clear();
        int cx = Width / 2;
        if (rolling)
        {
            Ball(px, cx, Height - 1, 1.5f + 4 * progress);
            return;
        }
        Ball(px, cx, Height - 1, 5.5f);
        if (progress > 0.25f) Ball(px, cx, Height - 11, 4.2f);
        if (progress > 0.5f) Ball(px, cx, Height - 18, 3.3f);
        if (progress < 0.75f) return;
        int head = Height - 21;
        Set(px, cx - 1, head, Coal); Set(px, cx + 1, head, Coal); // eyes
        Set(px, cx + 1, head + 1, Carrot); Set(px, cx + 2, head + 1, Carrot);
        Set(px, cx, Height - 12, Coal); Set(px, cx, Height - 9, Coal); // buttons
        uint scarf = Scarves[look % Scarves.Length];
        for (int x = cx - 3; x <= cx + 3; x++) Set(px, x, Height - 15, scarf);
        Set(px, cx + 2, Height - 14, scarf); Set(px, cx + 2, Height - 13, scarf);
        for (int i = 0; i < 4; i++) { Set(px, cx - 5 - i, Height - 12 - i, Stick); Set(px, cx + 5 + i, Height - 12 - i, Stick); }
        Set(px, cx - 8, Height - 16, Stick); Set(px, cx + 8, Height - 16, Stick);
        if (progress < 1 || (look & 4) == 0) return;
        for (int x = cx - 3; x <= cx + 3; x++) Set(px, x, head - 3, Coal); // a little top hat
        for (int y = head - 7; y < head - 3; y++)
            for (int x = cx - 2; x <= cx + 2; x++) Set(px, x, y, y == head - 4 ? scarf : Coal);
    }

    /// <summary>A shaded ball of snow resting on <paramref name="bottom"/>.</summary>
    static void Ball(Span<uint> px, int cx, int bottom, float r)
    {
        float cy = bottom - r + 0.5f;
        for (int y = (int)(cy - r - 1); y <= bottom; y++)
            for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++)
            {
                float dx = x + 0.5f - (cx + 0.5f), dy = y + 0.5f - cy, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d > r) continue;
                bool rim = d > r - 1.1f, shaded = dx * 0.6f + dy * 0.8f > r * 0.35f;
                Set(px, x, y, rim ? Edge : shaded ? Shade : Snow);
            }
    }

    /// <summary>A low wall of snow blocks to hide behind. Hits knock blocks off: <paramref name="health"/> runs from 1 down to 0.</summary>
    public static void Fort(Span<uint> px, float health)
    {
        px[..(Width * Height)].Clear();
        int rows = Math.Max(1, (int)MathF.Ceiling(4 * health)), top = Height - rows * 3;
        for (int row = 0; row < rows; row++)
            for (int x = 1; x < Width - 1; x++)
            {
                int y0 = Height - (row + 1) * 3;
                bool joint = (x + (row % 2) * 3) % 6 == 0;
                for (int y = y0; y < y0 + 3; y++) Set(px, x, y, y == y0 + 2 || joint ? Edge : y == y0 ? Snow : Shade);
            }
        if (health > 0.75f) // crenellations on top of a whole wall
            for (int x = 1; x < Width - 1; x += 4)
                for (int y = top - 3; y < top; y++) { Set(px, x, y, Shade); Set(px, x + 1, y, Snow); }
    }

    /// <summary>A heap of leaves, or for blossom a bush in flower.</summary>
    public static void Heap(Span<uint> px, float health, bool blossom, uint seed)
    {
        px[..(Width * Height)].Clear();
        ReadOnlySpan<uint> colours = blossom ? [0xFF5DAA4F, 0xFF3E7D3A, 0xFFF6B7C8, 0xFFE8708C] : [0xFFE58A2E, 0xFFC9502F, 0xFFF2C744, 0xFF8A5A33];
        float high = 2 + 9 * Math.Clamp(health, 0, 1);
        uint rng = seed | 1;
        for (int x = 0; x < Width; x++)
        {
            float t = (x - Width / 2f) / (Width / 2f), h = high * (1 - t * t);
            for (int y = 0; y < h; y++)
            {
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                int pick = (int)(rng % 10);
                uint c = blossom && y < h - 2 ? colours[pick < 6 ? 0 : 1] : colours[pick < 4 ? 0 : pick < 7 ? 1 : pick < 9 ? 2 : 3];
                Set(px, x, Height - 1 - y, c);
            }
        }
    }

    static void Set(Span<uint> px, int x, int y, uint c)
    {
        if (x >= 0 && y >= 0 && x < Width && y < Height) px[y * Width + x] = c;
    }
}
