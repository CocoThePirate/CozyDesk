using CozyDesk.Core;

namespace CozyDesk.Tests;

/// <summary>3.0: groups, focusing together, the scrapbook, holidays and catching snowflakes.</summary>
public class CozyThreeTests
{
    /// <summary>Several desktops on one network: every letter reaches everyone, sometimes twice.</summary>
    sealed class Room
    {
        public readonly List<LinkBrain> All = [];
        public readonly Dictionary<LinkBrain, List<News>> News = [];
        public readonly byte[] Key = LinkSeal.KeyFrom("acorn-amber-apple-aspen-1234");
        public double Now = 1000;

        public Room(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                var b = new LinkBrain((ulong)(i + 1) * 11, (uint)(i * 7 + 3)) { Name = names[i] };
                All.Add(b);
                News[b] = [];
            }
        }

        public LinkBrain this[int i] => All[i];

        public void Run(double seconds)
        {
            for (double end = Now + seconds; Now < end; Now += 0.05)
            {
                foreach (var from in All)
                    foreach (var l in from.Update(Now, (long)Now))
                    {
                        var opened = LinkSeal.Open(Key, LinkSeal.Close(Key, l))!.Value;
                        foreach (var to in All) { to.Receive(opened, Now, (long)Now); to.Receive(opened, Now, (long)Now); }
                    }
                foreach (var b in All) while (b.TryNews(out var n)) News[b].Add(n);
            }
        }
    }

    [Fact]
    public void In_a_group_a_visit_goes_to_the_friend_asked_and_nobody_else()
    {
        var room = new Room("Ann", "Bo", "Cy");
        room.Run(20);
        Assert.Equal(2, room[0].Friends);
        Assert.True(room[0].AskToVisit(CompanionKind.Fox, 1, room.Now, (long)room.Now, to: room[2].Self));
        room.Run(3);
        room[0].Left(room.Now, (long)room.Now);
        room.Run(3);
        Assert.Equal(room[2].Self, room[0].Host);
        Assert.Contains(room.News[room[2]], n => n.What == LinkNews.GuestArrives);
        Assert.DoesNotContain(room.News[room[1]], n => n.What == LinkNews.GuestArrives);
        Assert.Equal(0ul, room[1].GuestFrom);
    }

    [Fact]
    public void Left_by_itself_a_visit_in_a_group_picks_one_friend()
    {
        var room = new Room("Ann", "Bo", "Cy", "Di");
        room.Run(20);
        Assert.True(room[0].AskToVisit(CompanionKind.Cat, 1, room.Now, (long)room.Now));
        room.Run(3);
        room[0].Left(room.Now, (long)room.Now);
        room.Run(3);
        Assert.NotEqual(0ul, room[0].Host);
        Assert.Equal(1, room.All.Skip(1).Count(b => room.News[b].Any(n => n.What == LinkNews.GuestArrives)));
    }

    [Fact]
    public void Each_edge_of_the_screen_leads_to_a_different_friend_in_a_group()
    {
        var room = new Room("Ann", "Bo", "Cy");
        room.Run(20);
        ulong right = room[1].Neighbour(true), left = room[1].Neighbour(false);
        Assert.NotEqual(right, left);
        Assert.Contains(right, new[] { room[0].Self, room[2].Self });
        Assert.True(room[1].SendToss([1, 1, 100, 10, 0, 20, 0], room.Now, (long)room.Now, right));
        room.Run(3);
        var catcher = room.All.Single(b => b.Self == right);
        var other = room.All.Single(b => b.Self == left);
        Assert.Single(room.News[catcher], n => n.What == LinkNews.TossArrives);
        Assert.DoesNotContain(room.News[other], n => n.What == LinkNews.TossArrives);

        // With just two, both edges lead to the one friend.
        var pair = new Room("Ann", "Bo");
        pair.Run(20);
        Assert.Equal(pair[1].Self, pair[0].Neighbour(true));
        Assert.Equal(pair[1].Self, pair[0].Neighbour(false));
    }

    [Fact]
    public void Friends_can_focus_together_and_leave_early()
    {
        var room = new Room("Ann", "Bo", "Cy");
        room.Run(20);
        room[0].InviteFocus(25, room.Now, (long)room.Now);
        room.Run(2);
        Assert.Contains(room.News[room[1]], n => n.What == LinkNews.FocusInvite && n.Kind == 25 && n.From == "Ann");
        var join = room[1].JoinFocus(room.Now, (long)room.Now);
        Assert.NotNull(join);
        Assert.Equal(25, join.Value.Minutes);
        Assert.InRange(join.Value.Seconds, 25 * 60 - 5, 25 * 60);
        room.Run(2);
        Assert.NotNull(room[2].JoinFocus(room.Now, (long)room.Now));
        room.Run(3);
        // Everyone knows everyone else is in, including the two who joined.
        Assert.Equal(["Bo", "Cy"], room[0].FocusBuddies.Order());
        Assert.Equal(["Ann", "Cy"], room[1].FocusBuddies.Order());
        Assert.Equal(["Ann", "Bo"], room[2].FocusBuddies.Order());
        room[2].LeaveFocus(room.Now, (long)room.Now);
        room.Run(3);
        Assert.Equal(["Bo"], room[0].FocusBuddies);
        Assert.False(room[2].FocusingTogether);
        // An invitation is not offered again once taken up, nor to someone already in a session.
        Assert.Null(room[1].Invitation((long)room.Now));
    }

    [Fact]
    public void An_invitation_too_close_to_its_end_is_not_offered()
    {
        var room = new Room("Ann", "Bo");
        room.Run(20);
        room[0].InviteFocus(1, room.Now, (long)room.Now); // a minute: nothing worth joining
        room.Run(2);
        Assert.Null(room[1].Invitation((long)room.Now));
    }

    [Fact]
    public void Older_friends_still_get_visits_the_old_way()
    {
        // A version 2 friend says so in its hello; asking it carries no address, so it can answer as it always did.
        var room = new Room("Ann", "Bo");
        room.Run(20);
        var old = new Letter(LinkMessage.Hello, 999, 1, (long)room.Now, 0, 2, "Old");
        room[0].Receive(old, room.Now, (long)room.Now);
        Assert.True(room[0].Speaks2(999));
        Assert.False(room[0].Speaks3(999));
    }

    // ---------------------------------------------------------------- the scrapbook

    [Fact]
    public void Round_numbers_are_celebrated_once()
    {
        var book = new Scrapbook();
        Assert.Null(book.Fell(Weather.Snow, 999));
        var m = book.Fell(Weather.Snow, 5);
        Assert.Equal("1,000 snowflakes have fallen!", m?.Text);
        Assert.Null(book.Fell(Weather.Snow, 5));
        Assert.Equal("10,000 snowflakes have fallen!", book.Fell(Weather.Snow, 20_000)?.Text); // the biggest passed
        Assert.Null(book.Fell(Weather.Fireflies, 50));
        for (int i = 0; i < 9; i++) Assert.Null(book.Threw());
        Assert.Equal("10 snowballs thrown!", book.Threw()?.Text);
        Assert.Null(book.Focused(50));
        Assert.Equal("1 hour of focus!", book.Focused(25)?.Text);
        var walk = book.Walk("Cat", 10_001);
        Assert.Equal(("Cat", Gift.Paw), (walk?.Who, walk?.Gift ?? Gift.None));
        Assert.True(book.Dirty);
    }

    [Fact]
    public void The_scrapbook_keeps_postcards_gifts_and_fights_and_reads_back()
    {
        var book = new Scrapbook();
        book.Keep(new("Good luck!", Gift.Clover), "Ann", false, new DateTime(2026, 12, 15));
        book.Keep(new("", Gift.Snowflake), "Bo", true, new DateTime(2026, 12, 16));
        book.Keep(default, "Nobody", false, DateTime.Now); // nothing to keep
        book.Fought("Bo", true);
        book.Fought("bo", false);
        book.Walk("Fox", 1234.5);
        var back = Scrapbook.FromJson(book.ToJson());
        Assert.Equal(2, back.Keepsakes.Count);
        Assert.Equal(("Good luck!", Gift.Clover, "Ann", false), (back.Keepsakes[0].Note, back.Keepsakes[0].Gift, back.Keepsakes[0].From, back.Keepsakes[0].Souvenir));
        Assert.True(back.Keepsakes[1].Souvenir);
        Assert.Equal(1, back.Gifts[Gift.Snowflake]);
        var fight = Assert.Single(back.Fights);
        Assert.Equal((1, 1), (fight.Wins, fight.Losses));
        Assert.Equal(1234.5, back.Stats.Walked["Fox"]);
    }

    [Fact]
    public void A_damaged_scrapbook_starts_afresh_and_odd_values_are_tidied()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cozy-scrapbook-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Scrapbook.PathIn(dir), "{ not json");
            Assert.Empty(Scrapbook.Load(dir).Keepsakes);
            Assert.True(File.Exists(Path.Combine(dir, "scrapbook.corrupt.json")));
            File.WriteAllText(Scrapbook.PathIn(dir), """{"fights":[{"friend":"Bo","wins":-4,"losses":2},null],"gifts":{"Clover":-1,"Coffee":3},"stats":{"walked":{"Cat":-5}},"keepsakes":null}""");
            var book = Scrapbook.Load(dir);
            Assert.Equal((0, 2), (book.Fights[0].Wins, book.Fights[0].Losses));
            Assert.Equal([Gift.Coffee], book.Gifts.Keys);
            Assert.Empty(book.Stats.Walked);
            Assert.Empty(book.Keepsakes);
            book.Keep(new("Hi", Gift.Flower), "Cy", false, DateTime.Now);
            Assert.True(book.Save(dir));
            Assert.False(book.Dirty);
            Assert.Single(Scrapbook.Load(dir).Keepsakes);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void The_journal_counts_what_fell_since_last_time()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cozy-journal-" + Guid.NewGuid().ToString("N"));
        try
        {
            var journal = new Journal(dir);
            var field = new ParticleField(3);
            field.SetBounds(800, 600, 560, 1);
            var scene = new Scene { Weather = Weather.Snow, Density = 60 };
            for (int i = 0; i < 600; i++) field.Update(1 / 30f, scene, 1, false);
            Assert.True(field.Fallen > 0);
            journal.Fell(field, Weather.Snow, true);
            Assert.Equal(field.Fallen, journal.Book.Stats.Snowflakes);
            journal.Fell(field, Weather.Snow, true);
            Assert.Equal(field.Fallen, journal.Book.Stats.Snowflakes); // nothing new
            for (int i = 0; i < 60; i++) field.Update(1 / 30f, scene, 1, false);
            journal.Fell(field, Weather.Snow, false); // switched off: seen, but not counted
            Assert.True(journal.Book.Stats.Snowflakes < field.Fallen);
            journal.Flush();
            Assert.True(File.Exists(Scrapbook.PathIn(dir)));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- holidays and catching

    [Theory]
    [InlineData(1, 1, Holiday.NewYear)]
    [InlineData(2, 14, Holiday.Valentine)]
    [InlineData(10, 31, Holiday.Halloween)]
    [InlineData(12, 20, Holiday.Christmas)]
    [InlineData(12, 26, Holiday.Christmas)]
    [InlineData(12, 27, Holiday.None)]
    [InlineData(12, 19, Holiday.None)]
    [InlineData(7, 4, Holiday.None)]
    public void Holidays_fall_on_their_own_days(int month, int day, Holiday expected) =>
        Assert.Equal(expected, Holidays.On(new DateTime(2027, month, day, 15, 0, 0)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_companion_wears_its_hat_on_its_head(bool detailed)
    {
        int s = detailed ? 2 : 1, w = CompanionArt.Width * s, h = CompanionArt.Height * s;
        foreach (var kind in Enum.GetValues<CompanionKind>())
            foreach (var pose in new[] { Pose.Sit, Pose.Walk, Pose.Sleep })
            {
                var plain = new uint[w * h];
                PetPainter.Compose(plain, new uint[w * h], w, h, detailed, new PetLook(kind, pose, Weather.Snow, 5, -1000) { NoHeart = true });
                var hat = (uint[])plain.Clone();
                Holidays.Dress(hat, w, h, Holiday.Christmas);
                // Something red was added, touching what was there: on the head, not floating above it.
                int changed = 0, touching = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (hat[y * w + x] == plain[y * w + x]) continue;
                        changed++;
                        if (y + 1 < h && plain[(y + 1) * w + x] >> 24 >= 200 || plain[y * w + x] >> 24 >= 200) touching++;
                    }
                Assert.True(changed > 10, $"{kind} {pose}: no hat");
                Assert.True(touching > 0, $"{kind} {pose}: the hat floats");
                var none = (uint[])plain.Clone();
                Holidays.Dress(none, w, h, Holiday.Halloween); // no hat that day
                Assert.Equal(plain, none);
            }
    }

    [Theory]
    [InlineData(false, 1f)]
    [InlineData(true, 2f)]
    [InlineData(true, 2.5f)]
    [InlineData(true, 3f)]
    [InlineData(true, 4f)]
    public void The_hat_stays_on_through_the_whole_of_every_ordinary_animation(bool detailed, float size)
    {
        // Sitting is not still: the cat bats at a flake, sleepers snore, the mug steams and minutes hang overhead.
        // None of that is part of the head, so the hat stays put through all of it.
        int w = (int)MathF.Round(CompanionArt.Width * size), h = (int)MathF.Round(CompanionArt.Height * size);
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        Weather[] all = [Weather.Snow, Weather.Sakura, Weather.Autumn, Weather.Rain, Weather.Fireflies];
        var cases = from kind in Enum.GetValues<CompanionKind>()
                    from pose in new[] { Pose.Sit, Pose.Sleep, Pose.Walk }
                    from weather in pose == Pose.Sit ? all : [Weather.Snow]
                    select (kind, pose, weather);
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            // A petted cat sits up out of its curl, which does move its head, so being petted is a stretch of its own.
            Steady("resting", 0, 180, -1000);
            Steady("petted", 100, 110, 100);

            void Steady(string what, int from, int to, float pettedAt)
            {
                int low = int.MaxValue, high = int.MinValue;
                for (int clock = from; clock < to; clock++)
                {
                    var look = new PetLook(c.kind, c.pose, c.weather, clock, pettedAt) { Stride = clock * 0.23f };
                    var px = new uint[w * h];
                    Companions.Paint(px, new uint[w * h], w, h, detailed, look, null, Holiday.Christmas);
                    int first = Array.IndexOf(px, 0xFFD23A3Fu), top = first < 0 ? -99 : first / w;
                    (low, high) = (Math.Min(low, top), Math.Max(high, top));
                }
                // Breathing or a step moves a head by a pixel or two of the small drawing; only the frog's hop goes higher.
                int most = c is (CompanionKind.Frog, Pose.Walk, _) ? 4 : 2;
                if (low < 0 || high - low > most * size) wrong.Add($"{c.kind} {c.pose} {c.weather} {what}: {low}..{high}");
            }
        });
        Assert.True(wrong.IsEmpty, $"{wrong.Count} hop: " + string.Join("; ", wrong.Order().Take(40)));
    }

    [Theory]
    [InlineData(false, 1f)]
    [InlineData(true, 2f)]
    [InlineData(true, 3f)]
    public void A_hat_neither_moves_for_the_minutes_nor_covers_them(bool detailed, float size)
    {
        int w = (int)MathF.Round(CompanionArt.Width * size), h = (int)MathF.Round(CompanionArt.Height * size);
        foreach (var kind in Enum.GetValues<CompanionKind>())
        {
            uint[] with = Draw(25, Holiday.Christmas), without = Draw(0, Holiday.Christmas), bareheaded = Draw(25, Holiday.None), number = new uint[w * h];
            PetPainter.Number(number, w, h, 25);
            for (int i = 0; i < number.Length; i++)
                if (number[i] != 0) Assert.Equal(bareheaded[i], with[i]);
                else Assert.Equal(without[i], with[i]);

            uint[] Draw(int minutes, Holiday day)
            {
                var px = new uint[w * h];
                Companions.Paint(px, new uint[w * h], w, h, detailed, new PetLook(kind, Pose.Sit, Weather.Snow, 45, -1000) { Minutes = minutes }, null, day);
                return px;
            }
        }
    }

    [Theory]
    [InlineData(false, 1f)]
    [InlineData(true, 2f)]
    [InlineData(true, 2.5f)]
    [InlineData(true, 3f)]
    [InlineData(true, 4f)]
    public void The_hat_stays_on_through_every_act_even_with_a_flake_coming_down(bool detailed, float size)
    {
        // A falling flake, an owl's note or a chased leaf above the head once pulled the hat up off it.
        int w = (int)MathF.Round(CompanionArt.Width * size), h = (int)MathF.Round(CompanionArt.Height * size), s = (int)MathF.Ceiling(size);
        var acts = new (IdleAct Act, float Length)[] { (IdleAct.Catch, 30), (IdleAct.LookAbout, 28), (IdleAct.Stretch, 16), (IdleAct.Hoot, 26), (IdleAct.Chase, 54) };
        foreach (var kind in Enum.GetValues<CompanionKind>())
        {
            var look = new PetLook(kind, Pose.Sit, Weather.Snow, 5, -1000) { NoHeart = true };
            Assert.True(Resting(Draw(null)) >= 2, $"{kind}: no hat on its head");
            foreach (var (act, length) in acts)
                for (float t = 0.02f; t < (act == IdleAct.Chase ? 0.56f : 1); t += 0.04f)
                {
                    var a = new IdleActs(1);
                    a.Begin(act, 0);
                    a.Update(t * length, kind, Weather.Snow, DateTime.Now, false);
                    var px = Draw(a);
                    Assert.True(HatTop(px) < h, $"{kind} {act} at {t:0.00}: the hat came off");
                    // Somewhere under the hat's lowest pixels there is the head itself, not a gap and not a flake.
                    Assert.True(Resting(px) >= 2, $"{kind} {act} at {t:0.00}: the hat floats");
                }

            uint[] Draw(IdleActs? a)
            {
                var px = new uint[w * h];
                Companions.Paint(px, new uint[w * h], w, h, detailed, look, a, Holiday.Christmas);
                return px;
            }
        }

        int HatTop(uint[] px)
        {
            for (int i = 0; i < px.Length; i++)
                if (px[i] == 0xFFD23A3F) return i / w;
            return h;
        }

        int Resting(uint[] px)
        {
            int resting = 0;
            for (int x = 0; x < w; x++)
            {
                int bottom = -1;
                for (int y = 0; y < h; y++)
                    if (px[y * w + x] is 0xFFD23A3F or 0xFFFFF9F0) bottom = y;
                uint under = bottom >= 0 && bottom + 1 < h ? px[(bottom + 1) * w + x] : 0;
                if (under >> 24 >= 200 && under != 0xFFFFFFFF) resting++;
            }
            return resting;
        }
    }

    [Fact]
    public void Halloween_puts_pumpkins_on_the_ground_and_valentines_sends_hearts_up()
    {
        var decor = new HolidayDecor(5);
        var pumpkins = decor.Update(10, 0.1f, Holiday.Halloween, false, 1000, 500, 1, []).ToList();
        Assert.Equal(3, pumpkins.Count);
        Assert.All(pumpkins, p => Assert.InRange(p.Top + p.Height * p.Cell, 500, 510));
        var hearts = new List<Picture>();
        for (int i = 0; i < 100; i++) hearts.AddRange(decor.Update(10 + i * 0.1, 0.1f, Holiday.Valentine, false, 1000, 500, 1, [(300f, 420f)]));
        Assert.NotEmpty(hearts);
        Assert.All(hearts, p => Assert.True(p.Top < 420));
        Assert.Empty(decor.Update(30, 0.1f, Holiday.None, false, 1000, 500, 1, []));
    }

    [Fact]
    public void Gentle_snow_gets_caught_on_a_nose_now_and_then()
    {
        var acts = new IdleActs(9);
        int caught = 0;
        for (float clock = 0; clock < 20 * 60 * CompanionArt.TicksPerSecond; clock += 1)
        {
            acts.Update(clock, CompanionKind.Cat, Weather.Snow, new DateTime(2026, 12, 15, 12, 0, 0), false, lightFall: true);
            if (acts.CaughtNow) caught++;
        }
        Assert.InRange(caught, 2, 30);

        // Never on a clear night, and the catch is drawn on every kind without trouble.
        var still = new IdleActs(9);
        for (float clock = 0; clock < 20 * 60 * CompanionArt.TicksPerSecond; clock += 1)
        {
            still.Update(clock, CompanionKind.Cat, Weather.Fireflies, new DateTime(2026, 12, 15, 12, 0, 0), false, lightFall: true);
            Assert.False(still.CaughtNow);
        }
        int w = CompanionArt.Width, h = CompanionArt.Height;
        foreach (var kind in Enum.GetValues<CompanionKind>())
            foreach (float t in new[] { 0.1f, 0.4f, 0.45f, 0.6f, 0.9f })
            {
                var a = new IdleActs(1);
                a.Begin(IdleAct.Catch, 0);
                a.Update(t * 30, kind, Weather.Snow, DateTime.Now, false);
                var px = new uint[w * h];
                PetPainter.Compose(px, new uint[w * h], w, h, false, new PetLook(kind, Pose.Sit, Weather.Snow, 5, -1000));
                a.Draw(px, new uint[w * h], w, h, kind, Weather.Snow);
            }
    }

    [Fact]
    public void Milestones_appear_over_a_companion_and_wait_behind_a_postcard()
    {
        var views = new List<FakeView>();
        var companions = new Companions(() => { var v = new FakeView(); views.Add(v); return v; });
        companions.Place(new RectI(0, 0, 1920, 1080), 1040, 1, new Companion { Pets = [new() { Id = "Cat" }] });
        companions.Show(true);
        companions.Tick(0.1f, Weather.Snow, false, true);
        companions.ShowNote(null, new("1,000 snowflakes have fallen!", Gift.Snowflake));
        for (int i = 0; i < 10; i++) companions.Tick(0.1f, Weather.Snow, false, true);
        Assert.Contains(views, v => v.Visible && v.Columns > 40); // the bubble, wider than any emote
    }

    sealed class FakeView : IPetView
    {
        public Action? Clicked { get; set; }
        public Action? Grabbed { get; set; }
        public Action? Released { get; set; }
        public Action? MenuAsked { get; set; }
        public Action? Hovered { get; set; }
        public Action<int, int>? Dragged { get; set; }
        public byte Alpha { set { } }
        public bool Secret { set { } }
        public bool Visible;
        public int Columns;
        public void Show(bool visible) => Visible = visible;
        public void Present(ReadOnlySpan<uint> art, int columns, int rows, int pixel, int feetX, int feetY, bool mirrored, int turn) => Columns = columns;
        public void Dispose() { }
    }
}
