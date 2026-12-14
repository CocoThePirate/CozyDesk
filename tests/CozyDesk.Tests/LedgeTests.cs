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
        public Bar[] All()
        {
            var found = new Bar[LedgeFinder.MaxBars];
            return found[..LedgeFinder.FindAll(Px, W, H, 1, found)];
        }
        /// <summary>The lowest one.</summary>
        public (int, int, int)? Find() => All() is [.., var b] ? (b.Left, b.Right, b.Y) : null;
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
    public void Finds_several_boxes_but_not_the_buttons_inside_them()
    {
        var all = new Picture(0xFF262624).Box(200, 10, 1000, 80, 0xFF1A1A18).Box(300, 30, 600, 70, 0xFF404040)
            .Outline(200, 130, 1000, 200, 0xFF606060, 0xFF30302E).Box(220, 150, 600, 195, 0xFF505050).All();
        Assert.Equal([10, 130], all.Select(b => b.Y));
    }

    [Fact]
    public void Text_scrolling_behind_a_chat_box_changes_nothing()
    {
        var plain = new Picture(0xFF262624).Outline(200, 100, 1000, 190, 0xFF606060, 0xFF30302E).Find()!.Value;
        for (int offset = 0; offset < 24; offset++)
        {
            var busy = new Picture(0xFF262624);
            for (int y = offset - 24; y < 100; y += 24) busy.Text(200, Math.Max(0, y), 780, 0xFFC0C0C0);
            busy.Outline(200, 100, 1000, 190, 0xFF606060, 0xFF30302E);
            // It may be missed for one frame while letters touch the edge, but then the known bar holds.
            Assert.True(LedgeFinder.StillThere(busy.Px, W, H, 1, new(plain.Item1, plain.Item2, 100)));
            if (busy.Find() is { } seen) Assert.Equal((plain.Item1, plain.Item2), (seen.Item1, seen.Item2));
        }
    }

    [Fact]
    public void Text_close_above_a_chat_box_does_not_hide_it()
    {
        var p = new Picture(0xFF262624).Text(200, 82, 560, 0xFFC0C0C0).Outline(200, 100, 1000, 190, 0xFF606060, 0xFF30302E);
        At(p.Find(), 200, 1000, 100);
    }

    [Fact]
    public void A_known_bar_survives_a_menu_in_front_but_not_scrolling_away()
    {
        Bar known = new(206, 994, 100);
        var menu = new Picture(0xFF262624).Box(200, 100, 1000, 190, 0xFF30302E).Box(210, 40, 560, 180, 0xFF404040);
        Assert.True(LedgeFinder.StillThere(menu.Px, W, H, 1, known));
        Assert.False(LedgeFinder.StillThere(new Picture(0xFF262624).Box(200, 70, 1000, 160, 0xFF30302E).Px, W, H, 1, known));
        Assert.False(LedgeFinder.StillThere(new Picture(0xFF262624).Px, W, H, 1, known with { Y = 1 }));
    }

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
            var found = new Bar[LedgeFinder.MaxBars];
            foreach (var b in found[..LedgeFinder.FindAll(px, w, h, 1 + i % 3 * 0.5f, found)]) Assert.True(b.Left >= 0 && b.Right <= w && b.Left < b.Right && b.Y < h);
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
    public void Sweeping_does_the_taskbar_first_and_then_each_ledge(Weather weather)
    {
        Ledge upper = new(8, 100, 700, 560);
        var f = Field(weather, 30, upper, Bar);
        var scene = new Scene { Weather = weather };
        int Litter(Ledge l) => f.Particles.ToArray().Count(p => p.OnLedge && !p.Dying && Math.Abs(p.Y - l.Y) < 20);
        float Amount(int i, Ledge l) => weather == Weather.Snow ? f.LedgePile(i).ToArray().Max() : Litter(l);
        // Nothing new falls from here on, and nothing melts.
        void Until(Func<bool> done)
        {
            for (int i = 0; i < 60 * 30 && !done(); i++) f.Update(1 / 30f, scene, 0, false);
            Assert.True(done());
        }
        Assert.True(Amount(0, upper) > 3 && Amount(1, Bar) > 3);
        f.StartSweep();
        Until(() => f.SweepX > 1500);
        Assert.False(f.SweepFlying);
        Assert.True(Amount(0, upper) > 3 && Amount(1, Bar) > 3, "the taskbar pass must leave windows alone");

        Until(() => f.SweepFlying);
        Until(() => f.Sweeping && !f.SweepFlying);
        Assert.Equal(Bar.Y, f.SweepY); // the lower one first
        Until(() => f.SweepFlying);
        Assert.True(Amount(1, Bar) < 2);
        Assert.True(Amount(0, upper) > 3, "the other window waits its turn");

        Until(() => f.Sweeping && !f.SweepFlying);
        Assert.Equal(upper.Y, f.SweepY);
        Until(() => !f.Sweeping);
        Assert.True(Amount(0, upper) < 2);
    }

    [Fact]
    public void Sweeper_gives_up_on_a_window_that_moves_away()
    {
        var f = Field(Weather.Snow, 30, Bar);
        f.StartSweep();
        var scene = new Scene();
        for (int i = 0; i < 3000 && !(f.SweepFlying && f.SweepY > 300); i++) f.Update(1 / 30f, scene, 0, false);
        Assert.True(f.SweepFlying);
        f.SetLedges([]);
        for (int i = 0; i < 300 && f.Sweeping; i++) f.Update(1 / 30f, scene, 0, false);
        Assert.False(f.Sweeping);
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
