namespace CozyDesk.Core;

/// <summary>
/// The companions redrawn with far more pixels, for when they are shown large. Coordinates use the same
/// 20 by 22 space as <see cref="CompanionArt"/>, so size and position match the small versions.
/// </summary>
public static class DetailedArt
{
    const uint Ink = 0xFF33262B;
    static readonly Tones Fur = new(0xFF6C7285, 0xFF8E95A6, 0xFFA6ADBC, 0xFFC0C6D2);
    static readonly Tones Stripe = new(0xFF515769, 0xFF636A7D, 0xFF737A8D, 0xFF848B9D);
    static readonly Tones Cream = new(0xFFD9C9BD, 0xFFF3E8DC, 0xFFFFF9F0, 0xFFFFFFFF);
    static readonly Tones Pink = new(0xFFC97F8C, 0xFFE59BA6, 0xFFF4B7BE, 0xFFFBD0D4);
    static readonly Tones Orange = new(0xFFB9552A, 0xFFDF7836, 0xFFF0944A, 0xFFFBB470);
    static readonly Tones Brown = new(0xFF3A2528, 0xFF4E3231, 0xFF64423C, 0xFF7B544A);
    static readonly Tones China = new(0xFFC2AE98, 0xFFE4D5BF, 0xFFF6ECDB, 0xFFFFFDF6);
    static readonly Tones Coffee = new(0xFF4A2A1E, 0xFF6B3F2A, 0xFF845236, 0xFF9C6745);

    static readonly Tones Rust = new(0xFF8A3620, 0xFFB44F2B, 0xFFCF6A3C, 0xFFE38A57);
    static readonly Tones Honey = new(0xFFB97A45, 0xFFDB9C60, 0xFFECB57C, 0xFFF7CE9E);
    static readonly Tones Feather = new(0xFF5E4030, 0xFF80593F, 0xFF9C7152, 0xFFB98D6B);
    static readonly Tones Wing = new(0xFF45302A, 0xFF614334, 0xFF795640, 0xFF926C52);

    static readonly Tones Leaf = new(0xFF4C7A3A, 0xFF679B4C, 0xFF86B865, 0xFFAAD388);
    static readonly Tones Capy = new(0xFF7A5238, 0xFF9C6C48, 0xFFB5845C, 0xFFCC9F76);
    static readonly Tones Yuzu = new(0xFFD98A1E, 0xFFF2A935, 0xFFFFC457, 0xFFFFE08C);

    /// <param name="time">Animation clock in <see cref="CompanionArt.TicksPerSecond"/> units; may be fractional.</param>
    public static void Compose(Span<uint> pixels, int width, int height, CompanionKind kind, Weather weather, float time, float pettedAt, bool night = false, bool eyesShut = false, bool up = false, bool asleep = false, bool heart = true, bool bare = false)
    {
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        pixels[..(width * height)].Clear();
        var p = new PixelPainter(pixels, parts, width, height, width / (float)CompanionArt.Width);

        float since = time - pettedAt;
        bool petted = since is >= 0 and < 10, rain = weather == Weather.Rain;
        bool playful = weather is Weather.Snow or Weather.Sakura or Weather.Autumn;
        float breath = MathF.Sin(time * 0.6f);
        bool blink = eyesShut || time % 27 < 1;

        switch (kind)
        {
            case CompanionKind.Cat when rain && !petted && !up:
                CatAsleep(p, breath, time, bare);
                break;
            case CompanionKind.Cat:
                float play = time % 60 - 40;
                bool swat = playful && play is >= 0 and < 14;
                CatSitting(p, breath, time, swat ? play : -1, blink || petted);
                if (swat && !bare) Drifter(p, weather, play);
                break;
            case CompanionKind.Fox:
                bool awake = up || !rain && !asleep && (petted || (playful && time % 80 < 18));
                Fox(p, breath, time, awake, blink, bare);
                break;
            case CompanionKind.RedPanda:
                RedPanda(p, breath, time, petted || up, bare);
                break;
            case CompanionKind.Frog:
                Frog(p, breath, time, rain, blink || petted);
                break;
            case CompanionKind.Capybara:
                Capybara(p, breath, time, blink || petted || rain || time % 70 > 48);
                break;
            case CompanionKind.Owl:
                Owl(p, breath, time, (night && !asleep) || petted || up, petted, blink, bare);
                break;
            default:
                Mug(p, time, blink || petted, weather is Weather.Rain or Weather.Snow, bare);
                break;
        }
        if (bare) return;
        if (asleep && kind is (CompanionKind.Frog or CompanionKind.Capybara or CompanionKind.Mug)) Snore(p, 14, time);
        if (petted && heart) Heart(p, 13.5f + MathF.Sin(since * 0.9f) * 0.5f, 5.5f - since * 0.35f);
    }

    static void CatSitting(PixelPainter p, float breath, float time, float swat, bool eyesShut)
    {
        const byte tail = 1, body = 2, haunch = 3, leg = 4, ear = 5, head = 6;
        float sway = MathF.Sin(time * 0.35f), b = breath * 0.12f;

        p.Curve(tail, Fur, 14.2f, 20, 19.6f, 20.6f, 17.6f + sway * 0.7f, 12.6f, 1.15f, 0.95f);
        p.Curve(0, Stripe, 18.2f, 16.4f, 18.1f, 15, 17.6f + sway * 0.7f, 12.4f, 0.5f, 1.1f, tail);
        p.Curve(body, Fur, 8, 14.5f - b, 10.6f, 14.8f, 11.4f, 18.6f, 3.7f, 2.9f);
        for (int i = 0; i < 3; i++)
            p.Curve(0, Stripe, 10.4f + i * 1.15f, 11 + i * 0.95f, 11 + i, 13 + i * 0.8f, 10.2f + i, 14.2f + i * 0.8f, 0.42f, 0.12f, body);
        p.Ellipse(0, Cream, 7, 15.7f - b, 2.2f, 3.1f, 0.1f, body);
        p.Ellipse(haunch, Fur, 12.5f, 18.4f, 3.1f, 2.9f);
        p.Ellipse(haunch, Cream, 10.9f, 20.6f, 2, 0.75f);

        p.Curve(leg, Fur, 8.6f, 16.5f, 8.7f, 18.5f, 8.6f, 20.4f, 1.15f, 0.95f);
        p.Ellipse(leg, Cream, 8.3f, 20.6f, 1.35f, 0.75f);
        if (swat >= 0)
        {
            float lift = 0.5f + 0.5f * MathF.Sin(swat * 1.6f);
            p.Curve(leg, Fur, 6, 16, 2.6f, 16.6f, 1.9f, 12.4f - lift * 2.6f, 1.15f, 0.95f);
            p.Ellipse(leg, Cream, 1.9f, 11.9f - lift * 2.6f, 1.1f, 1);
        }
        else
        {
            p.Curve(leg, Fur, 5.9f, 16.5f, 5.8f, 18.5f, 5.8f, 20.4f, 1.15f, 0.95f);
            p.Ellipse(leg, Cream, 5.5f, 20.6f, 1.35f, 0.75f);
        }

        float y = -b * 1.5f, twitch = time % 34 < 2 ? 0.5f : 0;
        p.Triangle(ear, Fur, 2.7f, 10 + y, 3 - twitch, 5.5f + y, 6.4f, 7.6f + y);
        p.Triangle(ear, Fur, 7.6f, 7.6f + y, 11, 5.5f + y, 11.3f, 10 + y);
        p.Triangle(0, Pink, 3.5f, 9 + y, 3.6f - twitch, 6.8f + y, 5.5f, 8 + y, ear);
        p.Triangle(0, Pink, 8.5f, 8 + y, 10.4f, 6.8f + y, 10.5f, 9 + y, ear);
        p.Ellipse(head, Fur, 7, 10.7f + y, 4.7f, 3.75f);
        p.Curve(0, Stripe, 7, 6.8f + y, 7, 7.6f + y, 7, 8.7f + y, 0.4f, 0.15f, head);
        p.Curve(0, Stripe, 5.6f, 7 + y, 5.7f, 7.7f + y, 5.9f, 8.4f + y, 0.35f, 0.12f, head);
        p.Curve(0, Stripe, 8.4f, 7 + y, 8.3f, 7.7f + y, 8.1f, 8.4f + y, 0.35f, 0.12f, head);
        for (int s = -1; s <= 1; s += 2)
        {
            p.Line(0, Stripe, 7 + s * 4.7f, 10.9f + y, 7 + s * 3.7f, 11 + y, 0.2f, head);
            p.Ellipse(0, Cream, 7 + s * 1.05f, 12.5f + y, 1.6f, 1.3f, 0, head);
        }
        p.Ellipse(0, Cream, 7, 13.5f + y, 1.5f, 0.9f, 0, head);
        Eyes(p, head, 7, 10.6f + y, 2.15f, 0.85f, 0xFFB9CF6A, eyesShut);
        Muzzle(p, head, 7, 12 + y);

        p.SeparateParts();
        p.Outline(Ink);
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 2; i++)
                p.Line(255, 0xFFF3E8DC, 7 + s * 3, 12.3f + i * 0.7f + y, 7 + s * 5.9f, 11.9f + i * 1.2f + y, 0);
    }

    static void CatAsleep(PixelPainter p, float breath, float time, bool bare)
    {
        const byte body = 1, tail = 2, ear = 3, head = 4;
        float b = breath * 0.22f;
        p.Ellipse(body, Fur, 10.8f, 17.2f - b / 2, 7.6f, 4.1f + b / 2);
        for (int i = 0; i < 4; i++)
            p.Curve(0, Stripe, 9 + i * 1.9f, 12.8f - b, 9.7f + i * 1.9f, 14.4f, 9.4f + i * 2, 16, 0.5f, 0.15f, body);
        p.Curve(tail, Fur, 17.4f, 17, 18.3f, 21.4f, 9.6f, 20.3f, 1.35f, 1.1f);
        p.Curve(0, Stripe, 12.6f, 19, 12.4f, 20.3f, 12.4f, 21.6f, 0.4f, 0.4f, tail);
        p.Curve(0, Stripe, 15.2f, 18.6f, 15.1f, 20, 15.4f, 21.4f, 0.4f, 0.4f, tail);
        p.Triangle(ear, Fur, 1.9f, 16.6f, 2.2f, 12.9f, 5, 14.8f);
        p.Triangle(ear, Fur, 5.4f, 14.6f, 8.6f, 13.2f, 8.4f, 17);
        p.Triangle(0, Pink, 2.6f, 15.8f, 2.8f, 14.1f, 4.3f, 15.1f, ear);
        p.Triangle(0, Pink, 6.3f, 15, 8, 14.2f, 7.8f, 16.2f, ear);
        p.Ellipse(head, Fur, 5.2f, 17.9f, 4, 3.2f);
        p.Curve(0, Stripe, 5.2f, 14.6f, 5.2f, 15.4f, 5.2f, 16.2f, 0.38f, 0.12f, head);
        p.Curve(0, Stripe, 4, 14.8f, 4.1f, 15.4f, 4.3f, 16, 0.32f, 0.12f, head);
        p.Curve(0, Stripe, 6.4f, 14.8f, 6.3f, 15.4f, 6.1f, 16, 0.32f, 0.12f, head);
        for (int s = -1; s <= 1; s += 2) p.Ellipse(0, Cream, 5.2f + s * 0.9f, 19.5f, 1.4f, 1.1f, 0, head);
        Eyes(p, head, 5.2f, 17.9f, 1.9f, 0.75f, 0, true);
        Muzzle(p, head, 5.2f, 19.1f);
        p.SeparateParts();
        p.Outline(Ink);
        if (!bare) Snore(p, 8.5f, time);
    }

    static void Fox(PixelPainter p, float breath, float time, bool awake, bool blink, bool bare)
    {
        const byte body = 1, tail = 2, ear = 3, head = 4;
        float b = breath * 0.22f, up = awake ? -1.1f : 0, twitch = awake && time % 9 < 2 ? 0.4f : 0;
        p.Ellipse(body, Orange, 11, 17 - b / 2, 7.2f, 4.2f + b / 2);
        p.Ellipse(0, Cream, 7, 20.2f, 3.2f, 1.8f, 0, body);

        // The big brush of a tail sweeps round the front and ends in white.
        p.Curve(tail, Orange, 17, 15.6f, 20, 21.4f, 9.2f, 19.8f, 1.7f, 1.65f);
        p.Curve(0, Cream, 10.8f, 19.9f, 9.6f, 19.8f, 8, 19.8f, 2, 1.5f, tail);
        for (int i = 0; i < 4; i++)
            p.Line(0, 0xFFC9642F, 12.6f + i * 1.3f, 19.4f + (i & 1) * 0.6f, 14 + i * 1.2f, 19.8f + (i & 1) * 0.5f, 0.12f, tail);

        p.Triangle(ear, Orange, 1, 16.4f + up, 0.9f - twitch, 11.6f + up, 4.4f, 14.4f + up);
        p.Triangle(ear, Orange, 5, 14.2f + up, 8.3f + twitch, 11.8f + up, 8.4f, 16.6f + up);
        p.Triangle(0, Brown, 0.4f - twitch, 13.2f + up, 0.9f - twitch, 11.2f + up, 2.5f, 13 + up, ear);
        p.Triangle(0, Brown, 6.8f, 13 + up, 8.4f + twitch, 11.4f + up, 8.8f, 13.4f + up, ear);
        p.Triangle(0, Cream, 1.8f, 15.6f + up, 1.8f, 13.9f + up, 3.4f, 15 + up, ear);
        p.Triangle(0, Cream, 6, 15 + up, 7.6f, 13.9f + up, 7.5f, 15.8f + up, ear);
        p.Ellipse(head, Orange, 4.7f, 17.2f + up, 4, 3.1f);
        p.Ellipse(head, Orange, 4.6f, 19.2f + up, 2.2f, 1.8f);
        for (int s = -1; s <= 1; s += 2) p.Ellipse(0, Cream, 4.6f + s * 2.4f, 19.2f + up, 1.9f, 1.75f, s * 0.5f, head);
        p.Ellipse(0, Cream, 4.6f, 20.2f + up, 1.5f, 0.95f, 0, head);
        Eyes(p, head, 4.7f, 17.3f + up, 1.95f, 0.72f, 0xFFE9B44C, !awake || blink);
        p.Ellipse(0, Ink, 4.6f, 19.6f + up, 0.62f, 0.45f, 0, head);
        p.Ellipse(0, 0xFF8D7B80, 4.4f, 19.45f + up, 0.18f, 0.14f, 0, head);
        p.SeparateParts();
        p.Outline(Ink);
        if (!awake && !bare) Snore(p, 8, time);
    }

    static void RedPanda(PixelPainter p, float breath, float time, bool awake, bool bare)
    {
        const byte body = 1, tail = 2, paw = 3, ear = 4, head = 5;
        float b = breath * 0.24f, up = awake ? -1 : 0;
        p.Ellipse(body, Rust, 11.6f, 16.9f - b / 2, 7.2f, 4.5f + b / 2);

        // A thick ringed tail wrapped round the front, like a scarf.
        p.Curve(tail, Rust, 17.2f, 15.2f, 20.6f, 21.6f, 8.4f, 19.9f, 1.75f, 1.6f);
        for (int i = 0; i < 4; i++) p.Curve(0, Honey, 9.6f + i * 2.5f, 17.6f, 9.1f + i * 2.5f, 19.8f, 9.6f + i * 2.5f, 22, 0.55f, 0.55f, tail);
        p.Ellipse(paw, Brown, 8.2f, 20.9f, 1.9f, 0.9f);

        for (int s = -1; s <= 1; s += 2)
        {
            p.Ellipse(ear, Cream, 5.2f + s * 3.7f, 14.1f + up, 1.75f, 1.7f, s * 0.4f);
            p.Ellipse(0, Brown, 5.2f + s * 3.6f, 14.4f + up, 0.95f, 0.95f, 0, ear);
        }
        p.Ellipse(head, Rust, 5.2f, 17.3f + up, 4.6f, 3.6f);
        for (int s = -1; s <= 1; s += 2)
        {
            p.Ellipse(0, Cream, 5.2f + s * 2.2f, 15.6f + up, 1.05f, 0.62f, s * 0.35f, head); // brows
            p.Ellipse(0, Cream, 5.2f + s * 3.5f, 18.4f + up, 1.35f, 1.5f, 0, head);
            p.Curve(0, new Tones(0xFF8A3620, 0xFF8A3620, 0xFF9C4226, 0xFF9C4226), 5.2f + s * 2, 17.8f + up, 5.2f + s * 2.4f, 19.4f + up, 5.2f + s * 2.6f, 21 + up, 0.5f, 0.65f, head); // tear marks
        }
        p.Ellipse(0, Cream, 5.2f, 19.4f + up, 1.75f, 1.35f, 0, head);
        Eyes(p, head, 5.2f, 17.1f + up, 2, 0.75f, 0xFF7A4A30, !awake);
        p.Ellipse(0, Ink, 5.2f, 18.7f + up, 0.68f, 0.48f, 0, head);
        p.Ellipse(0, 0xFF8D7B80, 5, 18.5f + up, 0.2f, 0.15f, 0, head);
        p.Curve(0, Ink, 4.4f, 19.8f + up, 5.2f, 20.4f + up, 6, 19.8f + up, 0.09f, 0.09f, head);
        p.SeparateParts();
        p.Outline(Ink);
        if (!awake && !bare) Snore(p, 9, time);
    }

    static void Owl(PixelPainter p, float breath, float time, bool awake, bool excited, bool blink, bool bare)
    {
        const byte feet = 1, body = 2, wing = 3, tuft = 4, head = 5;
        const float cx = 9;
        float b = breath * 0.14f, sink = awake ? 0 : 0.7f, y = sink - b;
        // Awake it looks about: ahead, then left, then right.
        float look = awake && !excited ? (time % 48) switch { < 24 => 0, < 34 => -1, < 38 => 0, _ => 1 } : 0;
        float flap = excited || (awake && time % 90 > 78) ? 0.5f + 0.5f * MathF.Sin(time * 2.4f) : 0;

        for (int s = -1; s <= 1; s += 2)
            for (int i = -1; i <= 1; i++) p.Ellipse(feet, new Tones(0xFFC07A28, 0xFFE0962F, 0xFFF0AD49, 0xFFFFC873), cx + s * 2.1f + i * 0.75f, 21, 0.5f, 0.75f);
        p.Ellipse(body, Feather, cx, 15.6f + y * 0.5f, 5.3f, 5.5f);
        p.Ellipse(0, Cream, cx, 16.8f + y * 0.5f, 3.8f, 4.5f, 0, body);
        for (int row = 0; row < 4; row++)
            for (int i = 0; i < 3 + row % 2; i++)
            {
                float x = cx + (i - (2 + row % 2) / 2f) * 1.9f, top = 14.6f + row * 1.4f + y * 0.5f;
                p.Curve(0, 0xFFB08A6A, x - 0.5f, top, x, top + 0.75f, x + 0.5f, top, 0.16f, 0.16f, body);
            }
        for (int s = -1; s <= 1; s += 2)
        {
            float out1 = flap * 3.6f, lift = flap * 4.5f;
            p.Curve(wing, Wing, cx + s * 4.5f, 12.6f + y, cx + s * (6.6f + out1), 14.8f + y - lift * 0.5f, cx + s * (4.7f + out1 * 1.1f), 19 + y - lift, 1.35f, 0.6f);
            p.Curve(0, Feather, cx + s * 4.9f, 13.4f + y, cx + s * (6.1f + out1), 15.2f + y - lift * 0.5f, cx + s * (5 + out1), 17.4f + y - lift, 0.22f, 0.15f, wing);
        }

        float hx = cx + look * 0.6f;
        p.Triangle(tuft, Wing, hx - 5, 9.6f + y, hx - 4.9f, 5.2f + y, hx - 1.8f, 7.6f + y);
        p.Triangle(tuft, Wing, hx + 1.8f, 7.6f + y, hx + 4.9f, 5.2f + y, hx + 5, 9.6f + y);
        p.Ellipse(head, Feather, hx, 10.3f + y, 5.2f, 3.9f);
        for (int s = -1; s <= 1; s += 2)
        {
            p.Ellipse(0, Cream, hx + look * 0.5f + s * 2.15f, 10.5f + y, 2.2f, 2.35f, 0, head);
            p.Line(0, Wing, hx + look * 0.5f + s * 0.5f, 8.7f + y, hx + look * 0.5f + s * 3.4f, 7.5f + y, 0.4f, head);
        }
        Eyes(p, head, hx + look * 0.7f, 10.5f + y, 2.05f, 1.2f, 0xFFF7C948, !awake || blink);
        p.Triangle(0, new Tones(0xFFC07A28, 0xFFE0962F, 0xFFFFC25E, 0xFFFFC25E), hx + look * 0.8f - 0.7f, 11.2f + y, hx + look * 0.8f + 0.7f, 11.2f + y, hx + look * 0.8f, 12.9f + y, head);
        p.SeparateParts();
        p.Outline(Ink);
        if (!awake && !bare) Snore(p, 14.6f, time);
    }

    static void Frog(PixelPainter p, float breath, float time, bool rain, bool eyesShut)
    {
        const byte stem = 1, back = 2, body = 3, foot = 4, eye = 5, hand = 6, leaf = 7;
        float b = breath * 0.16f, y = -b, throat = 0.5f + 0.5f * MathF.Sin(time * 1.3f), sway = MathF.Sin(time * 0.4f) * 0.4f;
        if (rain) p.Curve(stem, Leaf.Shadow, 16.6f, 19, 17.2f, 12, 10 + sway, 4, 0.34f, 0.3f);
        for (int s = -1; s <= 1; s += 2) p.Ellipse(back, Leaf, 9 + s * 5, 18.4f, 2.9f, 2.7f, s * 0.5f);
        p.Ellipse(body, Leaf, 9, 15.6f + y * 0.5f, 5.9f, 5.2f + b * 0.5f);
        p.Ellipse(0, Cream, 9, 18.6f + y * 0.5f, 4, 2.9f + throat * 0.4f, 0, body);
        for (int s = -1; s <= 1; s += 2)
        {
            p.Ellipse(foot, Leaf, 9 + s * 5.2f, 20.7f, 2.5f, 0.85f);
            p.Curve(foot, Leaf, 9 + s * 2.9f, 17.8f, 9 + s * 3, 19.6f, 9 + s * 2.4f, 20.7f, 0.85f, 0.75f);
            p.Ellipse(eye, Leaf, 9 + s * 3.2f, 10.6f + y, 2.15f, 2.1f);
            p.Ellipse(0, 0xFFF2A07A, 9 + s * 4.2f, 14.6f + y, 1, 0.6f, 0, body);
        }
        Eyes(p, eye, 9, 10.5f + y, 3.2f, 1.2f, 0xFFF2CB57, eyesShut);
        p.Curve(0, Ink, 5.6f, 14 + y, 9, 16.4f + y, 12.4f, 14 + y, 0.13f, 0.13f, body);
        p.Ellipse(0, Leaf.Shadow, 8.5f, 12.6f + y, 0.2f, 0.16f, 0, body);
        p.Ellipse(0, Leaf.Shadow, 9.5f, 12.6f + y, 0.2f, 0.16f, 0, body);
        if (rain)
        {
            p.Curve(hand, Leaf, 13.4f, 16.4f + y, 15.6f, 17.2f + y, 16.8f, 15.6f + y, 0.9f, 0.8f);
            // The umbrella is a leaf, tipped a little from side to side.
            p.Ellipse(leaf, Leaf, 10 + sway, 5.4f, 9, 3.4f, 0.06f * sway);
            p.Ellipse(0, 0xFF3E6A30, 10 + sway, 8.3f, 8, 1.3f, 0, leaf);
            for (int i = -3; i <= 3; i++) p.Line(0, Leaf.High, 10 + sway, 3, 10 + sway + i * 2.8f, 8, 0.1f, leaf);
        }
        p.SeparateParts();
        p.Outline(0xFF2B3A24);
        if (!rain) return;
        for (int i = 0; i < 3; i++)
        {
            float fall = (time * 0.22f + i * 0.37f) % 1;
            p.Ellipse(255, 0xFFA9CDEB, 2.2f + i * 7.6f + sway, 8.6f + fall * 5, 0.26f, 0.5f);
        }
    }

    static void Capybara(PixelPainter p, float breath, float time, bool eyesShut)
    {
        const byte far = 1, body = 2, leg = 3, ear = 4, head = 5, fruit = 6;
        float b = breath * 0.16f, y = -b * 0.6f, flick = time % 41 < 2 ? 0.35f : 0;
        p.Curve(far, Capy.Shadow, 8.4f, 18, 8.6f, 19.6f, 8.4f, 20.6f, 1.1f, 1);
        p.Curve(far, Capy.Shadow, 15.2f, 18, 15.4f, 19.6f, 15.2f, 20.6f, 1.2f, 1);
        p.Ellipse(body, Capy, 12.2f, 15.4f + y * 0.5f, 7.2f, 4.9f + b * 0.5f);
        for (int i = 0; i < 5; i++) p.Line(0, Capy.Shadow, 9 + i * 1.9f, 12.6f + i % 2 * 1.6f, 9.9f + i * 1.9f, 13 + i % 2 * 1.6f, 0.1f, body);
        p.Curve(leg, Capy, 10.6f, 18.4f, 10.7f, 19.8f, 10.4f, 20.7f, 1.35f, 1.1f);
        p.Curve(leg, Capy, 17.2f, 17.8f, 17.8f, 19.6f, 17.4f, 20.7f, 1.6f, 1.15f);
        p.Ellipse(0, Capy.Shadow, 10.3f, 21, 1.2f, 0.5f, 0, leg);
        p.Ellipse(0, Capy.Shadow, 17.3f, 21, 1.2f, 0.5f, 0, leg);

        p.Ellipse(ear, Capy, 9.4f + flick, 7.7f + y, 1.15f, 1.2f);
        p.Ellipse(0, Capy.Shadow, 9.3f + flick, 7.9f + y, 0.55f, 0.65f, 0, ear);
        p.Box(head, Capy, 1.3f, 8.4f + y, 11.2f, 15.6f + y, 3.2f);
        p.Ellipse(0, new Tones(0xFF5E3E2C, 0xFF6F4A34, 0xFF80573E, 0xFF80573E), 2.4f, 12.4f + y, 2.2f, 2.9f, 0, head); // the big soft nose
        p.Ellipse(0, Ink, 1.9f, 11.2f + y, 0.4f, 0.32f, 0, head);
        p.Curve(0, Ink, 2, 14 + y, 3.4f, 14.7f + y, 4.8f, 13.9f + y, 0.1f, 0.1f, head);
        if (eyesShut) p.Curve(0, Ink, 6.1f, 10.8f + y, 7, 11.4f + y, 7.9f, 10.8f + y, 0.14f, 0.14f, head);
        else
        {
            p.Ellipse(0, Ink, 7, 10.9f + y, 0.72f, 0.8f, 0, head);
            p.Ellipse(0, 0xFFFFFFFF, 6.75f, 10.55f + y, 0.25f, 0.25f, 0, head);
        }
        p.Ellipse(0, 0xFFD98F78, 7.6f, 13.2f + y, 0.95f, 0.55f, 0, head);

        // Nothing troubles a capybara, so the yuzu stays put.
        p.Ellipse(fruit, Yuzu, 5.6f, 6.6f + y, 2.2f, 2);
        p.Ellipse(fruit, Leaf, 6.7f, 4.5f + y, 1.1f, 0.5f, -0.4f);
        p.SeparateParts();
        p.Outline(Ink);
    }

    static void Mug(PixelPainter p, float time, bool eyesShut, bool cold, bool bare)
    {
        const byte saucer = 1, handle = 2, cup = 3, rim = 4;
        const uint milk = 0xFFEBD3B4;
        p.Ellipse(saucer, China, 8, 20.6f, 7.4f, 0.85f);
        p.Ring(handle, China, 14.2f, 14.6f, 3.2f, 1.75f);
        p.Box(cup, China, 2.2f, 9.6f, 13.6f, 20.4f, 3, true);
        p.Box(0, 0xFFD98E73, 2, 17.9f, 14, 18.6f, 0, false, cup);
        p.Ellipse(rim, China, 7.9f, 9.7f, 5.7f, 1.75f);
        p.Ellipse(0, Coffee, 7.9f, 9.9f, 4.9f, 1.25f, 0, rim);
        p.Ellipse(0, milk, 7.3f, 9.8f, 0.95f, 0.42f, 0.3f, rim); // latte-art heart
        p.Ellipse(0, milk, 8.5f, 9.8f, 0.95f, 0.42f, -0.3f, rim);
        p.Ellipse(0, milk, 7.9f, 10.25f, 0.6f, 0.4f, 0, rim);
        Eyes(p, cup, 7.9f, 14.2f, 2.1f, 0.72f, 0xFF5B3A33, eyesShut);
        for (int s = -1; s <= 1; s += 2) p.Ellipse(0, 0xFFF2A9A4, 7.9f + s * 3.5f, 15.7f, 0.95f, 0.55f, 0, cup);
        p.Curve(0, Ink, 7.1f, 15.6f, 7.9f, 16.6f, 8.7f, 15.6f, 0.12f, 0.12f, cup);
        p.SeparateParts();
        p.Outline(0xFF4A2C2A);

        if (bare) return;
        int plumes = cold ? 3 : 2;
        for (int i = 0; i < plumes; i++)
            for (int k = 0; k < 9; k++)
            {
                if ((k + i) % 3 == 2) continue;
                float rise = (time * 0.16f + i * 1.7f + k) % 9, x = 7.9f + (i - (plumes - 1) / 2f) * 3 + MathF.Sin(rise * 0.9f + i * 2) * 0.7f;
                p.Mist(x, 8 - rise * 0.85f, 0.62f - rise * 0.035f, (uint)(175 - rise * 15));
            }
    }

    static void Eyes(PixelPainter p, byte on, float cx, float cy, float apart, float size, uint iris, bool shut)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            float x = cx + s * apart;
            if (shut)
            {
                p.Curve(0, Ink, x - size, cy, x, cy + size * 1.1f, x + size, cy, 0.13f, 0.13f, on);
                continue;
            }
            p.Ellipse(0, Ink, x, cy, size, size * 1.2f, 0, on);
            p.Ellipse(0, iris, x, cy + size * 0.25f, size * 0.72f, size * 0.85f, 0, on);
            p.Ellipse(0, Ink, x, cy + size * 0.1f, size * 0.42f, size * 0.85f, 0, on);
            p.Ellipse(0, 0xFFFFFFFF, x - size * 0.3f, cy - size * 0.45f, size * 0.3f, size * 0.3f, 0, on);
        }
    }

    static void Muzzle(PixelPainter p, byte on, float x, float y)
    {
        p.Triangle(0, Pink, x - 0.65f, y - 0.35f, x + 0.65f, y - 0.35f, x, y + 0.45f, on);
        p.Curve(0, Ink, x, y + 0.4f, x - 0.1f, y + 1.2f, x - 0.95f, y + 0.95f, 0.09f, 0.09f, on);
        p.Curve(0, Ink, x, y + 0.4f, x + 0.1f, y + 1.2f, x + 0.95f, y + 0.95f, 0.09f, 0.09f, on);
    }

    static void Snore(PixelPainter p, float x, float time)
    {
        const uint ink = 0xFFB9C7E8;
        for (int i = 0; i < 2; i++)
        {
            float t = (time * 0.12f + i * 1.5f) % 3, s = (0.5f + t * 0.3f) * 1.6f, left = x + t * 1.2f, top = 11 - t * 2.6f;
            if (t > 2.7f) continue;
            p.Line(255, ink, left, top, left + s, top, 0.16f);
            p.Line(255, ink, left + s, top, left, top + s, 0.16f);
            p.Line(255, ink, left, top + s, left + s, top + s, 0.16f);
        }
    }

    static void Drifter(PixelPainter p, Weather weather, float step)
    {
        float x = 2.4f + MathF.Sin(step * 0.8f) * 0.9f, y = 1.4f + step * 0.42f;
        if (weather == Weather.Snow)
            for (int i = 0; i < 3; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.PI / 3 + step * 0.1f);
                p.Line(255, 0xFFFFFFFF, x - cos * 1.2f, y - sin * 1.2f, x + cos * 1.2f, y + sin * 1.2f, 0.16f);
            }
        else
            p.Ellipse(255, weather == Weather.Sakura ? Pink : new Tones(0xFFB5501F, 0xFFD9772B, 0xFFEE9A3E, 0xFFF8BC5E), x, y, 1.3f, 0.75f, step * 0.4f);
    }

    static void Heart(PixelPainter p, float x, float y)
    {
        Tones red = new(0xFFC23B55, 0xFFE8546A, 0xFFF57C8D, 0xFFFFB3BD);
        p.Ellipse(255, red, x - 0.85f, y, 1.05f, 1);
        p.Ellipse(255, red, x + 0.85f, y, 1.05f, 1);
        p.Triangle(255, red, x - 1.75f, y + 0.45f, x + 1.75f, y + 0.45f, x, y + 2.4f);
    }
}
