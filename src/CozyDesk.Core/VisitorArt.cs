namespace CozyDesk.Core;

/// <summary>Animals that pass through. Everything up to <see cref="Bat"/> flies; the rest walk.</summary>
public enum Animal : byte { Songbird, Goose, Butterfly, Bee, Dragonfly, Bat, Penguin, Bunny, Duckling, Squirrel, Hedgehog, Snail, Froglet }

/// <summary>
/// The passing animals redrawn with more pixels, for when they are shown large: what <see cref="DetailedArt"/> is to the
/// companions. Small ones come from <see cref="VisitorSprites"/>. All face right.
/// </summary>
public static class VisitorArt
{
    /// <summary>The drawing space. Walkers stand on the bottom edge.</summary>
    public const int Width = 32, Height = 26;
    public const int Frames = 4, Tints = 3;

    const uint Ink = 0xFF33262B;
    static readonly Tones Cream = new(0xFFD9C9BD, 0xFFF3E8DC, 0xFFFFF9F0, 0xFFFFFFFF);
    static readonly Tones Beak = new(0xFFC07A28, 0xFFE0962F, 0xFFF6B04A, 0xFFFFCE7E);
    static readonly Tones Slate = new(0xFF3A3F52, 0xFF4F566D, 0xFF687089, 0xFF868EA5);
    static readonly Tones Brown = new(0xFF5E4030, 0xFF80593F, 0xFF9C7152, 0xFFB98D6B);
    static readonly Tones Tan = new(0xFFA98A68, 0xFFC8A983, 0xFFDDC3A0, 0xFFEFDCC0);
    static readonly Tones Rust = new(0xFF9A4A24, 0xFFC0632F, 0xFFD9824A, 0xFFEFA56E);
    static readonly Tones Green = new(0xFF4C7A3A, 0xFF679B4C, 0xFF86B865, 0xFFAAD388);
    static readonly Tones Yellow = new(0xFFD6A32A, 0xFFF2C544, 0xFFFFDC6C, 0xFFFFEFA6);
    static readonly Tones Glass = new(0xFFA9C9DA, 0xFFC6E0EC, 0xFFE0F1F8, 0xFFFFFFFF);
    static readonly Tones Night = new(0xFF2E2940, 0xFF433C5A, 0xFF5A5176, 0xFF776D94);

    static readonly Tones[] Birds = [new(0xFF9C2F2B, 0xFFCB4438, 0xFFE2624A, 0xFFF58B68), new(0xFF3A628F, 0xFF4F82B8, 0xFF6FA3D6, 0xFF9AC4EC), Yellow];
    static readonly Tones[] Wings = [new(0xFFC4601E, 0xFFE8842F, 0xFFF7A24C, 0xFFFFC27C), new(0xFFC9688E, 0xFFE98DB0, 0xFFF7AFC9, 0xFFFFD2E1), new(0xFF4470B4, 0xFF638FD2, 0xFF86AEE8, 0xFFB2CFF8)];

    public static bool Flies(Animal kind) => kind <= Animal.Bat;

    /// <param name="frame">0 to 3. Wings go up, level, down, level; walkers step.</param>
    /// <param name="scale">Art pixels per unit; the canvas is <see cref="Width"/> by <see cref="Height"/> units.</param>
    public static void Compose(Span<uint> pixels, int width, int height, float scale, Animal kind, int tint, int frame)
    {
        Span<byte> parts = width * height <= 8192 ? stackalloc byte[width * height] : new byte[width * height];
        parts.Clear();
        pixels[..(width * height)].Clear();
        var p = new PixelPainter(pixels, parts, width, height, scale);
        float flap = frame switch { 0 => 1, 2 => -1, _ => 0 }, step = frame switch { 1 => 1, 3 => -1, _ => 0 };
        tint %= Tints;
        switch (kind)
        {
            case Animal.Songbird: Songbird(p, Birds[tint], flap, tint == 0); break;
            case Animal.Goose: Goose(p, flap); break;
            case Animal.Butterfly: Butterfly(p, Wings[tint], frame); break;
            case Animal.Bee: Bee(p, frame); break;
            case Animal.Dragonfly: Dragonfly(p, tint, frame); break;
            case Animal.Bat: Bat(p, flap); break;
            case Animal.Penguin: Penguin(p, step); break;
            case Animal.Bunny: Bunny(p, tint, frame); break;
            case Animal.Duckling: Duckling(p, step); break;
            case Animal.Squirrel: Squirrel(p, frame); break;
            case Animal.Hedgehog: Hedgehog(p, step); break;
            case Animal.Snail: Snail(p, tint, frame); break;
            default: Froglet(p, frame); break;
        }
    }

    static void Eye(PixelPainter p, byte on, float x, float y, float r = 0.95f)
    {
        p.Ellipse(0, Ink, x, y, r, r * 1.15f, 0, on);
        p.Ellipse(0, 0xFFFFFFFF, x - r * 0.25f, y - r * 0.45f, r * 0.36f, r * 0.36f, 0, on);
    }

    static void Finish(PixelPainter p)
    {
        p.SeparateParts();
        p.Outline(Ink);
    }

    // ---------------------------------------------------------------- flyers

    static void Songbird(PixelPainter p, in Tones coat, float flap, bool crested)
    {
        const byte farWing = 1, tail = 2, body = 3, head = 4, wing = 5;
        p.Triangle(farWing, coat.Shadow, 13, 13, 19, 13, 12, 13 - flap * 8.5f);
        p.Triangle(tail, coat, 10, 12.5f, 10, 16, 1.5f, 13 - flap * 0.6f);
        p.Ellipse(body, coat, 15, 14, 7, 4.4f, 0.1f);
        p.Ellipse(0, Cream, 16.5f, 16.4f, 5, 2.4f, 0, body);
        if (crested) p.Triangle(head, coat, 18.5f, 9, 22, 8, 17.6f, 3.6f);
        p.Ellipse(head, coat, 21.5f, 11, 4, 3.9f);
        if (crested) p.Ellipse(0, 0xFF3A2A30, 24.4f, 11.8f, 1.9f, 1.9f, 0, head);
        p.Triangle(head, Beak, 24.6f, 10.2f, 24.6f, 12.8f, 29, 11.8f);
        Eye(p, head, 22.4f, 10.2f);
        p.Curve(wing, coat, 17, 12.5f, 14, 13 - flap * 4.5f, 8.5f, 13 - flap * 8, 3, 1.2f);
        p.Curve(0, coat.Shadow, 13.5f, 13 - flap * 4, 11.5f, 13 - flap * 6, 8.5f, 13 - flap * 8, 0.5f, 0.3f, wing);
        Finish(p);
    }

    static void Goose(PixelPainter p, float flap)
    {
        const byte farWing = 1, body = 2, neck = 3, head = 4, wing = 5;
        p.Triangle(farWing, Brown.Shadow, 10, 14, 17, 14, 9, 14 - flap * 11);
        p.Triangle(body, Brown, 7, 13, 7, 17.5f, 1, 14);
        p.Ellipse(body, Brown, 11.5f, 15, 7.6f, 4);
        p.Ellipse(0, Cream, 9, 17.4f, 5.6f, 2, 0, body);
        p.Ellipse(0, Tan, 16, 16, 3, 2.6f, 0, body);
        p.Curve(neck, 0xFF2F2A30, 17, 14, 21, 14, 25, 11.5f, 1.8f, 1.3f);
        p.Ellipse(head, 0xFF2F2A30, 26, 10.6f, 2.4f, 2);
        p.Ellipse(0, Cream, 25, 11.8f, 1.2f, 1, 0, head);
        p.Triangle(head, 0xFF4A4148, 27.6f, 9.8f, 27.6f, 12, 31, 11.4f);
        p.Ellipse(0, 0xFFFFFFFF, 26.6f, 10, 0.4f, 0.4f, 0, head);
        p.Curve(wing, Brown, 14.5f, 13.5f, 11, 13.5f - flap * 6, 5.5f, 13.5f - flap * 11, 3, 1.3f);
        p.Curve(0, 0xFF4A3429, 10.5f, 13.5f - flap * 6, 8.5f, 13.5f - flap * 8.5f, 5.5f, 13.5f - flap * 10.5f, 0.9f, 0.9f, wing);
        Finish(p);
    }

    static void Butterfly(PixelPainter p, in Tones wing, int frame)
    {
        const byte back = 1, front = 2, body = 3;
        // Opening and closing, seen from three-quarters.
        float open = frame switch { 0 => 1, 2 => 0.28f, _ => 0.66f };
        p.Ellipse(back, wing.Shadow, 17.5f + 4.5f * open, 9.4f, 5.5f * open + 0.6f, 5.8f, 0.5f);
        p.Ellipse(back, wing.Shadow, 17 + 3.5f * open, 17, 4.2f * open + 0.5f, 4.4f, -0.4f);
        p.Ellipse(front, wing, 14 - 5.5f * open, 9.6f, 6.6f * open + 0.8f, 6.1f, -0.45f);
        p.Ellipse(front, wing, 14 - 4.5f * open, 18, 5.2f * open + 0.6f, 4.8f, 0.5f);
        p.Ellipse(0, Cream, 14 - 7.5f * open, 8, 1.7f * open, 1.7f, 0, front);
        p.Ellipse(0, wing.High, 14 - 5 * open, 18.6f, 1.8f * open, 1.6f, 0, front);
        p.Ellipse(0, Cream, 18 + 6 * open, 8.4f, 1.1f * open, 1.3f, 0, back);
        p.Curve(body, 0xFF4A3540, 16, 6.5f, 15.4f, 13, 15, 20.5f, 1.2f, 0.8f);
        p.Ellipse(body, 0xFF4A3540, 16.2f, 5.6f, 1.6f, 1.6f);
        Finish(p);
        p.Curve(255, Ink, 16.4f, 4.4f, 17.6f, 2, 19.6f, 1.4f, 0.1f, 0.1f);
        p.Curve(255, Ink, 15.8f, 4.4f, 15.4f, 2, 13.6f, 1.2f, 0.1f, 0.1f);
    }

    static void Bee(PixelPainter p, int frame)
    {
        const byte wing = 1, body = 2, head = 3;
        float beat = (frame & 1) == 0 ? 1 : 0.35f;
        p.Ellipse(wing, Glass, 12, 10.2f - 2.8f * beat, 3, 4.2f * beat + 0.8f, -0.5f);
        p.Ellipse(wing, Glass, 17, 10.2f - 2.8f * beat, 3.1f, 4.3f * beat + 0.8f, 0.35f);
        p.Triangle(body, 0xFF4A3540, 6, 14.5f, 6, 17, 2.4f, 16.2f);
        p.Ellipse(body, Yellow, 13.5f, 15.5f, 8.6f, 5.8f);
        for (int i = 0; i < 3; i++) p.Curve(0, 0xFF4A3540, 8 + i * 4.2f, 8.5f, 9.2f + i * 4.2f, 15.5f, 8 + i * 4.2f, 22.5f, 1, 1, body);
        p.Ellipse(head, Yellow, 22.5f, 14.8f, 4.3f, 4.4f);
        Eye(p, head, 23.8f, 14.2f, 1.1f);
        p.Ellipse(0, 0xFFF2A07A, 22, 17, 1.1f, 0.7f, 0, head);
        Finish(p);
        p.Curve(255, Ink, 23, 10.4f, 24, 8, 26, 7.4f, 0.12f, 0.12f);
        p.Curve(255, Ink, 21.6f, 10.3f, 21.6f, 8, 23, 6.6f, 0.12f, 0.12f);
    }

    static void Dragonfly(PixelPainter p, int tint, int frame)
    {
        const byte farWing = 1, tail = 2, body = 3, wing = 4, head = 5;
        Tones coat = tint switch { 0 => new(0xFF2E7F86, 0xFF3FA0A4, 0xFF63C0BE, 0xFF97DDD6), 1 => Birds[1], _ => Birds[0] };
        float beat = (frame & 1) == 0 ? 1 : 0.5f;
        p.Ellipse(farWing, Glass.Shadow, 20, 12.4f - 4.4f * beat, 2, 5.2f * beat + 0.8f, 0.5f);
        p.Curve(tail, coat, 18, 13.5f, 10, 13.5f, 2, 15, 1.1f, 0.7f);
        for (int i = 0; i < 4; i++) p.Line(0, coat.Shadow, 4 + i * 3.4f, 12, 4 + i * 3.4f, 17, 0.2f, tail);
        p.Ellipse(body, coat, 20.5f, 13.5f, 4, 2.6f);
        p.Ellipse(wing, Glass, 17.5f, 12.4f - 4.4f * beat, 2.2f, 5.4f * beat + 0.8f, -0.3f);
        p.Ellipse(wing, Glass, 14.5f, 12.5f - 4 * beat, 2, 5.6f * beat + 0.8f, -0.75f);
        p.Ellipse(head, coat, 25.6f, 13.2f, 2.6f, 2.5f);
        Eye(p, head, 26.4f, 12.6f, 1.2f);
        Finish(p);
    }

    static void Bat(PixelPainter p, float flap)
    {
        const byte wing = 1, body = 2, ear = 3, head = 4;
        for (int s = -1; s <= 1; s += 2)
        {
            float tip = 12 - flap * 6, knee = 8.5f - flap * 3.5f;
            p.Triangle(wing, Night, 16 + s * 2, 10, 16 + s * 9, knee, 16 + s * 6, 17.5f);
            p.Triangle(wing, Night, 16 + s * 9, knee, 16 + s * 15.2f, tip, 16 + s * 6, 17.5f);
            p.Triangle(wing, Night, 16 + s * 2, 10, 16 + s * 6, 17.5f, 16 + s * 2, 18);
            p.Line(0, Night.High, 16 + s * 9, knee, 16 + s * 6, 17, 0.2f, wing);
            p.Triangle(ear, Night, 16 + s * 0.8f, 8, 16 + s * 4.4f, 8, 16 + s * 3.8f, 2.6f);
        }
        p.Ellipse(body, new Tones(0xFF4A3A4A, 0xFF64506A, 0xFF7F688A, 0xFF9A84A6), 16, 15, 3.5f, 4.8f);
        p.Ellipse(head, new Tones(0xFF4A3A4A, 0xFF64506A, 0xFF7F688A, 0xFF9A84A6), 16, 9.8f, 4.2f, 3.8f);
        for (int s = -1; s <= 1; s += 2) Eye(p, head, 16 + s * 1.8f, 9.4f, 0.95f);
        p.Ellipse(0, 0xFFE59BA6, 16, 11.4f, 0.7f, 0.5f, 0, head);
        Finish(p);
    }

    // ---------------------------------------------------------------- walkers

    static void Penguin(PixelPainter p, float step)
    {
        const byte foot = 1, body = 2, flipper = 3, head = 4;
        float tilt = step * 0.8f;
        p.Ellipse(foot, Beak, 13.6f, 24.4f - Math.Max(0, step), 2.6f, 1.1f);
        p.Ellipse(foot, Beak, 19, 24.4f - Math.Max(0, -step), 2.6f, 1.1f);
        p.Ellipse(body, Slate, 16 + tilt * 0.4f, 16.4f, 6, 7.6f);
        p.Ellipse(0, Cream, 18 + tilt * 0.4f, 17.6f, 4.4f, 6.2f, 0, body);
        p.Curve(flipper, Slate, 13 + tilt * 0.4f, 12.5f, 10.5f, 16, 9 - step, 19.5f, 1.7f, 0.9f);
        p.Ellipse(head, Slate, 16.6f + tilt, 7, 4.8f, 4.5f);
        p.Ellipse(0, Cream, 19 + tilt, 8, 3, 2.9f, 0, head);
        p.Triangle(head, Beak, 20.6f + tilt, 6.8f, 20.6f + tilt, 9.4f, 24.8f + tilt, 8.4f);
        Eye(p, head, 18.8f + tilt, 6.8f);
        p.Ellipse(0, 0xFFF4B7BE, 18 + tilt, 9.2f, 0.9f, 0.6f, 0, head);
        p.Curve(head, Birds[0], 12.6f + tilt, 11, 16.5f + tilt, 12.4f, 20.6f + tilt, 10.8f, 1.1f, 1.1f); // a tiny scarf
        Finish(p);
    }

    static void Bunny(PixelPainter p, int tint, int frame)
    {
        const byte ear = 1, tail = 2, body = 3, leg = 4, head = 5;
        Tones coat = tint switch { 0 => Cream, 1 => Tan, _ => new(0xFF7E808C, 0xFF9C9FAB, 0xFFB8BBC6, 0xFFD3D6DE) };
        float y = frame switch { 0 => 0, 1 => -1.4f, 2 => -2, _ => -0.6f }, reach = frame switch { 1 => 2.4f, 2 => 1, 3 => -1.2f, _ => 0 };
        p.Ellipse(tail, 0xFFFFFFFF, 4.8f, 18 + y, 2.2f, 2.1f);
        p.Ellipse(body, coat, 11.6f, 18.4f + y, 7, 4.9f);
        p.Curve(leg, coat, 8, 20 + y, 8 - reach, 22 + y, 10 - reach * 1.6f, 23.8f + y * 0.6f, 2.6f, 1.2f);
        p.Curve(leg, coat, 16.4f, 20 + y, 17 + reach, 22 + y, 18 + reach * 1.4f, 23.8f + y * 0.7f, 1.6f, 1.1f);
        float lean = reach * 0.8f;
        p.Curve(ear, coat, 19.5f, 12 + y, 18 - lean, 9 + y, 16.6f - lean, 6.2f + y, 1.4f, 1.1f);
        p.Curve(ear, coat, 21.6f, 11.5f + y, 21.2f - lean, 8 + y, 20.2f - lean, 5.4f + y, 1.5f, 1.2f);
        p.Curve(0, 0xFFF4B7BE, 21.4f, 10 + y, 21 - lean, 8 + y, 20.3f - lean, 6.2f + y, 0.6f, 0.5f, ear);
        p.Ellipse(head, coat, 21.6f, 14.8f + y, 4.6f, 4.1f);
        Eye(p, head, 23, 14 + y, 1.05f);
        p.Ellipse(0, 0xFFE59BA6, 25.8f, 15 + y, 0.7f, 0.6f, 0, head);
        p.Ellipse(0, 0xFFF4B7BE, 21.6f, 16.4f + y, 1, 0.6f, 0, head);
        Finish(p);
    }

    static void Duckling(PixelPainter p, float step)
    {
        const byte foot = 1, body = 2, wing = 3, head = 4;
        p.Ellipse(foot, Beak, 12.5f + step * 1.6f, 24.3f - Math.Max(0, step), 2.2f, 1);
        p.Ellipse(foot, Beak, 16.5f - step * 1.6f, 24.3f - Math.Max(0, -step), 2.2f, 1);
        p.Triangle(body, Yellow, 6, 15, 8, 20, 3.4f, 14);
        p.Ellipse(body, Yellow, 13.5f, 18.6f, 7.4f, 5);
        p.Ellipse(wing, Yellow, 11.8f, 18, 3.8f, 2.6f, 0.25f);
        p.Ellipse(head, Yellow, 19.4f, 10.4f + Math.Abs(step) * 0.5f, 4.8f, 4.7f);
        p.Curve(head, Yellow, 18.5f, 6, 19, 4, 20.6f, 3.6f, 0.5f, 0.3f);
        p.Ellipse(head, Beak, 24.8f, 11.8f + Math.Abs(step) * 0.5f, 2.6f, 1.2f);
        Eye(p, head, 20.8f, 9.8f + Math.Abs(step) * 0.5f);
        p.Ellipse(0, 0xFFF7A25E, 19.4f, 12.6f + Math.Abs(step) * 0.5f, 1, 0.6f, 0, head);
        Finish(p);
    }

    static void Squirrel(PixelPainter p, int frame)
    {
        const byte tail = 1, body = 2, leg = 3, ear = 4, head = 5;
        float y = frame switch { 0 => 0, 1 => -1.1f, 2 => -1.5f, _ => -0.5f }, reach = frame switch { 1 => 2, 2 => 0.8f, 3 => -1, _ => 0 };
        p.Curve(tail, Rust, 8.5f, 20 + y, 1.4f - reach * 0.5f, 18 + y, 6.4f, 7.4f + y * 1.4f, 2.4f, 3.5f);
        p.Curve(0, Rust.High, 7, 19 + y, 3.2f, 16.5f + y, 6.8f, 8.2f + y * 1.4f, 0.7f, 1.3f, tail);
        p.Ellipse(body, Rust, 13.5f, 18.4f + y, 6.2f, 4.2f, -0.15f);
        p.Ellipse(0, Cream, 16, 20.4f + y, 4, 1.8f, 0, body);
        p.Curve(leg, Rust, 10, 20 + y, 9 - reach, 22 + y, 11 - reach * 1.4f, 24 + y * 0.5f, 2.2f, 1);
        p.Curve(leg, Rust, 17, 20 + y, 18 + reach, 22 + y, 19.5f + reach * 1.2f, 24 + y * 0.5f, 1.3f, 0.9f);
        p.Triangle(ear, Rust, 18.6f, 11.5f + y, 21.4f, 10.6f + y, 18.4f, 6.6f + y);
        p.Ellipse(head, Rust, 21.4f, 13.8f + y, 4.1f, 3.6f);
        p.Ellipse(0, Cream, 23.2f, 15.4f + y, 2.4f, 1.6f, 0, head);
        p.Ellipse(head, Brown, 26.2f, 17 + y, 1.9f, 2.1f); // carrying an acorn
        p.Box(0, Brown.Shadow, 24, 14.6f + y, 28.4f, 16.2f + y, 0, false, head);
        Eye(p, head, 22.2f, 13 + y);
        Finish(p);
    }

    static void Hedgehog(PixelPainter p, float step)
    {
        const byte foot = 1, spines = 2, face = 3;
        for (int i = 0; i < 3; i++) p.Ellipse(foot, Tan, 8.5f + i * 5.5f + step * (i % 2 == 0 ? 1.1f : -1.1f), 24, 1.6f, 1.2f);
        for (int i = 0; i < 9; i++)
        {
            float a = MathF.PI * (0.98f + i * 0.095f), x = 13 + MathF.Cos(a) * 8.6f, y = 18 + MathF.Sin(a) * 8;
            p.Triangle(spines, Brown, x - 1.6f, y + 1.4f, x + 1.6f, y + 1.4f, x + MathF.Cos(a) * 2.6f, y + MathF.Sin(a) * 2.8f);
        }
        p.Ellipse(spines, Brown, 13, 18, 9.4f, 6.4f);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 5; i++)
                p.Line(0, Brown.High, 6 + i * 3.4f + row % 2 * 1.5f, 14 + row * 2.8f, 4.9f + i * 3.4f + row % 2 * 1.5f, 12.7f + row * 2.8f, 0.2f, spines);
        p.Ellipse(face, Tan, 21.4f, 19.6f, 4.6f, 3.8f);
        p.Triangle(face, Tan, 23.6f, 17, 23.6f, 22.6f, 29.4f, 20.6f);
        p.Ellipse(face, Ink, 28.8f, 20.5f, 1, 0.9f);
        p.Ellipse(face, Tan, 18.6f, 16, 1.6f, 1.5f);
        Eye(p, face, 23, 18.6f);
        p.Ellipse(0, 0xFFF0A58C, 21.4f, 21, 1, 0.6f, 0, face);
        Finish(p);
    }

    static void Snail(PixelPainter p, int tint, int frame)
    {
        const byte body = 1, shell = 2;
        Tones coil = tint switch { 0 => Rust, 1 => Wings[1], _ => Birds[1] };
        float ripple = frame switch { 0 => 0, 1 => 0.7f, 2 => 1.1f, _ => 0.6f };
        p.Curve(body, Tan, 3 - ripple, 24, 13, 24.2f, 23 + ripple, 23.4f, 1, 1.8f);
        p.Curve(body, Tan, 21 + ripple, 23.4f, 25 + ripple, 22, 25 + ripple, 16.5f, 2, 1.7f);
        p.Curve(body, Tan, 24.6f + ripple, 15.4f, 24.4f + ripple, 12, 23.4f + ripple, 10.4f, 0.4f, 0.4f);
        p.Curve(body, Tan, 26 + ripple, 15.4f, 27 + ripple, 12, 28.4f + ripple, 10.8f, 0.4f, 0.4f);
        p.Ellipse(body, Ink, 23.4f + ripple, 10, 0.9f, 0.9f);
        p.Ellipse(body, Ink, 28.6f + ripple, 10.4f, 0.9f, 0.9f);
        p.Curve(0, Ink, 25.4f + ripple, 18, 26.2f + ripple, 18.8f, 27 + ripple, 17.8f, 0.12f, 0.12f, body);
        p.Ellipse(shell, coil, 12.5f, 16, 8, 7.4f);
        p.Curve(0, coil.Shadow, 19, 18, 17, 7, 8.5f, 12, 0.5f, 0.5f, shell);
        p.Curve(0, coil.Shadow, 8.5f, 12, 5.5f, 20.5f, 13.5f, 20, 0.5f, 0.5f, shell);
        p.Curve(0, coil.Shadow, 13.5f, 20, 18, 15.5f, 12.4f, 14.6f, 0.5f, 0.4f, shell);
        Finish(p);
    }

    static void Froglet(PixelPainter p, int frame)
    {
        const byte far = 1, body = 2, leg = 3, eye = 4;
        float y = frame switch { 0 => 0, 1 => -4.6f, 2 => -6.6f, _ => -2.4f }, kick = frame switch { 1 => 4.6f, 2 => 3, 3 => 0.8f, _ => 0 };
        p.Curve(far, Green, 18, 20 + y, 20 + kick * 0.3f, 22 + y, 21 + kick * 0.4f, 24.2f + y * 0.8f, 1.4f, 0.9f);
        p.Ellipse(body, Green, 14.5f, 18.2f + y, 7.8f, 5, -0.22f);
        p.Ellipse(0, Cream, 17.4f, 20.4f + y, 5, 2.2f, -0.2f, body);
        p.Curve(leg, Green, 10, 19 + y, 6 - kick * 0.4f, 17.5f + y + kick * 0.5f, 8.5f - kick * 1.1f, 23.8f + y * 0.35f, 2.7f, 1.2f);
        p.Ellipse(leg, Green, 10 - kick * 1.2f, 24 + y * 0.35f, 2.9f, 0.9f);
        p.Ellipse(eye, Green, 18.6f, 12.4f + y, 2.6f, 2.6f);
        Eye(p, eye, 19.2f, 12.2f + y, 1.3f);
        p.Curve(0, Ink, 17.5f, 17.4f + y, 20, 18.4f + y, 22, 16.4f + y, 0.12f, 0.12f, body);
        Finish(p);
    }
}
