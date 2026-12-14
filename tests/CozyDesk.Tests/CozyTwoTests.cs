using CozyDesk.Core;

namespace CozyDesk.Tests;

/// <summary>What arrived with 2.0: visits, tossing, bedtime, following, calm and quiet.</summary>
public sealed class CozyTwoTests
{
    const float W = 1920, G = 1032, Step = 1 / 30f, Body = 60, Tall = 66;

    static Stage At(Ledge[]? ledges = null, bool sleepy = false, long favourite = 0, bool roam = true, bool focus = false) =>
        new() { Width = W, Ground = G, Scale = 1, Body = Body, Tall = Tall, Roam = roam, Sleepy = sleepy, Favourite = favourite, Focus = focus, Ledges = ledges ?? [] };

    static Troupe Of(uint seed, params (CompanionKind Kind, double Home, float Size)[] pets)
    {
        var t = new Troupe(seed);
        t.Cast([.. pets.Select(p => new Role(p.Kind.ToString(), Talents.Of(p.Kind), p.Home, p.Size))]);
        t.Update(Step, At());
        return t;
    }

    static void Run(Troupe t, float seconds, Func<bool>? until = null, Ledge[]? ledges = null, bool sleepy = false, long favourite = 0, bool roam = true)
    {
        for (float time = 0; time < seconds; time += Step)
        {
            t.Update(Step, At(ledges, sleepy, favourite, roam));
            if (until?.Invoke() == true) return;
        }
        if (until is not null) Assert.Fail("never happened");
    }

    // ---- sizes

    [Fact]
    public void Each_pet_has_its_own_size_and_stays_on_the_screen()
    {
        var t = Of(3, (CompanionKind.Cat, 0, 1), (CompanionKind.Fox, 1, 4));
        Assert.Equal((60f, 240f), (t.Pets[0].Body, t.Pets[1].Body));
        Assert.Equal((30f, W - 120), (t.Pets[0].X, t.Pets[1].X));
        // A small one can nap right beside a large one, further out than it would beside a small one.
        t.Suggest(Company.Nap, At());
        Run(t, 60, () => t.Pets.All(p => p.Pose == Pose.Sleep));
        Assert.InRange(MathF.Abs(t.Pets[0].X - t.Pets[1].X), 60, 220);
    }

    [Fact]
    public void Older_settings_and_codes_give_everyone_the_shared_size()
    {
        var c = CozyConfig.FromJson("""{"version":3,"companion":{"size":2.5,"pets":[{"id":"Cat"},{"id":"Owl","position":0.2}]}}""");
        Assert.Equal([2.5, 2.5], c.Companion.Pets.Select(p => p.Size));
        Assert.Equal(1, CozyConfig.FromJson("""{"version":4,"companion":{"size":2.5,"pets":[{"id":"Cat"}]}}""").Companion.Pets[0].Size);

        c.Companion.Pets[0].Size = 1.75;
        var sent = ShareCode.Read(ShareCode.Write(c), new())!;
        Assert.Equal([1.75, 2.5], sent.Companion.Pets.Select(p => p.Size));
        // Made by 1.6: snow, cat and mug at 2x.
        var bytes = new List<byte> { 1, 0, 80, 20, 40, 35, 20, 110, 30, 13, 40, 2 << 4, 0, 125, 2, 50 };
        byte crc = 0x5A;
        foreach (byte b in bytes) { crc ^= b; for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 7 : crc << 1); }
        bytes.Add(crc);
        var old = ShareCode.Read("cozy://" + Convert.ToBase64String([.. bytes]).TrimEnd('=').Replace('+', '-').Replace('/', '_'), new())!;
        Assert.Equal([("Cat", 2.0), ("Mug", 2.0)], old.Companion.Pets.Select(p => (p.Id, p.Size)));
    }

    // ---- bedtime

    [Fact]
    public void Everyone_tucks_in_when_nobody_is_there_and_wakes_at_once()
    {
        var t = Of(4, (CompanionKind.Cat, 0.2f, 1), (CompanionKind.Gecko, 0.6f, 1), (CompanionKind.Mug, 0.9f, 1));
        Run(t, 3, () => t.Pets.All(p => p.Blanket && p.Pose == Pose.Sleep), sleepy: true);
        var at = t.Pets.Select(p => (p.X, p.Y)).ToArray();
        Run(t, 600, sleepy: true);
        Assert.Equal(at, t.Pets.Select(p => (p.X, p.Y)));
        Assert.Equal(0, t.Mornings);
        t.Update(Step, At());
        Assert.Equal(1, t.Mornings);
        Assert.DoesNotContain(t.Pets, p => p.Blanket || p.Pose == Pose.Sleep);
        Assert.False(t.Fetch(500, true) && At(sleepy: true).Sleepy && t.Company == Company.None);
    }

    // ---- follow

    [Fact]
    public void First_pet_keeps_to_the_window_in_use_however_high()
    {
        Ledge editor = new(160, 400, 1500, 180), chat = new(320, 900, 1800, 600);
        var t = Of(6, (CompanionKind.Cat, 0.1f, 1), (CompanionKind.Fox, 0.5f, 1));
        Run(t, 20, () => t.Pets[0].Y == 180 && t.Pets[0].AtEase, [editor, chat], favourite: 160);
        Run(t, 200, null, [editor, chat], favourite: 160);
        Assert.Equal(180, t.Pets[0].Y);
        // Another window comes to the front.
        Run(t, 20, () => t.Pets[0].Y == 600 && t.Pets[0].AtEase, [editor, chat], favourite: 320);
        // It is dragged somewhere else: down, and back up again.
        var moved = chat with { Y = 700, Left = 300, Right = 1200 };
        Run(t, 20, () => t.Pets[0].Y == 700 && t.Pets[0].AtEase, [editor, moved], favourite: 320);
        // Nothing to sit on: back to ordinary life.
        Run(t, 10, () => t.Pets[0].Y == G, [], favourite: 999);
    }

    [Fact]
    public void Following_works_even_when_exploring_is_off()
    {
        Ledge editor = new(160, 400, 1500, 300);
        var t = Of(6, (CompanionKind.Cat, 0.9f, 1), (CompanionKind.Fox, 0.5f, 1));
        float fox = t.Pets[1].X;
        Run(t, 20, () => t.Pets[0].Y == 300, [editor], favourite: 160, roam: false);
        Run(t, 60, null, [editor], favourite: 160, roam: false);
        Assert.Equal((300f, fox, G), (t.Pets[0].Y, t.Pets[1].X, t.Pets[1].Y));
        Run(t, 20, () => t.Pets[0].Y == G && t.Pets[0].AtEase, [editor], favourite: 0, roam: false);
    }

    // ---- toss

    [Fact]
    public void A_thrown_ball_flies_bounces_rests_and_crumbles()
    {
        var b = new Ball();
        b.Scoop(BallKind.Snow, 300, 1000);
        for (int i = 1; i <= 10; i++) { b.Carry(300 + i * 25, 1000 - i * 18); b.Update(Step, W, G, 1); }
        b.Throw();
        float highest = G, time = 0;
        while (b.State == BallState.Flying && time < 12)
        {
            b.Update(Step, W, G, 1);
            time += Step;
            highest = Math.Min(highest, b.Y);
            Assert.InRange(b.X, 0, W);
            Assert.InRange(b.Y, 0, G);
        }
        Assert.Equal(BallState.Resting, b.State);
        Assert.True(b.X > 700 && highest < 800, $"{b.X} {highest}");
        Assert.True(b.Catchable);
        int frames = 0;
        while (!b.Update(Step, W, G, 1)) Assert.True(++frames < 600);
        Assert.Equal(BallState.None, b.State);
        b.Throw(); // nothing in hand
        Assert.Equal(BallState.None, b.State);
    }

    [Fact]
    public void Scooping_takes_what_is_there()
    {
        ParticleField Field(Weather weather)
        {
            var f = new ParticleField(7);
            f.SetBounds(1920, 1080, G, 1);
            for (int i = 0; i < 1500; i++) f.Update(Step, new Scene { Weather = weather, Density = 100, FallSpeed = 3 }, 1, false);
            return f;
        }
        var snow = Field(Weather.Snow);
        float before = snow.Pile[480];
        Assert.Equal(BallKind.Snow, snow.Scoop(960));
        Assert.True(snow.Pile[480] < before * 0.3f);
        Assert.Equal(BallKind.Leaves, Field(Weather.Autumn).Scoop(960));
        Assert.Equal(BallKind.Petals, Field(Weather.Sakura).Scoop(960));
        Assert.Equal(BallKind.Yarn, Field(Weather.Rain).Scoop(960));
        int count = snow.Count;
        snow.Burst(900, 1000, BallKind.Yarn);
        Assert.Equal(count, snow.Count);
        snow.Burst(900, 1000, BallKind.Snow);
        Assert.True(snow.Count > count);
    }

    [Fact]
    public void Players_run_for_the_ball_and_one_of_them_gets_it()
    {
        var t = Of(8, (CompanionKind.Cat, 0.1f, 1), (CompanionKind.Mug, 0.5f, 1), (CompanionKind.Fox, 0.9f, 1));
        float mug = t.Pets[1].X;
        Assert.True(t.Fetch(1200, false));
        Run(t, 1);
        Assert.Null(t.TakeCatcher());
        Pet? winner = null;
        Run(t, 15, () => { t.Fetch(1200, true); return (winner = t.TakeCatcher()) is not null; });
        Assert.Equal("Fox", winner!.Id); // it was nearer
        Assert.Null(t.TakeCatcher());
        Assert.Equal(mug, t.Pets[1].X);
        Assert.False(Of(8, (CompanionKind.Mug, 0.5f, 1)).Fetch(500, true));
    }

    // ---- visits

    [Fact]
    public void A_pet_leaves_by_the_side_and_comes_back_to_its_spot()
    {
        var t = Of(9, (CompanionKind.Fox, 0.8f, 2), (CompanionKind.Mug, 0.3f, 1));
        var p = t.Traveller()!;
        Assert.Equal("Fox", p.Id);
        t.Depart(p, At());
        Run(t, 30, () => p.Away);
        Assert.Null(t.Traveller());
        Run(t, 120);
        Assert.True(p.Away);
        t.Cast([new("Fox", Talents.Of(CompanionKind.Fox), 0.8, 2), new("Mug", default, 0.3)]); // settings were touched meanwhile
        Assert.True(p.Away);
        t.Return(p, At());
        Run(t, 30, () => !p.Moving);
        Assert.Equal(60 + 0.8f * (W - 120), p.X, 1f);
        Assert.Null(Of(9, (CompanionKind.Mug, 0.3f, 1)).Traveller());
    }

    [Fact]
    public void Even_a_gecko_leaves_through_the_door_and_not_up_the_wall()
    {
        var t = Of(9, (CompanionKind.Gecko, 0.8f, 1));
        t.Depart(t.Pets[0], At());
        Run(t, 40, () => t.Pets[0].Away);
        Assert.Equal(Side.Floor, t.Pets[0].Side);
    }

    [Fact]
    public void A_guest_stands_by_somebody_stays_a_while_and_goes()
    {
        var t = Of(10, (CompanionKind.Cat, 0.5f, 1));
        Assert.True(t.Welcome(CompanionKind.Fox, 2, At()));
        Assert.False(t.Welcome(CompanionKind.Owl, 1, At()));
        var guest = t.GuestHere!;
        Assert.True(guest.X < 0 || guest.X > W);
        Run(t, 60, () => !guest.Moving);
        Assert.InRange(MathF.Abs(guest.X - t.Pets[0].X), 40, 200);
        t.Cast([new("Cat", Talents.Of(CompanionKind.Cat), 0.5), new("Owl", Talents.Of(CompanionKind.Owl), 0.2)]);
        Assert.Equal(["Cat", "Owl", "Fox"], t.Pets.Select(p => p.Id));
        Run(t, 200, () => t.GuestHere is null);
        Assert.True(t.TakeGuestLeft());
        Assert.False(t.TakeGuestLeft());
    }

    /// <summary>Two desktops with a wire between them that can lose letters.</summary>
    sealed class Wire(int lostInTen = 0)
    {
        public readonly LinkBrain A = new(11, 5) { Name = "Ann" }, B = new(22, 9) { Name = "Bo" };
        public readonly List<News> NewsA = [], NewsB = [];
        readonly Random _random = new(4);
        public double Now;
        public bool Cut;

        public void Run(double seconds)
        {
            for (double end = Now + seconds; Now < end; Now += 0.1)
            {
                foreach (var l in A.Update(Now, (long)Now)) Carry(l, B);
                foreach (var l in B.Update(Now, (long)Now)) Carry(l, A);
                while (A.TryNews(out var n)) NewsA.Add(n);
                while (B.TryNews(out var n)) NewsB.Add(n);
            }
        }

        void Carry(Letter l, LinkBrain to)
        {
            if (Cut || _random.Next(10) < lostInTen) return;
            to.Receive(l, Now, (long)Now);
            to.Receive(l, Now, (long)Now); // networks may also deliver twice
            (to == A ? B : A).Receive(l, Now, (long)Now); // and a broadcast comes back to whoever sent it
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void A_visit_goes_there_and_back_even_when_letters_go_missing(int lost)
    {
        var w = new Wire(lost);
        w.Run(40);
        Assert.Equal((1, 1, "Bo"), (w.A.Friends, w.B.Friends, w.A.FriendNames));
        Assert.True(w.A.AskToVisit(CompanionKind.Cat, 2.5f, w.Now, (long)w.Now));
        Assert.False(w.A.AskToVisit(CompanionKind.Fox, 1, w.Now, (long)w.Now)); // one at a time
        w.Run(4);
        Assert.Equal(LinkNews.PetMayLeave, Assert.Single(w.NewsA).What);
        Assert.Empty(w.NewsB); // still walking to the edge
        w.A.Left(w.Now, (long)w.Now);
        w.Run(4);
        Assert.Equal(new News(LinkNews.GuestArrives, (byte)CompanionKind.Cat, 2.5f, "Ann"), Assert.Single(w.NewsB));
        Assert.True(w.A.PetIsAway && w.B.HasGuest);
        w.B.GuestLeft(w.Now, (long)w.Now);
        w.Run(4);
        Assert.Equal([LinkNews.PetMayLeave, LinkNews.PetReturns], w.NewsA.Select(n => n.What));
        Assert.False(w.A.PetIsAway || w.B.HasGuest);
    }

    [Fact]
    public void A_pet_always_comes_home_when_the_line_goes_dead()
    {
        var w = new Wire();
        w.Run(20);
        w.A.AskToVisit(CompanionKind.Cat, 1, w.Now, (long)w.Now);
        w.Run(3);
        w.A.Left(w.Now, (long)w.Now);
        w.Run(3);
        w.Cut = true;
        w.Run(60);
        Assert.Contains(w.NewsA, n => n.What == LinkNews.PetReturns);
        Assert.Equal((0, 0, false), (w.A.Friends, w.B.Friends, w.B.HasGuest));
        w.Cut = false;
        w.Run(20);
        Assert.Equal((1, 1), (w.A.Friends, w.B.Friends));
    }

    [Fact]
    public void Visits_can_be_declined_and_mugs_do_not_travel()
    {
        var w = new Wire();
        w.B.Visits = false;
        w.Run(20);
        w.A.AskToVisit(CompanionKind.Cat, 1, w.Now, (long)w.Now);
        w.Run(4);
        Assert.Equal(LinkNews.VisitRefused, Assert.Single(w.NewsA).What);
        w.B.Visits = true;
        w.A.AskToVisit(CompanionKind.Mug, 1, w.Now, (long)w.Now);
        w.Run(4);
        Assert.Equal(LinkNews.VisitRefused, w.NewsA[^1].What);
        Assert.Empty(w.NewsB);
    }

    [Fact]
    public void Gusts_arrive_once_and_cannot_be_used_to_pester()
    {
        var w = new Wire();
        w.Run(20);
        Assert.True(w.A.SendGust(Weather.Sakura, w.Now, (long)w.Now));
        Assert.False(w.A.SendGust(Weather.Sakura, w.Now, (long)w.Now));
        w.Run(3);
        Assert.Equal(new News(LinkNews.GustArrives, (byte)Weather.Sakura, 1, "Ann"), Assert.Single(w.NewsB));
        // Somebody with a changed program sends a hundred at once.
        for (ulong i = 0; i < 100; i++) w.B.Receive(new(LinkMessage.Gust, 11, 900000 + i, (long)w.Now, 1, 0, "Ann"), w.Now + 2, (long)w.Now);
        w.Run(1);
        Assert.InRange(w.NewsB.Count, 1, 2);
        // An old letter played back later is ignored.
        w.B.Receive(new(LinkMessage.Gust, 11, 5, (long)w.Now - 5000, 1, 0, "Ann"), w.Now + 60, (long)w.Now);
        Assert.False(w.B.TryNews(out _));
    }

    [Fact]
    public void Only_the_same_room_can_read_a_letter()
    {
        byte[] key = LinkSeal.KeyFrom("Maple-otter cocoa_quilt-4821"), other = LinkSeal.KeyFrom("maple-otter-cocoa-quilt-4822");
        Assert.Equal(key, LinkSeal.KeyFrom("  maple otter – cocoa quilt 4821 "));
        var letter = new Letter(LinkMessage.Arrive, 7, 8, 1234567, 2, 40, "Zoë");
        var data = LinkSeal.Close(key, letter);
        Assert.True(data.Length <= LinkSeal.MaxBytes);
        Assert.Equal(letter, LinkSeal.Open(key, data));
        Assert.NotEqual(data, LinkSeal.Close(key, letter));
        Assert.Null(LinkSeal.Open(other, data));
        for (int i = 0; i < data.Length; i++)
        {
            var bent = data.ToArray();
            bent[i] ^= 1;
            Assert.Null(LinkSeal.Open(key, bent));
        }
        var random = new Random(2);
        for (int i = 0; i < 500; i++) { var junk = new byte[random.Next(400)]; random.NextBytes(junk); Assert.Null(LinkSeal.Open(key, junk)); }
    }

    [Fact]
    public void Room_codes_are_good_and_names_are_tidy()
    {
        var rooms = Enumerable.Range(0, 200).Select(_ => LinkSeal.NewRoom()).ToHashSet();
        Assert.Equal(200, rooms.Count);
        Assert.All(rooms, r => { Assert.True(LinkSeal.IsGoodRoom(r)); Assert.Matches("^([a-z]+-){4}[0-9]{4}$", r); });
        Assert.False(LinkSeal.IsGoodRoom("1234"));
        Assert.Equal("Robert DROP", LinkSeal.CleanName(" Robert<>;&\n DROP‮ "));
        Assert.Equal(20, LinkSeal.CleanName(new string('a', 99)).Length);
        var c = CozyConfig.FromJson("""{"link":{"enabled":true,"room":"short","name":"<b>Sam</b>","address":null}}""");
        Assert.False(c.Link.Active);
        Assert.Equal("bSamb", c.Link.Name);
        Assert.False(new CozyConfig().Link.Enabled);
    }

    // ---- calm, quiet and screens

    [Fact]
    public void Switching_off_fades_for_just_over_a_second_without_removing_anything()
    {
        var r = new Ramp();
        for (int i = 0; i < 60; i++) r.Update(0.1, true, 4);
        Assert.Equal((1f, 1f), (r.Value, r.Presence));
        double time = 0;
        float last = 1;
        while (!r.IsOff)
        {
            r.Update(Step, false, 4);
            time += Step;
            Assert.Equal(1, r.Value);
            Assert.True(r.Presence <= last && last - r.Presence < 0.06f, "no sudden steps");
            last = r.Presence;
        }
        Assert.InRange(time, 1.1, 1.3);
        r.Update(Step, true, 4); // a fresh start gathers again
        Assert.True(r.Value < 0.01f);
    }

    [Fact]
    public void Changing_your_mind_halfway_carries_on_from_there()
    {
        var r = new Ramp();
        for (int i = 0; i < 60; i++) r.Update(0.1, true, 4);
        for (int i = 0; i < 15; i++) r.Update(Step, false, 4);
        float half = r.Presence;
        r.Update(Step, true, 4);
        Assert.True(r.Presence > half && r.Value == 1);
    }

    [Fact]
    public void Nothing_is_seen_near_the_pointer_and_snow_parts_around_it()
    {
        var f = new ParticleField(5);
        f.SetBounds(1920, 1080, G, 1);
        Assert.Equal(1, f.HushAt(900, 500));
        f.SetHush(900, 500, 120);
        Assert.Equal((0f, 0f, 1f), (f.HushAt(900, 500), f.HushAt(960, 560), f.HushAt(1040, 500)));
        var scene = new Scene { Density = 100 };
        int Inside()
        {
            int total = 0;
            for (int i = 0; i < 600; i++)
            {
                f.Update(Step, scene, 1);
                if (i > 300) foreach (var p in f.Particles) if (p.Motion == Motion.Falling && MathF.Abs(p.X - 900) < 60 && MathF.Abs(p.Y - 500) < 60) total++;
            }
            return total;
        }
        int parted = Inside();
        f.SetHush(0, 0, 0);
        Assert.True(parted < Inside() / 2, $"{parted}");
    }

    [Fact]
    public void Each_screen_shows_what_it_was_given()
    {
        Scene main = new() { Weather = Weather.Snow }, rain = new() { Weather = Weather.Rain };
        Assert.Null(ScreenScene.SceneFor(null, false, main));
        Assert.Same(main, ScreenScene.SceneFor(null, true, main));
        Assert.Null(ScreenScene.SceneFor(new() { On = false, Scene = rain }, true, main));
        Assert.Same(rain, ScreenScene.SceneFor(new() { Scene = rain }, false, main));
        Assert.Same(main, ScreenScene.SceneFor(new(), false, main));
        var c = CozyConfig.FromJson("""{"screens":[{"monitor":"B","scene":{"weather":"Rain","density":900}},null,{"monitor":" "}]}""");
        Assert.Equal((Weather.Rain, 100.0), (Assert.Single(c.Screens).Scene!.Weather, c.Screens[0].Scene!.Density));
        Assert.Equal(c.ToJson(), CozyConfig.FromJson(c.ToJson()).ToJson());
    }

    [Fact]
    public void Gust_crosses_the_screen_and_goes()
    {
        foreach (var weather in Enum.GetValues<Weather>())
        {
            var f = new ParticleField(5);
            f.SetBounds(1920, 1080, G, 1);
            f.Gust(weather, true);
            Assert.InRange(f.Count, 60, ParticleField.MaxSplashes);
            float start = f.Particles.ToArray().Average(p => p.X);
            for (int i = 0; i < 30; i++) f.Update(Step, new Scene(), 0);
            Assert.True(f.Particles.ToArray().Average(p => p.X) > start + 600);
            for (int i = 0; i < 160; i++) f.Update(Step, new Scene(), 0);
            Assert.Equal(0, f.Count);
        }
    }

    // ---- pictures

    [Fact]
    public void Gecko_is_never_still_for_long()
    {
        var acts = new IdleActs(7);
        var seen = new HashSet<IdleAct>();
        int count = 0;
        var before = IdleAct.None;
        for (float clock = 0; clock < 600 * CompanionArt.TicksPerSecond; clock += 0.5f)
        {
            acts.Update(clock, CompanionKind.Gecko, Weather.Snow, default, false);
            if (acts.Act != IdleAct.None && before == IdleAct.None) { count++; seen.Add(acts.Act); }
            before = acts.Act;
        }
        Assert.InRange(count, 20, 70); // in ten minutes
        Assert.Superset(new HashSet<IdleAct> { IdleAct.Lick, IdleAct.Wag, IdleAct.PushUps, IdleAct.Snap, IdleAct.LookAbout }, seen);
    }

    [Fact]
    public void Blankets_cover_the_body_and_leave_the_face()
    {
        foreach (var (w, h) in new[] { (20, 22), (40, 44) })
            foreach (var kind in Enum.GetValues<CompanionKind>())
            {
                uint[] bare = new uint[w * h], covered = new uint[w * h], scratch = new uint[w * h];
                var look = new PetLook(kind, Pose.Sleep, Weather.Snow, 5, -100);
                PetPainter.Compose(bare, scratch, w, h, w > 20, look);
                PetPainter.Compose(covered, scratch, w, h, w > 20, look with { Blanket = true });
                int changed = bare.Zip(covered).Count(p => p.First != p.Second), solid = bare.Count(p => p != 0);
                Assert.InRange(changed, solid * 0.2, solid * 0.85);
                Assert.All(bare.Zip(covered), p => Assert.Equal(p.First == 0, p.Second == 0)); // same outline
            }
    }

    [Fact]
    public void Emotes_and_balls_are_drawn_and_distinct()
    {
        var seen = new HashSet<string>();
        foreach (var e in Enum.GetValues<Emote>())
        {
            var px = new uint[EmoteArt.Width * EmoteArt.Height];
            EmoteArt.Compose(px, e, 1);
            Assert.Equal(e == Emote.None, px.All(p => p == 0));
            Assert.True(seen.Add(string.Join(',', px)));
            EmoteArt.Compose(px, e, 0);
        }
        foreach (var kind in Enum.GetValues<BallKind>())
            for (int turn = 0; turn < 4; turn++)
            {
                var px = new uint[Ball.Size * Ball.Size];
                Ball.Compose(px, kind, turn);
                Assert.InRange(px.Count(p => p != 0), 50, 80);
                Assert.True(seen.Add(string.Join(',', px)));
            }
    }
}
