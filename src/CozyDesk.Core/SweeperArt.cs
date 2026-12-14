namespace CozyDesk.Core;

public enum Sweeper : byte { Tractor, Raker }

/// <summary>The little snow tractor and the fellow with the rake. Both face right with their feet on the bottom edge.</summary>
public static class SweeperArt
{
    public const int Frames = 8, Width = 42, Height = 33;
    /// <summary>Design pixels per art pixel: the same as the companions, so they belong to one picture.</summary>
    public const float PixelSize = 3;
    /// <summary>Art pixels per drawing unit. The shapes below are laid out on an 84 by 66 sheet.</summary>
    const float Grid = 0.5f;
    /// <summary>Where the plow or rake meets the ground, in art pixels from the left.</summary>
    public const int Blade = 39;

    const uint Ink = 0xFF33262B;
    static readonly Tones Red = new(0xFF9C2F2B, 0xFFCB4438, 0xFFE2624A, 0xFFF58B68);
    static readonly Tones Steel = new(0xFF6E7A88, 0xFF98A5B3, 0xFFBFCAD4, 0xFFE9F0F5);
    static readonly Tones Yellow = new(0xFFC08A1E, 0xFFE9B233, 0xFFF8CD55, 0xFFFFE795);
    static readonly Tones Tyre = new(0xFF211D24, 0xFF332E38, 0xFF47414D, 0xFF5E5765);
    static readonly Tones Skin = new(0xFFC98462, 0xFFE8A880, 0xFFF6C29C, 0xFFFFD9BC);
    static readonly Tones Beard = new(0xFFB96B2C, 0xFFD98A3F, 0xFFEBA65A, 0xFFF7C47F);
    static readonly Tones Denim = new(0xFF2F4468, 0xFF40598A, 0xFF5473A8, 0xFF7794C4);
    static readonly Tones Boots = new(0xFF4A2E24, 0xFF6B4432, 0xFF855A42, 0xFFA3765A);
    static readonly Tones Wood = new(0xFF7A4E2C, 0xFFA06C3E, 0xFFBD8752, 0xFFD9A873);
    static readonly Tones Wool = new(0xFF2E6B57, 0xFF3F8C70, 0xFF57A987, 0xFF82C9A8);
    static readonly Tones Cream = new(0xFFD9C9BD, 0xFFF3E8DC, 0xFFFFF9F0, 0xFFFFFFFF);
    static readonly Tones Glass = new(0xFF7FB2CC, 0xFFA5D1E4, 0xFFC5E6F2, 0xFFEAF8FD);
    static readonly Tones Fur = new(0xFF6C7285, 0xFF8E95A6, 0xFFA6ADBC, 0xFFC0C6D2);

    public static void Compose(Span<uint> pixels, Sweeper who, int frame)
    {
        Span<byte> parts = stackalloc byte[Width * Height];
        parts.Clear();
        pixels[..(Width * Height)].Clear();
        var p = new PixelPainter(pixels, parts, Width, Height, Grid);
        if (who == Sweeper.Tractor) Tractor(p, frame);
        else Raker(p, frame);
    }

    static void Tractor(PixelPainter p, int frame)
    {
        const byte plow = 1, chassis = 2, cab = 3, hood = 4, rear = 5, front = 6;
        float bob = frame / 4 * 2, turn = frame * MathF.Tau / 5 / Frames;

        p.Line(plow, Steel, 56, 52, 72, 50, 1.6f);
        p.Line(plow, Steel, 56, 44 + bob, 71, 42, 1.2f);
        p.Curve(plow, Yellow, 74, 34, 68, 50, 79, 62, 2.6f, 2.6f);
        p.Line(0, Steel, 74, 61, 82, 64, 1.6f, plow);
        p.Box(chassis, Tyre, 14, 44 + bob, 60, 52 + bob, 2);
        p.Box(chassis, Tyre, 48, 19 + bob, 51, 32 + bob, 0);

        p.Box(cab, Red, 10, 13 + bob, 35, 45 + bob, 3);
        p.Box(0, Glass, 13, 18 + bob, 32, 33 + bob, 2, false, cab);
        // The driver is, naturally, a cat.
        p.Triangle(0, Fur, 18, 25 + bob, 18.5f, 19 + bob, 23, 23 + bob, cab);
        p.Triangle(0, Fur, 23, 23 + bob, 28, 19 + bob, 28.5f, 25 + bob, cab);
        p.Ellipse(0, Fur, 23.3f, 27.5f + bob, 6, 5.2f, 0, cab);
        p.Ellipse(0, Cream, 24.5f, 30.5f + bob, 3, 2, 0, cab);
        p.Box(0, Ink, 21, 26 + bob, 22, 28 + bob, 0, false, cab);
        p.Box(0, Ink, 26, 26 + bob, 27, 28 + bob, 0, false, cab);
        p.Box(0, 0xFFE59BA6, 24, 29 + bob, 25, 30 + bob, 0, false, cab);
        p.Box(cab, Red, 10, 33 + bob, 35, 45 + bob, 2);
        p.Box(cab, Red, 7, 10 + bob, 38, 15 + bob, 2);
        p.Ellipse(cab, frame < 4 ? 0xFFFFD45Au : 0xFFE08A1Eu, 22, 9 + bob, 3, 2.4f);

        p.Box(hood, Red, 33, 30 + bob, 61, 47 + bob, 4);
        p.Box(0, Yellow, 34, 40 + bob, 61, 42 + bob, 0, false, hood);
        for (int i = 0; i < 4; i++) p.Box(0, Red.Shadow, 40 + i * 4, 33 + bob, 42 + i * 4, 38 + bob, 0, false, hood);
        p.Ellipse(hood, new Tones(0xFFE8C860, 0xFFFFE795, 0xFFFFF6CF, 0xFFFFFFFF), 60, 36 + bob, 2.2f, 2.6f);

        Wheel(p, rear, 19, 50, 14.5f, turn);
        Wheel(p, front, 51, 55, 9.5f, turn);
        p.SeparateParts();
        p.Outline(Ink);
        for (int i = 0; i < 3; i++)
        {
            float rise = (frame / (float)Frames + i / 3f) % 1;
            p.Mist(49 - rise * 12, 16 - rise * 13 + bob, 2 + rise * 2.4f, (uint)(170 - rise * 120));
        }
    }

    /// <summary>The bunch of balloons that carries a sweeper from window to window, its ropes ending at the bottom edge.</summary>
    public static void ComposeBalloons(Span<uint> pixels)
    {
        Span<byte> parts = stackalloc byte[Width * Height];
        parts.Clear();
        pixels[..(Width * Height)].Clear();
        var p = new PixelPainter(pixels, parts, Width, Height, Grid);
        foreach (var (x, y) in (ReadOnlySpan<(float, float)>)[(28, 24), (56, 24), (42, 16)]) p.Line(255, 0xFFEFE6DA, x, y + 14, 42, 65, 0.4f);
        Balloon(p, 1, 28, 24, Wool);
        Balloon(p, 2, 56, 24, Yellow);
        Balloon(p, 3, 42, 16, Red);
        p.SeparateParts();
        p.Outline(Ink);

        static void Balloon(PixelPainter p, byte part, float x, float y, in Tones tones)
        {
            p.Triangle(part, tones, x - 2, y + 16, x + 2, y + 16, x, y + 12);
            p.Ellipse(part, tones, x, y, 11, 13.5f);
            p.Ellipse(0, 0xFFFFFFFF, x - 4.5f, y - 6, 1.6f, 2.8f, 0.5f, part);
        }
    }

    static void Wheel(PixelPainter p, byte part, float x, float y, float r, float turn)
    {
        const int spokes = 5; // the turn covers one spoke in eight frames, so the loop is seamless
        p.Ellipse(part, Tyre, x, y, r, r);
        for (int i = 0; i < spokes * 2; i++)
        {
            var (sin, cos) = MathF.SinCos(turn + i * MathF.PI / spokes);
            p.Line(0, Tyre.High, x + cos * r * 0.84f, y + sin * r * 0.84f, x + cos * r, y + sin * r, 0.8f, part);
        }
        p.Ellipse(0, Yellow, x, y, r * 0.58f, r * 0.58f, 0, part);
        for (int i = 0; i < spokes; i++)
        {
            var (sin, cos) = MathF.SinCos(turn + i * MathF.Tau / spokes);
            p.Line(0, Yellow.Shadow, x, y, x + cos * r * 0.5f, y + sin * r * 0.5f, 0.7f, part);
        }
        p.Ellipse(0, Steel, x, y, r * 0.2f, r * 0.2f, 0, part);
    }

    static void Raker(PixelPainter p, int frame)
    {
        const byte backArm = 1, backLeg = 2, frontLeg = 3, body = 4, head = 5, rake = 6, frontArm = 7;
        var (swing, stride) = MathF.SinCos(frame * MathF.Tau / Frames);
        float push = swing * 2, y = MathF.Abs(stride) > 0.6f ? -2 : 0; // whole art pixels, or the face would shimmer

        p.Curve(backArm, Wool, 31, 34 + y, 37, 41 + y, 45 + push, 40 + y, 3, 2.4f);
        Leg(p, backLeg, -swing, -stride, y);
        Leg(p, frontLeg, swing, stride, y);
        p.Curve(body, Wool, 29, 34 + y, 27, 40 + y, 27, 46 + y, 7.6f, 7);
        p.Box(0, 0xFFE9DFC8, 18, 41 + y, 38, 43 + y, 0, false, body);
        p.Box(0, 0xFFCB4438, 18, 43.5f + y, 38, 45 + y, 0, false, body);

        p.Ellipse(head, Skin, 33, 19 + y, 8, 8);
        p.Ellipse(head, Beard, 34, 25 + y, 7, 4.6f);
        p.Ellipse(0, Skin, 37, 20 + y, 4.4f, 3, 0, head);
        p.Ellipse(head, Skin, 41, 20.5f + y, 2, 1.7f);
        p.Box(0, Ink, 36.5f, 16.5f + y, 38.5f, 19.5f + y, 0, false, head);
        p.Line(0, 0xFF8A4A2A, 36, 25 + y, 39, 24.4f + y, 0.5f, head);
        p.Ellipse(0, 0xFFF0907E, 34, 21 + y, 1.7f, 1.1f, 0, head);
        p.Ellipse(head, Red, 32.5f, 10.5f + y, 7.6f, 6);
        p.Curve(head, Cream, 25.4f, 14 + y, 33, 12.4f + y, 41, 14 + y, 1.9f, 1.9f);
        p.Ellipse(head, Cream, 31, 4.5f + y, 2.8f, 2.8f);
        p.Curve(head, Red, 27, 29 + y, 32, 32.5f + y, 38, 29 + y, 2.3f, 2.3f);
        p.Curve(head, Red, 27, 30 + y, 20, 32 + y, 17, 30 + y + swing * 2, 2, 1.4f);

        p.Line(rake, Wood, 31 + push, 30 + y, 70, 58, 1.1f);
        p.Line(rake, Steel, 64, 57, 78, 57, 1);
        for (int i = 0; i < 5; i++) p.Line(rake, Steel, 65 + i * 3, 57, 66 + i * 3, 64, 0.6f);
        p.Curve(frontArm, Wool, 28, 34 + y, 31, 43 + y, 40 + push, 38 + y, 3.2f, 2.5f);
        p.Ellipse(frontArm, Skin, 41 + push, 38 + y, 2.5f, 2.3f);
        p.SeparateParts();
        p.Outline(Ink);
    }

    static void Leg(PixelPainter p, byte part, float swing, float stride, float y)
    {
        float foot = 27 + swing * 9, lift = Math.Max(0, stride) * 4; // lifted only while moving forward
        p.Curve(part, Denim, 27, 46 + y, 29 + swing * 5, 53, foot, 60 - lift, 3.8f, 2.9f);
        p.Ellipse(part, Boots, foot + 2, 62 - lift, 4.6f, 2.5f);
    }
}
