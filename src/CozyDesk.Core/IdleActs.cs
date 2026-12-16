namespace CozyDesk.Core;

public enum IdleAct : byte { None, Yawn, Stretch, Chase, Hoot, Lick, Wag, PushUps, Snap, LookAbout, Catch }

/// <summary>
/// Decides when a companion does something out of the ordinary, and draws it on top of the usual picture.
/// One act every minute or three keeps them a small surprise. Times are in <see cref="CompanionArt.TicksPerSecond"/> units.
/// </summary>
public sealed class IdleActs(uint seed = 0x6C078965)
{
    uint _rng = seed == 0 ? 1 : seed;
    float _next = float.NaN, _start;
    bool _restless;
    DateOnly _hooted;

    public IdleAct Act { get; private set; }
    /// <summary>0 at the beginning of the act, 1 at the end.</summary>
    public float Progress { get; private set; }
    /// <summary>True on the one update in which the owl starts hooting.</summary>
    public bool HootNow { get; private set; }
    /// <summary>True on the one update in which a falling flake lands on the companion's nose.</summary>
    public bool CaughtNow { get; private set; }
    bool _caught;

    static float Length(IdleAct act) => act switch { IdleAct.Yawn => 17, IdleAct.Stretch => 16, IdleAct.Chase => 54, IdleAct.Lick => 12, IdleAct.Wag => 22, IdleAct.PushUps => 24, IdleAct.Snap => 26, IdleAct.LookAbout => 28, IdleAct.Catch => 30, _ => 26 };

    static readonly IdleAct[] GeckoActs = [IdleAct.Lick, IdleAct.Wag, IdleAct.PushUps, IdleAct.Snap, IdleAct.LookAbout, IdleAct.Lick, IdleAct.Yawn];

    public static bool CanChase(CompanionKind kind, Weather weather) =>
        weather is (Weather.Snow or Weather.Sakura or Weather.Autumn) && kind is (CompanionKind.Cat or CompanionKind.Fox or CompanionKind.Frog or CompanionKind.Squirrel or CompanionKind.RedPanda);

    /// <summary>Whether something light is drifting down that could be caught: snow, petals, leaves or rain, and not too much of it.</summary>
    public static bool CanCatch(Weather weather) => weather is Weather.Snow or Weather.Sakura or Weather.Autumn or Weather.Rain;

    /// <param name="lightFall">A gentle fall of snow, petals, leaves or rain: now and then they try to catch one.</param>
    public void Update(float clock, CompanionKind kind, Weather weather, DateTime local, bool busy, bool lightFall = false)
    {
        (HootNow, CaughtNow) = (false, false);
        _restless = kind == CompanionKind.Gecko;
        if (float.IsNaN(_next)) _next = clock + Range(25, 70) * CompanionArt.TicksPerSecond;
        if (Act != IdleAct.None)
        {
            Progress = (clock - _start) / Length(Act);
            if (Act == IdleAct.Catch && !_caught && Progress >= CatchAt) CaughtNow = _caught = true;
            if (Progress >= 1 || busy) (Act, Progress) = (IdleAct.None, 0);
            return;
        }
        if (busy) return;
        // The owl keeps its own hours: twelve o'clock, once a night.
        if (kind == CompanionKind.Owl && local is { Hour: 0, Minute: < 3 } && _hooted != DateOnly.FromDateTime(local))
        {
            _hooted = DateOnly.FromDateTime(local);
            Begin(IdleAct.Hoot, clock);
            HootNow = true;
            return;
        }
        if (clock < _next) return;
        float pick = Next();
        // Snowflakes are worth a try for anyone, now and then, the gecko included.
        if (lightFall && CanCatch(weather) && Next() < 0.4f) { Begin(IdleAct.Catch, clock); return; }
        if (kind == CompanionKind.Gecko) { Begin(GeckoActs[(int)(pick * GeckoActs.Length)], clock); return; }
        Begin(kind == CompanionKind.Mug ? IdleAct.Stretch : CanChase(kind, weather) && pick < 0.45f ? IdleAct.Chase : pick < 0.72f ? IdleAct.Yawn : IdleAct.Stretch, clock);
    }

    public void Begin(IdleAct act, float clock)
    {
        (Act, Progress, _start, _caught) = (act, 0, clock, false);
        // Geckos are restless: a lick, a wave of the tail or a few push-ups every little while.
        bool gecko = _restless || act >= IdleAct.Lick;
        _next = clock + Length(act) + (gecko ? Range(7, 24) : Range(60, 180)) * CompanionArt.TicksPerSecond;
    }

    /// <summary>How far the companion has run from its spot during a chase, in body widths, how high it is hopping, and which way it looks.</summary>
    public (float Along, float Up, bool Turned) Path()
    {
        if (Act != IdleAct.Chase) return default;
        const float reach = 2.4f;
        float t = Progress;
        float along = t < 0.12f ? 0 : t < 0.5f ? Ease((t - 0.12f) / 0.38f) * reach : t < 0.62f ? reach : reach * (1 - Ease((t - 0.62f) / 0.38f));
        bool moving = t is (>= 0.12f and < 0.5f) or >= 0.62f;
        float up = moving ? MathF.Abs(MathF.Sin(t * 40)) * 0.16f : t is >= 0.5f and < 0.56f ? 0.3f * MathF.Sin((t - 0.5f) / 0.06f * MathF.PI) : 0;
        return (along, up, t is >= 0.12f and < 0.62f);
        static float Ease(float x) => x * x * (3 - 2 * x);
    }

    /// <summary>Applies the current act to a finished picture of the companion.</summary>
    public void Draw(Span<uint> pixels, Span<uint> scratch, int width, int height, CompanionKind kind, Weather weather)
    {
        float t = Progress, scale = width / (float)CompanionArt.Width;
        switch (Act)
        {
            case IdleAct.Stretch:
                // Down low, up tall, and settle.
                float squash = t < 0.4f ? 1 - 0.2f * MathF.Sin(t / 0.4f * MathF.PI) : 1 + 0.11f * MathF.Sin((t - 0.4f) / 0.6f * MathF.PI);
                Squash(pixels, scratch, width, height, squash);
                break;
            case IdleAct.Yawn:
                Yawn(pixels, width, height, scale, kind, weather, MathF.Sin(t * MathF.PI));
                break;
            case IdleAct.Hoot:
                bool calling = t is < 0.2f or (> 0.36f and < 0.46f) or (> 0.5f and < 0.72f);
                if (calling) Squash(pixels, scratch, width, height, 1.05f);
                Span<byte> parts = stackalloc byte[width * height];
                parts.Clear();
                var p = new PixelPainter(pixels, parts, width, height, scale);
                for (int i = 0; i < 2; i++)
                {
                    float rise = t * 1.6f - i * 0.4f;
                    if (rise is < 0 or > 1) continue;
                    float x = 15.6f + i * 1.7f + MathF.Sin(rise * 7) * 0.5f, y = 8.5f - rise * 6.5f;
                    p.Ellipse(255, 0xFFB9C7E8, x, y, 0.8f, 0.62f);
                    p.Line(255, 0xFFB9C7E8, x + 0.7f, y, x + 0.7f, y - 2.4f, 0.16f);
                    p.Line(255, 0xFFB9C7E8, x + 0.7f, y - 2.4f, x + 1.7f, y - 1.8f, 0.16f);
                }
                break;
            case IdleAct.Wag:
                // Slow, sinuous, and from the hips back.
                Bend(pixels, scratch, width, height, 11, 20, x => MathF.Sin(t * 19 - x * 0.35f) * 1.9f * MathF.Sin(t * MathF.PI) * Math.Clamp((x - 11) / 7, 0, 1));
                break;
            case IdleAct.PushUps:
                Squash(pixels, scratch, width, height, 1 + 0.17f * MathF.Max(0, MathF.Sin(t * MathF.Tau * 4)) - 0.05f);
                break;
            case IdleAct.LookAbout:
                // Head up, a good look, head down.
                float raise = t < 0.15f ? t / 0.15f : t > 0.85f ? (1 - t) / 0.15f : 1;
                Bend(pixels, scratch, width, height, 0, 9, x => -raise * 2.6f * Math.Clamp((9 - x) / 4, 0, 1));
                break;
            case IdleAct.Lick or IdleAct.Snap:
                DrawTongue(pixels, width, height, scale, t, Act == IdleAct.Snap);
                break;
            case IdleAct.Catch:
                DrawCatch(pixels, scratch, width, height, scale, kind, weather, t);
                break;
            case IdleAct.Chase when t < 0.56f:
                // The thing being chased bobs along just ahead.
                Span<byte> none = stackalloc byte[width * height];
                none.Clear();
                uint colour = weather switch { Weather.Sakura => 0xFFF4B7BE, Weather.Autumn => 0xFFD9772B, _ => 0xFFFFFFFF };
                new PixelPainter(pixels, none, width, height, scale).Ellipse(255, colour, 1.5f, 9 + MathF.Sin(t * 45) * 2, 1.25f, 0.8f, t * 30);
                break;
        }
    }

    /// <summary>How far into a catch the flake lands.</summary>
    public const float CatchAt = 0.42f;

    /// <summary>
    /// Head up to watch a flake come down, a little hop to meet it, and there it sits on the nose for a moment before it
    /// melts. Drawn over any companion: the nose is where its mouth is in <see cref="Yawn"/>, a little higher.
    /// </summary>
    static void DrawCatch(Span<uint> pixels, Span<uint> scratch, int width, int height, float scale, CompanionKind kind, Weather weather, float t)
    {
        var (mx, my) = Mouth(kind, false);
        float nx = mx, ny = my - 1.6f;
        // Head up as it watches, and back down slowly once it has it.
        float raise = t < 0.25f ? t / 0.25f : t < 0.7f ? 1 : Math.Max(0, (1 - t) / 0.3f);
        float lift = kind == CompanionKind.Mug ? 0 : 2.2f;
        if (lift > 0) Bend(pixels, scratch, width, height, 0, 9, x => -raise * lift * Math.Clamp((9 - x) / 4, 0, 1));
        float noseUp = raise * lift * Math.Clamp((9 - nx) / 4, 0, 1);
        ny -= noseUp;
        // The hop: everything up and down once, just as it lands.
        float hop = t is > 0.32f and < 0.52f ? MathF.Sin((t - 0.32f) / 0.2f * MathF.PI) : 0;
        if (kind == CompanionKind.Mug) hop *= 0.4f;
        int up = (int)MathF.Round(hop * 2.4f * scale);
        if (up > 0)
        {
            pixels[..(width * height)].CopyTo(scratch);
            for (int y = 0; y < height; y++)
            {
                int from = y + up;
                if (from < height) scratch.Slice(from * width, width).CopyTo(pixels[(y * width)..]);
                else pixels.Slice(y * width, width).Clear();
            }
            ny -= hop * 2.4f;
        }

        uint colour = weather switch { Weather.Sakura => 0xFFF4B7BE, Weather.Autumn => 0xFFD9772B, Weather.Rain => 0xFF8FC1F0, _ => 0xFFFFFFFF };
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        var p = new PixelPainter(pixels, parts, width, height, scale);
        if (t < CatchAt)
        {
            // Drifting down from above, swaying a little.
            float fall = t / CatchAt;
            float fx = nx + MathF.Sin(fall * 9) * (1 - fall) * 1.6f, fy = -1 + (ny - 1.2f + 1) * fall;
            Flake(p, fx, fy, colour, weather, t);
        }
        else if (t < 0.86f)
        {
            float melt = t < 0.72f ? 1 : 1 - (t - 0.72f) / 0.14f;
            Flake(p, nx, ny - 1.2f, colour, weather, t, melt);
            // A sparkle as it lands.
            if (t < CatchAt + 0.1f) p.Ellipse(255, 0xFFFFF4C0, nx + 1.8f, ny - 2.6f, 0.45f, 0.45f);
        }
    }

    static void Flake(PixelPainter p, float x, float y, uint colour, Weather weather, float t, float size = 1)
    {
        if (size <= 0.05f) return;
        if (weather == Weather.Snow)
        {
            p.Line(255, colour, x - 0.9f * size, y, x + 0.9f * size, y, 0.25f);
            p.Line(255, colour, x, y - 0.9f * size, x, y + 0.9f * size, 0.25f);
        }
        else p.Ellipse(255, colour, x, y, 0.85f * size, (weather == Weather.Rain ? 1.05f : 0.6f) * size, weather == Weather.Rain ? 0 : t * 20);
    }

    /// <summary>Where the mouth is in each kind's sitting picture, in drawing units.</summary>
    static (float X, float Y) Mouth(CompanionKind kind, bool curled) => kind switch
    {
        CompanionKind.Cat => curled ? (5.2f, 20) : (7, 13.2f),
        CompanionKind.Fox => (4.6f, 20.4f),
        CompanionKind.RedPanda => (5.2f, 20),
        CompanionKind.Owl => (9, 13),
        CompanionKind.Frog => (9, 15.6f),
        CompanionKind.Capybara => (4.4f, 14.2f),
        CompanionKind.Gecko => (4.2f, 18),
        CompanionKind.Squirrel => (4.6f, 15.6f),
        _ => (7.9f, 16.2f),
    };

    /// <summary>Slides columns up or down by a smooth amount, in drawing units: enough to move a tail or a head by itself.</summary>
    static void Bend(Span<uint> pixels, Span<uint> scratch, int width, int height, float from, float to, Func<float, float> by)
    {
        float scale = width / (float)CompanionArt.Width;
        pixels[..(width * height)].CopyTo(scratch);
        for (int x = (int)(from * scale); x < Math.Min(width, to * scale); x++)
        {
            int down = (int)MathF.Round(by((x + 0.5f) / scale) * scale);
            for (int y = 0; y < height; y++)
                pixels[y * width + x] = (uint)(y - down) < (uint)height ? scratch[(y - down) * width + x] : 0;
        }
    }

    /// <summary>A quick lick of its own eye, or a fly that comes one loop too close.</summary>
    static void DrawTongue(Span<uint> pixels, int width, int height, float scale, float t, bool fly)
    {
        const uint pink = 0xFFF08A9A, dark = 0xFF3B2A2E;
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        var p = new PixelPainter(pixels, parts, width, height, scale);
        if (!fly)
        {
            float reach = MathF.Sin(Math.Clamp(t * 1.25f, 0, 1) * MathF.PI);
            if (reach > 0.1f) p.Curve(255, pink, 2.4f, 16.4f, 0.4f, 14.6f, 1 + reach * 2.4f, 15.4f - reach * 1.8f, 0.55f, 0.5f);
            return;
        }
        // The fly circles down until, at two thirds, it is gone.
        float angle = t * 26, near = 1 - Math.Min(t / 0.66f, 1), fx = 4 + MathF.Cos(angle) * (1.5f + near * 3.2f), fy = 8.4f - near * 4 + MathF.Sin(angle * 1.3f) * 1.4f;
        if (t is > 0.6f and < 0.74f) p.Line(255, pink, 3, 15, t < 0.67f ? fx : 3.6f, t < 0.67f ? fy : 11.5f, 0.45f);
        if (t >= 0.67f) return;
        p.Ellipse(255, dark, fx, fy, 0.75f, 0.6f);
        p.Ellipse(255, 0xFFD5EAF4, fx + ((int)(t * 80) % 2 == 0 ? 0.8f : -0.8f), fy - 0.8f, 0.6f, 0.5f);
    }

    static void Squash(Span<uint> pixels, Span<uint> scratch, int width, int height, float amount)
    {
        pixels[..(width * height)].CopyTo(scratch);
        for (int y = 0; y < height; y++)
        {
            int from = height - 1 - (int)((height - 1 - y) / amount + 0.5f);
            if (from < 0) pixels.Slice(y * width, width).Clear();
            else scratch.Slice(from * width, width).CopyTo(pixels[(y * width)..]);
        }
    }

    static void Yawn(Span<uint> pixels, int width, int height, float scale, CompanionKind kind, Weather weather, float open)
    {
        if (open < 0.15f) return;
        bool curled = kind == CompanionKind.Cat && weather == Weather.Rain;
        (float x, float y) = Mouth(kind, curled);
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        var p = new PixelPainter(pixels, parts, width, height, scale);
        p.Ellipse(1, 0xFF5A2A30, x, y, 0.6f + 0.6f * open, 0.35f + 1.15f * open);
        p.Ellipse(0, 0xFFE58A94, x, y + 0.65f * open, 0.65f * open, 0.5f * open, 0, 1);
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
