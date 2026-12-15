using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class AnimalTests
{
    const float W = 1920, G = 1032, Step = 1 / 30f;

    static Habitat Home(Weather weather, float companion = float.NaN, bool fair = false, bool night = false) =>
        new() { Width = W, Ground = G, Scale = 1, Weather = weather, CompanionX = companion, Fair = fair, Night = night };

    /// <summary>Runs until told to stop, checking on every frame that nothing impossible happens.</summary>
    static double Run(Visitors v, double now, Weather weather, double seconds, SeasonalVisitors? group = null, FlyingFriends? friends = null,
        float companion = float.NaN, Func<Visitors, bool>? until = null)
    {
        for (double end = now + seconds; now < end; now += Step)
        {
            v.Update(now, Step, Home(weather, companion), group ?? new(), friends ?? new(), 1);
            Assert.InRange(v.Count, 0, Visitors.MaxGroup + Visitors.MaxFriends);
            foreach (var a in v.All)
            {
                Assert.True(float.IsFinite(a.X) && a.Y > -200 && a.Y <= G + 1, $"{a.Kind} at {a.X},{a.Y}");
                Assert.InRange(a.Frame, 0, VisitorArt.Frames - 1);
            }
            if (until?.Invoke(v) == true) break;
        }
        return now;
    }

    [Theory]
    [InlineData(Weather.Snow)]
    [InlineData(Weather.Sakura)]
    [InlineData(Weather.Autumn)]
    [InlineData(Weather.Rain)]
    [InlineData(Weather.Fireflies)]
    public void Visitors_fit_the_season_cross_and_leave(Weather weather)
    {
        var (fliers, walkers) = Visitors.Season(weather, false, false);
        Assert.All(fliers, a => Assert.True(VisitorArt.Flies(a)));
        Assert.All(walkers, a => Assert.False(VisitorArt.Flies(a)));
        for (uint seed = 1; seed < 12; seed++)
        {
            var v = new Visitors(seed * 7919);
            v.Summon();
            double now = Run(v, 100, weather, 1);
            Assert.InRange(v.Count, 1, 5); // the default largest group
            Assert.All(v.All.ToArray(), a => Assert.Contains(a.Kind, fliers.Concat(walkers)));
            Assert.Single(v.All.ToArray().Select(a => a.Kind).Distinct());
            // Even a snail gets there in the end, and is gone before the next visit is due.
            Run(v, now, weather, 400, new() { Minutes = 30 }, until: x => x.Count == 0);
            Assert.Equal(0, v.Count);
        }
    }

    [Fact]
    public void Groups_grow_with_the_setting_and_geese_fly_in_a_v()
    {
        int largest = 0, geese = 0;
        for (uint seed = 1; seed < 60; seed++)
        {
            var v = new Visitors(seed * 104729);
            v.Summon();
            Run(v, 100, Weather.Autumn, 0.1, new() { Group = Visitors.MaxGroup });
            largest = Math.Max(largest, v.Count);
            if (v.Count < 5 || v.All[0].Kind != Animal.Goose) continue;
            geese++;
            float lead = v.All[0].Y;
            Assert.True((v.All[1].Y - lead) * (v.All[2].Y - lead) < 0, "the second and third fly on either side of the leader");
        }
        Assert.True(largest >= 10 && geese > 0);

        var one = new Visitors(5);
        one.Summon();
        Run(one, 100, Weather.Snow, 0.1, new() { Group = 1 });
        Assert.Equal(1, one.Count);
    }

    [Fact]
    public void Visits_come_by_themselves_about_as_often_as_asked()
    {
        var v = new Visitors(77);
        int visits = 0;
        bool here = false;
        Run(v, 0, Weather.Snow, 3600, new() { Minutes = 4, Group = 2 }, until: x =>
        {
            if (x.Count > 0 && !here) visits++;
            here = x.Count > 0;
            return false;
        });
        Assert.InRange(visits, 9, 24);
    }

    [Fact]
    public void Switching_visitors_off_sends_them_away_at_once_and_keeps_friends()
    {
        var v = new Visitors(3);
        v.Summon();
        var friends = new FlyingFriends { Bee = true };
        double now = Run(v, 100, Weather.Sakura, 2, friends: friends);
        Assert.True(v.Count > 1);
        Run(v, now, Weather.Sakura, 1, new() { Enabled = false }, friends);
        Assert.Equal(Animal.Bee, Assert.Single(v.All.ToArray()).Kind);
    }

    [Fact]
    public void Walkers_stop_to_greet_the_companion()
    {
        for (uint seed = 1; seed < 40; seed++)
        {
            var v = new Visitors(seed * 31337);
            v.Summon();
            double now = Run(v, 100, Weather.Autumn, 0.1, new() { Group = 1, Minutes = 30 });
            if (VisitorArt.Flies(v.All[0].Kind)) continue;
            int still = 0;
            float last = 0;
            Run(v, now, Weather.Autumn, 200, new() { Group = 1, Minutes = 30 }, companion: 960, until: x =>
            {
                if (x.Count == 0) return true;
                still = x.All[0].X == last && Math.Abs(last - 960) < 90 ? still + 1 : still;
                last = x.All[0].X;
                return false;
            });
            Assert.True(still > 30, $"{still} frames");
            return;
        }
        Assert.Fail("no walker came");
    }

    [Fact]
    public void Flying_companions_stay_in_their_area_follow_it_and_leave_when_swapped_out()
    {
        var v = new Visitors(9);
        var off = new SeasonalVisitors { Enabled = false };
        var friends = new FlyingFriends { Butterfly = true, Bee = true, Bird = true, AreaX = 0.2, AreaY = 0.3, AreaSize = 0.3 };
        double now = Run(v, 100, Weather.Snow, 30, off, friends);
        Assert.Equal(3, v.Count);
        var area = Visitors.Area(Home(Weather.Snow), friends);
        double inside = 0, total = 0;
        now = Run(v, now, Weather.Snow, 40, off, friends, until: x =>
        {
            foreach (var a in x.All) { total++; if (a.X > area.L - 40 && a.X < area.R + 40 && a.Y > area.T - 60 && a.Y < area.B + 60) inside++; }
            return false;
        });
        Assert.True(inside / total > 0.97, $"{inside / total:P0} inside");

        friends.AreaX = 0.8;
        now = Run(v, now, Weather.Snow, 18, off, friends);
        Assert.All(v.All.ToArray(), a => Assert.True(a.X > 1200, $"{a.Kind} {a.X}"));

        // Companions stay for good, unlike the visitors.
        now = Run(v, now, Weather.Snow, 600, off, friends, until: x => { Assert.Equal(3, x.Count); return false; });
        friends.Bee = false;
        now = Run(v, now, Weather.Snow, 30, off, friends);
        Assert.Equal(2, v.Count);

        Run(v, now, Weather.Snow, 40, off, new FlyingFriends());
        Assert.Equal(0, v.Count);
    }

    [Fact]
    public void Nothing_is_busy_while_nobody_is_due()
    {
        var v = new Visitors(4);
        Run(v, 0, Weather.Snow, 1);
        Assert.False(v.Busy(2));
        Assert.True(v.Busy(80));
    }

    [Fact]
    public void Updating_allocates_nothing()
    {
        var v = new Visitors(4);
        var group = new SeasonalVisitors { Group = 12 };
        var friends = new FlyingFriends { Bee = true };
        v.Summon();
        v.Update(100, Step, Home(Weather.Snow), group, friends, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) v.Update(100 + i * Step, Step, Home(Weather.Snow), group, friends, 1);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Every_animal_is_animated_premultiplied_and_not_cut_off()
    {
        foreach (float scale in new[] { 0.75f, 1.5f, 3 })
        {
            int w = (int)(VisitorArt.Width * scale), h = (int)(VisitorArt.Height * scale);
            foreach (var kind in Enum.GetValues<Animal>())
                for (int tint = 0; tint < VisitorArt.Tints; tint++)
                {
                    var frames = Enumerable.Range(0, VisitorArt.Frames).Select(f => { var px = new uint[w * h]; VisitorArt.Compose(px, w, h, scale, kind, tint, f); return px; }).ToArray();
                    if (scale >= 1.5f) Assert.NotEqual(frames[0], frames[1]);
                    foreach (var px in frames)
                    {
                        Assert.True(px.Count(p => p != 0) > px.Length / 12);
                        foreach (uint p in px) Assert.True((p >> 16 & 255) <= p >> 24 && (p >> 8 & 255) <= p >> 24 && (p & 255) <= p >> 24);
                        // A run of solid pixels along the top would be ears or wings sliced flat.
                        Assert.True(px[..w].Count(p => p != 0) < w / 5, $"{kind} is cut off");
                    }
                }
        }
    }

    [Fact]
    public void Small_animals_are_flat_pixel_art_on_the_companions_grid()
    {
        Assert.Equal(CompanionArt.Width, VisitorSprites.Width);
        var px = new uint[VisitorSprites.Width * VisitorSprites.Height];
        foreach (var kind in Enum.GetValues<Animal>())
            for (int tint = 0; tint < VisitorArt.Tints; tint++)
            {
                VisitorSprites.Compose(px, kind, tint, 2);
                var second = px.ToArray();
                VisitorSprites.Compose(px, kind, tint, 0);
                Assert.NotEqual(second, px);
                foreach (var picture in new[] { px, second })
                {
                    Assert.All(picture, p => Assert.True(p == 0 || p >> 24 == 255, "no soft edges"));
                    Assert.InRange(picture.Distinct().Count(), 3, 9); // flat colours
                    Assert.True(picture.Count(p => p != 0) > 55, $"{kind}");
                }
                // Hoppers leave the ground in their second picture, never in the first.
                if (!VisitorArt.Flies(kind)) Assert.Contains(px[^VisitorSprites.Width..], p => p != 0);
            }
    }

    // ---- companions

    [Fact]
    public void Antics_are_rare_finish_and_suit_the_companion()
    {
        var acts = new IdleActs(99);
        var seen = new Dictionary<IdleAct, int>();
        var before = IdleAct.None;
        var noon = new DateTime(2026, 12, 14, 12, 0, 0);
        for (float clock = 0; clock < 3600 * CompanionArt.TicksPerSecond; clock += 0.5f)
        {
            acts.Update(clock, CompanionKind.Cat, Weather.Autumn, noon, false);
            Assert.InRange(acts.Progress, 0, 1);
            if (acts.Act != before && acts.Act != IdleAct.None) seen[acts.Act] = seen.GetValueOrDefault(acts.Act) + 1;
            before = acts.Act;
            if (acts.Act == IdleAct.None) Assert.Equal((0f, 0f, false), acts.Path());
        }
        Assert.InRange(seen.Values.Sum(), 18, 62); // in one hour
        Assert.True(seen.ContainsKey(IdleAct.Yawn) && seen.ContainsKey(IdleAct.Stretch) && seen.ContainsKey(IdleAct.Chase));
        Assert.False(IdleActs.CanChase(CompanionKind.Cat, Weather.Rain));
        Assert.False(IdleActs.CanChase(CompanionKind.Capybara, Weather.Snow));
    }

    [Fact]
    public void Owl_hoots_once_at_midnight_and_petting_interrupts()
    {
        var acts = new IdleActs(5);
        int hoots = 0;
        var time = new DateTime(2026, 12, 14, 23, 58, 0);
        for (float clock = 0; clock < 600 * 6; clock++, time = time.AddSeconds(1 / 6.0))
        {
            acts.Update(clock, CompanionKind.Owl, Weather.Snow, time, false);
            if (acts.HootNow) { hoots++; Assert.Equal(0, time.Hour); }
        }
        Assert.Equal(1, hoots);
        acts.Begin(IdleAct.Yawn, 9000);
        acts.Update(9001, CompanionKind.Owl, Weather.Snow, time, true);
        Assert.Equal(IdleAct.None, acts.Act);
    }

    [Fact]
    public void A_chase_ends_where_it_began()
    {
        var acts = new IdleActs(5);
        acts.Begin(IdleAct.Chase, 0);
        float furthest = 0, last = 0;
        for (float clock = 0; clock < 60; clock += 0.25f)
        {
            acts.Update(clock, CompanionKind.Cat, Weather.Snow, default, false);
            float along = acts.Path().Along;
            Assert.True(Math.Abs(along - last) < 0.2f, "no teleporting");
            (furthest, last) = (Math.Max(furthest, along), along);
        }
        Assert.True(furthest > 2);
        Assert.Equal(0, last);
    }

    [Fact]
    public void Antics_draw_on_every_companion_at_every_size()
    {
        foreach (var (w, h) in new[] { (20, 22), (30, 33), (80, 88) })
        {
            uint[] px = new uint[w * h], scratch = new uint[w * h];
            foreach (var kind in Enum.GetValues<CompanionKind>())
                foreach (var act in Enum.GetValues<IdleAct>())
                {
                    var acts = new IdleActs(3);
                    acts.Begin(act, 0);
                    for (float clock = 0; clock < 60; clock += 1.5f)
                    {
                        acts.Update(clock, kind, Weather.Autumn, default, false);
                        PetPainter.Compose(px, scratch, w, h, w > 20, new(kind, Pose.Sit, Weather.Autumn, clock, -1000) { EyesShut = true });
                        acts.Draw(px, scratch, w, h, kind, Weather.Autumn);
                        Assert.True(px.Count(p => p != 0) > px.Length / 7);
                        foreach (uint p in px) Assert.True((p >> 16 & 255) <= p >> 24 && (p >> 8 & 255) <= p >> 24 && (p & 255) <= p >> 24);
                    }
                }
        }
    }

    [Fact]
    public void Frog_brings_an_umbrella_only_for_rain()
    {
        uint[] dry = new uint[20 * 22], wet = new uint[20 * 22];
        CompanionArt.Compose(dry, CompanionKind.Frog, Weather.Snow, 5, -1000);
        CompanionArt.Compose(wet, CompanionKind.Frog, Weather.Rain, 5, -1000);
        Assert.All(dry[..60], p => Assert.Equal(0u, p));
        Assert.True(wet[..120].Count(p => p != 0) > 30);
    }

    [Fact]
    public void Hoot_is_heard_only_with_sound_on()
    {
        static double Loudness(Sound sound, bool hoot)
        {
            var synth = new SoundSynth(32000);
            var buffer = new short[32000 * 2];
            synth.Fill(buffer, sound, true);
            if (hoot) synth.Hoot();
            synth.Fill(buffer, sound, true);
            return buffer.Average(s => Math.Abs((double)s));
        }
        var quiet = new Sound { Muted = false, Volume = 60, Rain = 0, Fire = 0, Wind = 0 };
        Assert.True(Loudness(quiet, true) > Loudness(quiet, false) + 100);
        Assert.Equal(0, Loudness(quiet with { Muted = true }, true));
    }

    // ---- settings and updates

    [Fact]
    public void Animal_settings_survive_saving_and_are_repaired()
    {
        var c = CozyConfig.FromJson("""{"version":2,"visitors":{"size":99,"group":500,"minutes":-4},"friends":{"bee":true,"areaSize":7,"areaX":-1}}""");
        Assert.Equal((3, 12, 1), (c.Visitors.Size, c.Visitors.Group, c.Visitors.Minutes));
        Assert.Equal((true, 1.0, 0.0), (c.Friends.Bee, c.Friends.AreaSize, c.Friends.AreaX));
        c.Companion.Pets = [new() { Id = "Capybara", Position = 0.4 }];
        var back = CozyConfig.FromJson(c.ToJson());
        Assert.Equal((c.Visitors, c.Friends), (back.Visitors, back.Friends));
        Assert.Equal(c.ToJson(), back.ToJson());
        var fresh = CozyConfig.FromJson("""{"version":2}""");
        Assert.True(fresh.Visitors.Enabled && !fresh.Friends.Any && fresh.Companion.Antics);
        Assert.NotNull(CozyConfig.FromJson("""{"version":2,"visitors":null,"friends":null}""").Visitors);
    }

    static string Answer(string tag, string asset = "https://github.com/CocoThePirate/CozyDesk/releases/download/v9/CozyDesk-Setup.msi", string page = "https://github.com/CocoThePirate/CozyDesk/releases/tag/v9") =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{page}}","assets":[{"browser_download_url":"https://github.com/CocoThePirate/CozyDesk/releases/download/v9/CozyDesk.exe"},{"browser_download_url":"{{asset}}"}]}""";

    [Fact]
    public void Updates_are_recognised_by_version()
    {
        var release = UpdateCheck.Parse(Answer("v1.6.0"))!;
        Assert.EndsWith("CozyDesk-Setup.msi", release.Installer);
        Assert.True(UpdateCheck.IsNewer(release, new(1, 5, 0, 0)));
        Assert.False(UpdateCheck.IsNewer(release, new(1, 6, 0, 0)));
        Assert.False(UpdateCheck.IsNewer(release, new(1, 10)));
        Assert.True(UpdateCheck.IsNewer(UpdateCheck.Parse(Answer("v1.10"))!, new(1, 9, 3, 0)));
    }

    [Fact]
    public void The_Mac_finds_its_own_download()
    {
        string both = Answer("v2.1.0", asset: "https://github.com/CocoThePirate/CozyDesk/releases/download/v9/CozyDesk-Mac.dmg")
            .Replace("CozyDesk.exe", "CozyDesk-Setup.msi");
        Assert.EndsWith("CozyDesk-Mac.dmg", UpdateCheck.Parse(both, ".dmg")!.Installer);
        Assert.EndsWith("CozyDesk-Setup.msi", UpdateCheck.Parse(both)!.Installer);
        Assert.Equal("", UpdateCheck.Parse(Answer("v2.1.0"), ".dmg")!.Installer); // a release with no Mac download yet
    }

    [Fact]
    public void Update_links_must_lead_to_this_project()
    {
        Assert.Equal("", UpdateCheck.Parse(Answer("v9.0", asset: "https://evil.example/CozyDesk-Setup.msi"))!.Installer);
        Assert.Null(UpdateCheck.Parse(Answer("v9.0", page: "https://github.com.evil.example/")));
        foreach (var bad in new[] { "", "<html>", "[]", "{}", """{"message":"API rate limit exceeded"}""", Answer("soon") }) Assert.Null(UpdateCheck.Parse(bad));
    }
}
