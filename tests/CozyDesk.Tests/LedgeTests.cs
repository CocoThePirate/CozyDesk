using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class LedgeTests
{
    const int W = 1200, H = 230;

    /// <summary>The bottom of a pretend window.</summary>
    sealed class Picture
    {
        public readonly uint[] Px = new uint[W * H];
        public Picture(uint background) => Array.Fill(Px, background);
        public Picture Box(int left, int top, int right, int bottom, uint colour)
        {
            for (int y = Math.Max(0, top); y < Math.Min(H, bottom); y++) Px.AsSpan(y * W + left, right - left).Fill(colour);
            return this;
        }
        public Picture Outline(int left, int top, int right, int bottom, uint line, uint fill) =>
            Box(left, top, right, bottom, line).Box(left + 1, top + 1, right - 1, bottom - 1, fill);
        public Picture Text(int left, int top, int right, uint colour)
        {
            for (int x = left; x < right; x += 9) Box(x, top + x % 4, x + 5, top + 12, colour);
            return this;
        }
        public (int, int, int)? Find() => LedgeFinder.TryFind(Px, W, H, 1, out int l, out int r, out int y) ? (l, r, y) : null;
    }

    static void At((int L, int R, int Y)? found, int left, int right, int y)
    {
        Assert.NotNull(found);
        Assert.InRange(found.Value.L, left - 2, left + 12);
        Assert.InRange(found.Value.R, right - 12, right + 2);
        Assert.InRange(found.Value.Y, y, y + 2);
    }

    [Theory]
    [InlineData(0xFF262624, 0xFF30302E)] // dark
    [InlineData(0xFFFAF9F5, 0xFFFFFFFF)] // light
    public void Finds_a_chat_box(uint back, uint fill)
    {
        var p = new Picture(back).Text(200, 20, 900, 0xFF888888).Text(200, 50, 1000, 0xFF888888)
            .Outline(200, 100, 1000, 190, 0xFF606060, fill).Text(230, 120, 500, 0xFF888888).Text(400, 205, 800, 0xFF888888);
        At(p.Find(), 200, 1000, 100);
    }

    [Fact]
    public void Finds_a_chat_box_with_only_an_outline()
        => At(new Picture(0xFFFFFFFF).Text(200, 20, 900, 0xFF222222).Outline(200, 100, 1000, 170, 0xFFD0D0D0, 0xFFFFFFFF).Find(), 200, 1000, 100);

    [Fact]
    public void Finds_a_player_bar_under_separate_panels()
    {
        var p = new Picture(0xFF000000).Box(8, 0, 300, 140, 0xFF121212).Box(308, 0, 900, 140, 0xFF121212).Box(908, 0, 1192, 140, 0xFF121212)
            .Box(20, 155, 76, 211, 0xFF8060A0).Box(400, 200, 800, 204, 0xFF4D4D4D);
        At(p.Find(), 8, 1192, 140);
    }

    [Fact]
    public void Prefers_the_docked_bar_to_a_code_block_scrolling_past()
        => At(new Picture(0xFF262624).Box(200, 10, 1000, 80, 0xFF1A1A18).Outline(200, 130, 1000, 200, 0xFF606060, 0xFF30302E).Find(), 200, 1000, 130);

    [Fact]
    public void Ignores_tables_text_lines_and_small_buttons()
    {
        var table = new Picture(0xFFFFFFFF);
        for (int y = -10; y < H; y += 41) table.Box(100, Math.Max(0, y), 900, y + 1, 0xFFC0C0C0);
        Assert.Null(table.Find());

        var text = new Picture(0xFFFFFFFF);
        for (int y = 5; y < H - 12; y += 20) text.Text(40, y, 1100, 0xFF111111);
        Assert.Null(text.Find());

        Assert.Null(new Picture(0xFF202020).Box(0, 120, W, 121, 0xFF505050).Find()); // a lone separator
        Assert.Null(new Picture(0xFF202020).Box(500, 100, 620, 150, 0xFF4060C0).Find());
        Assert.Null(new Picture(0xFF202020).Box(0, 212, W, H, 0xFF303030).Find()); // a status bar is too thin
        Assert.Null(new Picture(0xFF000000).Box(0, 40, W, H, 0xFFF4EFE6).Find()); // the content under a title bar
        Assert.Null(new Picture(0xFF202020).Find());
    }

    [Fact]
    public void Random_pictures_never_break_it()
    {
        var random = new Random(4);
        for (int i = 0; i < 60; i++)
        {
            int w = random.Next(1, 900), h = random.Next(1, 300);
            var px = new uint[w * h];
            for (int b = 0; b < 40; b++)
            {
                int x = random.Next(w), y = random.Next(h), bw = random.Next(w - x) + 1, bh = random.Next(h - y) + 1;
                uint c = (uint)random.Next();
                for (int r = y; r < y + bh; r++) px.AsSpan(r * w + x, bw).Fill(c);
            }
            if (LedgeFinder.TryFind(px, w, h, 1 + i % 3 * 0.5f, out int left, out int right, out int top)) Assert.True(left >= 0 && right <= w && left < right && top < h);
        }
    }

    [Fact]
    public void Hidden_parts_of_a_ledge_are_cut_away()
    {
        var found = new List<Ledge>();
        LedgeFinder.AddVisible(found, new(1, 100, 900, 500), [new(300, 400, 500, 600), new(0, 0, 900, 490), new(450, 480, 550, 700)], 50);
        Assert.Equal([new(1, 100, 300, 500), new(1, 550, 900, 500)], found);
        found.Clear();
        LedgeFinder.AddVisible(found, new(1, 100, 900, 500), [new(0, 0, 2000, 2000)], 50);
        Assert.Empty(found);
    }

    // ---- simulation

    static readonly Ledge Bar = new(7, 400, 1400, 800);

    static ParticleField Field(Weather weather, float seconds, params Ledge[] ledges)
    {
        var field = new ParticleField(5);
        field.SetBounds(1920, 1080, 1032, 1);
        field.SetLedges(ledges);
        Run(field, weather, seconds);
        return field;
    }

    static void Run(ParticleField field, Weather weather, float seconds, bool autoMelt = false, bool accumulate = true)
    {
        var scene = new Scene { Weather = weather, Density = 100, FallSpeed = 3, Accumulate = accumulate };
        for (float t = 0; t < seconds; t += 1 / 30f)
        {
            field.Update(1 / 30f, scene, 1, autoMelt);
            Assert.InRange(field.Count, 0, ParticleField.Capacity);
            Assert.Equal(field.SettledCount, field.Particles.ToArray().Count(p => p.Motion is Motion.Settled or Motion.Raked));
            for (int i = 0; i < field.Ledges.Length; i++) foreach (float h in field.LedgePile(i)) Assert.InRange(h, 0, field.MaxLedgePile);
        }
    }

    static int Clumps(ParticleField f) => f.Particles.ToArray().Count(p => p.Motion == Motion.Puff);
    static int OnLedge(ParticleField f) => f.Particles.ToArray().Count(p => p.OnLedge && !p.Dying);

    [Fact]
    public void Snow_settles_on_a_ledge_and_still_reaches_the_taskbar_below()
    {
        var f = Field(Weather.Snow, 40, Bar);
        var ledge = f.LedgePile(0).ToArray();
        Assert.True(ledge[300..600].Average() > 4);
        Assert.All(ledge[..199], h => Assert.Equal(0, h));
        Assert.All(ledge[702..], h => Assert.Equal(0, h));
        Assert.True(f.Pile[300..600].ToArray().Average() > 2);
    }

    [Fact]
    public void Snow_stays_while_the_window_does_and_tumbles_off_when_it_goes()
    {
        var f = Field(Weather.Snow, 30, Bar);
        float depth = f.LedgePile(0)[400];
        f.SetLedges([new(9, 0, 300, 700), Bar]); // another window opens
        Assert.Equal(depth, f.LedgePile(1)[400]);
        Assert.Equal(0, Clumps(f));
        f.SetLedges([Bar with { Right = 900 }]); // something covers the right half
        Assert.Equal(depth, f.LedgePile(0)[400]);
        Assert.Equal(0, f.LedgePile(0)[600]);
        Assert.True(Clumps(f) > 5);
        f.SetLedges([]);
        Run(f, Weather.Snow, 2);
        Assert.Equal(0, Clumps(f));
        Assert.False(f.HasLedgeSnow);
    }

    [Fact]
    public void Leaves_land_on_a_ledge_and_fall_again_when_it_moves()
    {
        var f = Field(Weather.Autumn, 20, Bar);
        Assert.True(OnLedge(f) > 5);
        f.SetLedges([Bar with { Y = 600 }]);
        int falling = f.FallingCount;
        Run(f, Weather.Autumn, 1 / 30f);
        Assert.Equal(0, OnLedge(f));
        Assert.True(f.FallingCount > falling);
    }

    [Fact]
    public void Rain_splashes_on_a_ledge_without_leaving_anything()
    {
        var f = Field(Weather.Rain, 3, Bar);
        Assert.Contains(f.Particles.ToArray(), p => p.Motion == Motion.Splash && p.Y == 800);
        Assert.False(f.HasLedgeSnow);
    }

    [Theory]
    [InlineData(Weather.Snow)]
    [InlineData(Weather.Autumn)]
    public void Sweeping_clears_ledges_too(Weather weather)
    {
        var f = Field(weather, 30, Bar);
        f.StartSweep();
        while (f.Sweeping && f.SweepX < 1300) Run(f, weather, 1 / 30f);
        Assert.True(f.LedgePile(0)[220..500].ToArray().Average() < 1);
        Assert.DoesNotContain(f.Particles.ToArray(), p => p.OnLedge && !p.Dying && p.X < 1000);
    }

    [Fact]
    public void Too_many_ledges_are_ignored_rather_than_crashing()
    {
        var many = Enumerable.Range(0, 30).Select(i => new Ledge(i, i * 60, i * 60 + 200, 600 + i * 10)).ToArray();
        Assert.Equal(ParticleField.MaxLedges, Field(Weather.Snow, 5, many).Ledges.Length);
    }

    // ---- frost

    [Fact]
    public void Frost_creeps_in_during_a_blizzard_and_thaws_afterwards()
    {
        var f = new ParticleField(5) { FrostAllowed = true };
        f.SetBounds(1920, 1080, 1032, 1);
        Run(f, Weather.Snow, 20);
        Assert.InRange(f.Frost, 0.2f, 0.6f);
        Run(f, Weather.Snow, 60);
        Assert.Equal(1, f.Frost);
        Run(f, Weather.Rain, 14);
        Assert.Equal(0, f.Frost);
        f.FrostAllowed = false;
        Run(f, Weather.Snow, 5);
        Assert.Equal(0, f.Frost);
    }

    [Fact]
    public void Ice_only_ever_grows_and_stays_premultiplied()
    {
        var art = new FrostArt(0.5f);
        uint[] before = new uint[art.Width * art.Height], now = new uint[before.Length];
        for (int step = 0; step <= 10; step++)
        {
            art.Compose(now, step / 10f);
            for (int i = 0; i < now.Length; i++)
            {
                Assert.True(now[i] >> 24 >= before[i] >> 24);
                Assert.True((now[i] & 255) <= now[i] >> 24 && (now[i] >> 16 & 255) <= now[i] >> 24);
            }
            if (step == 0) Assert.All(now, p => Assert.Equal(0u, p >> 24));
            now.CopyTo(before, 0);
        }
        Assert.True(before.Count(p => p >> 24 > 20) > before.Length / 20);
    }

    [Fact]
    public void When_the_sky_dries_up_everything_settles_to_nothing()
    {
        var f = new ParticleField(5);
        f.SetBounds(1920, 1080, 1032, 1);
        Run(f, Weather.Rain, 3);
        for (int i = 0; i < 120; i++) f.Update(1 / 30f, new Scene { Weather = Weather.Rain }, 0);
        Assert.True(f.IsEmpty);
    }
}
