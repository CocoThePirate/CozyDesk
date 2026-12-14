using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class TroupeTests
{
    const float W = 1920, G = 1032, Step = 1 / 30f, Body = 60, Tall = 66;
    static readonly Ledge Note = new(16, 300, 1100, 700), Chat = new(33, 900, 1700, 560);

    static Stage At(Ledge[]? ledges = null, bool raining = false, bool roam = true, bool focus = false) =>
        new() { Width = W, Ground = G, Scale = 1, Body = Body, Tall = Tall, Raining = raining, Roam = roam, Focus = focus, Ledges = ledges ?? [] };

    static Troupe Of(uint seed, params (CompanionKind Kind, double Home)[] pets)
    {
        var t = new Troupe(seed);
        t.Cast([.. pets.Select(p => (p.Kind.ToString(), Talents.Of(p.Kind), p.Home))]);
        t.Update(Step, At());
        return t;
    }

    /// <summary>Runs for a while, checking on every step that everyone is somewhere sensible and nobody teleports.</summary>
    static void Run(Troupe t, float seconds, Ledge[]? ledges = null, bool raining = false, bool roam = true, bool focus = false, Func<bool>? until = null)
    {
        var before = t.Pets.Select(p => (p.X, p.Y, p.Side)).ToArray();
        for (float time = 0; time < seconds; time += Step)
        {
            t.Update(Step, At(ledges, raining, roam, focus));
            for (int i = 0; i < t.Pets.Count; i++)
            {
                var p = t.Pets[i];
                Assert.True(p.X >= -0.01f && p.X <= W + 0.01f && p.Y >= -1 && p.Y <= G + 0.01f, $"{p.Id} at {p.X},{p.Y}");
                if (before.Length == t.Pets.Count && p.Side == before[i].Side)
                    Assert.True(MathF.Abs(p.X - before[i].X) < 60 && MathF.Abs(p.Y - before[i].Y) < 60, $"{p.Id} jumped from {before[i]} to {p.X},{p.Y}");
            }
            before = [.. t.Pets.Select(p => (p.X, p.Y, p.Side))];
            if (until?.Invoke() == true) return;
        }
        if (until is not null) Assert.Fail("never happened");
    }

    [Theory]
    [InlineData(CompanionKind.Cat)]
    [InlineData(CompanionKind.RedPanda)]
    [InlineData(CompanionKind.Squirrel)]
    public void Leaps_onto_a_window_walks_there_and_comes_down_again(CompanionKind kind)
    {
        var t = Of(11, (kind, 0.5));
        var p = t.Pets[0];
        Run(t, 1200, [Note, Chat], until: () => p.OnWindow);
        Assert.Contains(p.Y, new[] { Note.Y, Chat.Y });
        Run(t, 1200, [Note, Chat], until: () => !p.OnWindow && p.Y == G);
    }

    [Fact]
    public void Scrambles_down_when_the_window_is_dragged_closed_or_covered()
    {
        foreach (var after in new Ledge[][] { [], [Note with { Y = 640 }], [Note with { Left = 380, Right = 1180 }] })
        {
            var t = Of(5, (CompanionKind.Cat, 0.4));
            var p = t.Pets[0];
            Run(t, 1500, [Note], until: () => p.OnWindow && p.AtEase);
            t.Update(Step, At(after));
            Assert.True(p.Airborne);
            Assert.Equal(Pose.Leap, p.Pose);
            Run(t, 6, [], until: () => p.Y == G && !p.Airborne);
        }
    }

    [Fact]
    public void Falls_from_one_window_onto_a_lower_one()
    {
        Ledge high = new(16, 300, 700, 500), low = new(33, 200, 1200, 800);
        var t = Of(3, (CompanionKind.Fox, 0.2));
        var p = t.Pets[0];
        t.Grab(p);
        t.Carry(p, 500, 480, At([high, low]));
        t.Release(p, At([high, low]));
        Run(t, 3, [high, low], until: () => p.OnWindow && !p.Airborne);
        Assert.Equal(500, p.Y);
        t.Update(Step, At([low])); // the top one closes
        Run(t, 3, [low], until: () => !p.Airborne);
        Assert.Equal(800, p.Y);
    }

    [Fact]
    public void Only_leapers_climb_and_a_mug_never_moves()
    {
        foreach (var kind in new[] { CompanionKind.Mug, CompanionKind.Capybara })
        {
            var t = Of(8, (kind, 0.5));
            float start = t.Pets[0].X;
            Run(t, 900, [Note, Chat], until: null);
            Assert.False(t.Pets[0].OnWindow);
            if (kind == CompanionKind.Mug) Assert.Equal(start, t.Pets[0].X);
        }
    }

    [Fact]
    public void Gecko_goes_all_the_way_round_the_screen()
    {
        var t = Of(21, (CompanionKind.Gecko, 0.9));
        var seen = new HashSet<Side>();
        Run(t, 7200, until: () => { seen.Add(t.Pets[0].Side); return seen.Count == 4; });

        // Let go of near the top it hangs on; in the open it falls.
        var p = t.Pets[0];
        t.Grab(p);
        t.Carry(p, 900, 70, At());
        t.Release(p, At());
        Assert.Equal((Side.Ceiling, 0f), (p.Side, p.Y));
        t.Grab(p);
        t.Carry(p, 900, 500, At());
        t.Release(p, At());
        Run(t, 4, until: () => p.Y == G);
    }

    [Fact]
    public void Switched_off_they_stay_put_and_drag_along_the_taskbar_only()
    {
        var t = Of(2, (CompanionKind.Cat, 0.25), (CompanionKind.Gecko, 0.75));
        float x = t.Pets[0].X;
        Run(t, 600, [Note], roam: false);
        Assert.Equal((x, G), (t.Pets[0].X, t.Pets[0].Y));
        t.Grab(t.Pets[0]);
        t.Carry(t.Pets[0], 1500, 300, At(roam: false));
        Assert.Equal((1500f, G), (t.Pets[0].X, t.Pets[0].Y));
        Assert.Equal((1500 - 30) / (1920.0 - 60), Troupe.HomeOf(t.Pets[0], W, Body), 3);
    }

    [Fact]
    public void Switching_off_brings_climbers_down()
    {
        var t = Of(5, (CompanionKind.Cat, 0.4));
        Run(t, 1500, [Note], until: () => t.Pets[0].OnWindow);
        for (int i = 0; i < 200; i++) t.Update(Step, At([], roam: false));
        Assert.Equal(G, t.Pets[0].Y);
    }

    [Fact]
    public void Naps_together_side_by_side_and_wakes_up()
    {
        var t = Of(4, (CompanionKind.Cat, 0.2), (CompanionKind.Capybara, 0.6), (CompanionKind.Mug, 0.9));
        t.Suggest(Company.Nap, At());
        Assert.Equal(Company.Nap, t.Company);
        Run(t, 60, until: () => t.Pets.All(p => p.Pose == Pose.Sleep));
        var x = t.Pets.Select(p => p.X).Order().ToArray();
        Assert.All(x.Zip(x.Skip(1)), g => Assert.InRange(g.Second - g.First, Body * 0.4f, Body * 1.5f)); // touching, not stacked
        Run(t, 120, until: () => t.Company == Company.None);
        Assert.DoesNotContain(t.Pets, p => p.Pose == Pose.Sleep);
    }

    [Fact]
    public void Tag_swaps_who_is_chasing_and_ends()
    {
        var t = Of(6, (CompanionKind.Cat, 0.2), (CompanionKind.Fox, 0.7));
        t.Suggest(Company.Tag, At());
        Assert.Equal(Company.Tag, t.Company);
        float nearest = 1000, furthest = 0;
        Run(t, 40, until: () =>
        {
            float gap = MathF.Abs(t.Pets[0].X - t.Pets[1].X);
            (nearest, furthest) = (Math.Min(nearest, gap), Math.Max(furthest, gap));
            return t.Company == Company.None;
        });
        Assert.True(nearest < Body && furthest > Body * 3);
        // A mug and a capybara are not the playing kind.
        var calm = Of(6, (CompanionKind.Mug, 0.2), (CompanionKind.Capybara, 0.7));
        calm.Suggest(Company.Tag, At());
        Assert.Equal(Company.None, calm.Company);
    }

    [Fact]
    public void Everyone_gathers_under_the_frogs_umbrella_while_it_rains()
    {
        var t = Of(9, (CompanionKind.Cat, 0.1), (CompanionKind.Frog, 0.5), (CompanionKind.Fox, 0.9));
        Run(t, 1);
        t.Update(Step, At(raining: true));
        Assert.Equal(Company.Huddle, t.Company);
        Run(t, 40, raining: true, until: () => !t.Moving);
        float frog = t.Pets[1].X;
        Assert.InRange(MathF.Abs(t.Pets[0].X - frog), 5, Body * 0.7f);
        Assert.InRange(MathF.Abs(t.Pets[2].X - frog), 5, Body * 0.7f);
        Assert.True((t.Pets[0].X - frog) * (t.Pets[2].X - frog) < 0, "one on each side");
        Run(t, 300, raining: true);
        Assert.Equal(Company.Huddle, t.Company);
        Run(t, 1);
        Assert.Equal(Company.None, t.Company);

        var noFrog = Of(9, (CompanionKind.Cat, 0.1), (CompanionKind.Fox, 0.9));
        noFrog.Update(Step, At(raining: true));
        Assert.NotEqual(Company.Huddle, noFrog.Company);
    }

    [Fact]
    public void Focus_keeps_everyone_still()
    {
        var t = Of(12, (CompanionKind.Cat, 0.2), (CompanionKind.Fox, 0.7));
        Run(t, 400, [Note]);
        Run(t, 3, [Note], focus: true);
        var at = t.Pets.Select(p => (p.X, p.Y)).ToArray();
        Run(t, 900, [Note], focus: true);
        Assert.Equal(at, t.Pets.Select(p => (p.X, p.Y)));
        Assert.All(t.Pets, p => Assert.Equal(Pose.Sit, p.Pose));
    }

    [Fact]
    public void Long_random_life_with_windows_coming_and_going_is_safe()
    {
        var random = new Random(1);
        var kinds = Enum.GetValues<CompanionKind>();
        for (uint seed = 1; seed < 10; seed++)
        {
            var t = new Troupe(seed * 65537);
            for (int round = 0; round < 30; round++)
            {
                if (round % 6 == 0) t.Cast([.. kinds.OrderBy(_ => random.Next()).Take(1 + round / 6 % 3).Select(k => (k.ToString(), Talents.Of(k), random.NextDouble()))]);
                var ledges = Enumerable.Range(0, random.Next(5)).Select(i => { int l = random.Next(1500); return new Ledge(i * 16 + random.Next(3), l, l + random.Next(100, 900), random.Next(470, 980)); }).ToArray();
                t.Update(Step, At(ledges, round % 4 == 0));
                Run(t, 20, ledges, round % 4 == 0, round % 7 != 6, round % 9 == 8);
            }
        }
    }

    [Fact]
    public void Changing_the_cast_leaves_the_others_where_they_were()
    {
        var t = Of(4, (CompanionKind.Cat, 0.3), (CompanionKind.Fox, 0.6));
        float cat = t.Pets[0].X;
        t.Cast([("Owl", Talents.Of(CompanionKind.Owl), 0.9), ("Cat", Talents.Of(CompanionKind.Cat), 0.3)]);
        Assert.Equal(["Owl", "Cat"], t.Pets.Select(p => p.Id));
        Assert.Equal(cat, t.Pets[1].X);
    }

    // ---- pictures

    [Fact]
    public void Every_companion_has_every_pose_at_every_size()
    {
        foreach (double size in new[] { 1, 1.5, 2.25, 4 })
        {
            int w = (int)Math.Round(20 * size), h = (int)Math.Round(22 * size);
            uint[] px = new uint[w * h], scratch = new uint[w * h];
            foreach (var kind in Enum.GetValues<CompanionKind>())
            {
                var looks = new List<uint[]>();
                foreach (var pose in Enum.GetValues<Pose>())
                    foreach (var weather in new[] { Weather.Snow, Weather.Rain })
                        for (int i = 0; i < 4; i++)
                        {
                            PetPainter.Compose(px, scratch, w, h, size >= 1.5, new(kind, pose, weather, i * 7 + 1, i == 1 ? i * 7 : -100) { Stride = i * 0.23f, Prop = (Prop)(i % 3), Minutes = i * 9, Awake = i % 2 == 0, Night = i > 1 });
                            Assert.True(px.Count(p => p != 0) > px.Length / 9, $"{kind} {pose}");
                            foreach (uint p in px) Assert.True((p >> 16 & 255) <= p >> 24 && (p >> 8 & 255) <= p >> 24 && (p & 255) <= p >> 24);
                            if (i == 3 && weather == Weather.Snow) looks.Add([.. px]);
                        }
                if (kind != CompanionKind.Mug) Assert.NotEqual(looks[(int)Pose.Sit], looks[(int)Pose.Walk]);
            }
        }
    }

    [Fact]
    public void A_book_appears_only_while_working()
    {
        uint[] Draw(Prop prop)
        {
            uint[] px = new uint[440], scratch = new uint[440];
            PetPainter.Compose(px, scratch, 20, 22, false, new(CompanionKind.Cat, Pose.Sit, Weather.Snow, 5, -100) { Prop = prop });
            return px;
        }
        Assert.NotEqual(Draw(Prop.None), Draw(Prop.Book));
        Assert.NotEqual(Draw(Prop.Laptop), Draw(Prop.Book));
    }

    // ---- focus timer

    [Fact]
    public void Focus_session_runs_into_a_break_and_then_stops()
    {
        var f = new FocusTimer();
        Assert.Equal(FocusEvent.None, f.Update(0));
        f.Start(25, 1000);
        Assert.Equal((25, false, "Focus: 25 min left"), (f.MinutesLeft(1000), f.Laptop, f.Describe(1000)));
        Assert.Equal(FocusEvent.None, f.Update(1000 + 25 * 60 - 1));
        Assert.Equal(1, f.MinutesLeft(1000 + 25 * 60 - 1));
        Assert.Equal(FocusEvent.BreakBegins, f.Update(1000 + 25 * 60));
        Assert.Equal((FocusState.Resting, 5), (f.State, f.MinutesLeft(1000 + 25 * 60)));
        Assert.Equal(FocusEvent.BreakOver, f.Update(1000 + 30 * 60));
        Assert.Equal((FocusState.Off, ""), (f.State, f.Describe(9999)));
        f.Start(50, 0);
        Assert.True(f.Laptop);
        f.Update(3000);
        Assert.Equal(10, f.MinutesLeft(3000));
        f.Stop();
        Assert.Equal(FocusEvent.None, f.Update(1e9));
    }

    [Fact]
    public void Chime_is_heard_even_when_sound_is_off_and_then_falls_silent()
    {
        var synth = new SoundSynth(32000);
        var buffer = new short[64000];
        var muted = new Sound { Muted = true };
        synth.Fill(buffer, muted, false);
        Assert.All(buffer, s => Assert.Equal(0, s));
        synth.Chime(true);
        synth.Fill(buffer, muted, false);
        Assert.True(buffer.Average(s => Math.Abs((double)s)) > 300);
        Assert.True(buffer.Max(s => Math.Abs((int)s)) < 16000, "soft");
        for (int i = 0; i < 4; i++) synth.Fill(buffer, muted, false);
        Assert.False(synth.Chiming);
        Assert.All(buffer, s => Assert.Equal(0, s));
    }

    [Fact]
    public void Celebration_petals_rise_fall_and_go()
    {
        var field = new ParticleField(3);
        field.SetBounds(1920, 1080, 1032, 1);
        field.Celebrate(900, 980);
        int thrown = field.Count;
        Assert.True(thrown > 30);
        var scene = new Scene { Weather = Weather.Snow };
        for (int i = 0; i < 12; i++) field.Update(Step, scene, 0);
        Assert.True(field.Particles.ToArray().Average(p => p.Y) < 940);
        for (int i = 0; i < 160; i++) field.Update(Step, scene, 0);
        Assert.Equal(0, field.Count);
        for (int i = 0; i < 20; i++) field.Celebrate(900, 980);
        Assert.InRange(field.Count, 1, ParticleField.MaxSplashes);
    }
}
