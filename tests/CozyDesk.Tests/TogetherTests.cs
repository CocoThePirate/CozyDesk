using System.Text;
using CozyDesk.Core;

namespace CozyDesk.Tests;

public class TogetherTests
{
    /// <summary>Two desktops and the network between them, which can lose letters, deliver them twice and echo broadcasts.</summary>
    sealed class Wire(int lostInTen = 0)
    {
        public readonly LinkBrain A = new(11, 5) { Name = "Ann" }, B = new(22, 9) { Name = "Bo" };
        public readonly List<News> NewsA = [], NewsB = [];
        public readonly byte[] Key = LinkSeal.KeyFrom("acorn-amber-apple-aspen-1234");
        readonly Random _random = new(4);
        public double Now;
        public Action<double>? Each;

        public void Run(double seconds)
        {
            for (double end = Now + seconds; Now < end; Now += 0.05)
            {
                Each?.Invoke(Now);
                foreach (var l in A.Update(Now, (long)Now)) Carry(l, B);
                foreach (var l in B.Update(Now, (long)Now)) Carry(l, A);
                while (A.TryNews(out var n)) NewsA.Add(n);
                while (B.TryNews(out var n)) NewsB.Add(n);
            }
        }

        void Carry(Letter l, LinkBrain to)
        {
            if (_random.Next(10) < lostInTen) return;
            // Through the real envelope, so bodies are sealed and opened as they would be.
            var opened = LinkSeal.Open(Key, LinkSeal.Close(Key, l))!.Value;
            to.Receive(opened, Now, (long)Now);
            to.Receive(opened, Now, (long)Now);
            (to == A ? B : A).Receive(opened, Now, (long)Now);
        }

        public void Visit(Postcard card = default, bool sleepover = false)
        {
            Run(20);
            Assert.True(A.AskToVisit(CompanionKind.Fox, 1, Now, (long)Now, card, sleepover));
            Run(3);
            A.Left(Now, (long)Now);
            Run(3);
        }
    }

    [Fact]
    public void Letters_with_a_body_open_again_and_old_ones_still_do()
    {
        var key = LinkSeal.KeyFrom("acorn-amber-apple-aspen-1234");
        var old = new Letter(LinkMessage.Hello, 1, 2, 3, 4, 5, "Ann");
        Assert.Equal(old, LinkSeal.Open(key, LinkSeal.Close(key, old)));
        Assert.True(LinkSeal.Close(key, old).Length <= 256); // what version 1 accepts
        var body = new Letter(LinkMessage.View, 1, 2, 3, 0, 0, "Ann", Encoding.UTF8.GetBytes(new string('x', 900)));
        var back = LinkSeal.Open(key, LinkSeal.Close(key, body))!.Value;
        Assert.Equal(body.Bytes.ToArray(), back.Bytes.ToArray());
        Assert.Null(LinkSeal.Open(LinkSeal.KeyFrom("someone-else-entirely-0000"), LinkSeal.Close(key, body)));
    }

    [Fact]
    public void A_visit_brings_its_postcard_and_comes_home_with_a_souvenir()
    {
        var w = new Wire();
        w.Visit(new("Good luck on your exam!", Gift.Clover));
        var arrived = Assert.Single(w.NewsB);
        Assert.Equal((LinkNews.GuestArrives, "Good luck on your exam!", Gift.Clover, false), (arrived.What, arrived.Card.Text, arrived.Card.Gift, arrived.Stay));
        w.B.GuestLeft(w.Now, (long)w.Now, new("", Gift.Snowflake));
        w.Run(3);
        var home = w.NewsA.Last();
        Assert.Equal((LinkNews.PetReturns, Gift.Snowflake, "Bo"), (home.What, home.Card.Gift, home.From));
    }

    [Fact]
    public void A_sleepover_lasts_until_the_pet_is_called_home()
    {
        var w = new Wire(lostInTen: 1);
        w.Visit(sleepover: true);
        Assert.True(Assert.Single(w.NewsB).Stay);
        w.Run(600); // far longer than a visit
        Assert.True(w.A.PetIsAway && w.A.OnSleepover && w.B.HasGuest);
        Assert.True(w.A.Recall(w.Now, (long)w.Now));
        w.Run(3);
        Assert.Contains(w.NewsB, n => n.What == LinkNews.GuestRecalled);
        w.B.GuestLeft(w.Now, (long)w.Now);
        w.Run(3);
        Assert.False(w.A.PetIsAway);
    }

    [Fact]
    public void Friends_on_the_older_version_get_plain_visits()
    {
        var w = new Wire();
        w.Run(20);
        // Pretend Bo runs the older CozyDesk: his hellos say nothing of a version.
        var old = new LinkBrain(33, 3) { Name = "Old" };
        var key = w.Key;
        w.A.Receive(new Letter(LinkMessage.Hello, 33, 1, (long)w.Now, 0, 0, "Old"), w.Now, (long)w.Now);
        Assert.True(w.A.Speaks2(22));
        Assert.False(w.A.Speaks2(33));
        _ = old;
        _ = key;
    }

    [Fact]
    public void Looking_over_sends_views_only_while_someone_is_looking()
    {
        var w = new Wire();
        var a = new Together(w.A);
        w.Run(20);
        Assert.False(w.B.Watched(w.Now));
        a.StartWatching(22);
        int sent = 0;
        var view = WorldView.Capture(new Scene { Weather = Weather.Sakura, Density = 60 }, true, false, 1920, 1080, 1040, 1040, null, 1,
            new float[960], [], [(CompanionKind.Cat, 800, 1040, Pose.Sit, false, Side.Floor, 1, false, false)], [], []).Encode();
        var bTogether = new Together(w.B);
        w.Each = now =>
        {
            a.Update(now, 0.05f, (long)now);
            if (bTogether.ViewDue(now)) { w.B.SendView(view, now, (long)now); sent++; }
        };
        w.Run(4);
        Assert.InRange(sent, 18, 30); // about six a second
        Assert.True(a.Paint(w.Now, 0.05f, w.Now, null, out var pixels, out int width, out int height));
        Assert.Equal((640, WorldPainter.Rows), (width, height)); // the bottom of their screen
        Assert.Contains(pixels, p => p == 0xFFFFF9F0); // the title's letters
        a.StopWatching();
        w.Run(8);
        int before = sent;
        w.Run(3);
        Assert.Equal(before, sent);
    }

    [Fact]
    public void A_world_view_survives_the_journey_and_rejects_rubbish()
    {
        var pile = new float[960];
        pile[100] = 30;
        var snowmen = new[] { new Snowman { X = 300, State = SnowmanState.Standing, Progress = 1, Alpha = 1, Look = 4 } };
        var v = WorldView.Capture(new Scene { Weather = Weather.Snow, Density = 80, Wind = -30 }, true, true, 1512 * 2, 982 * 2, 1800, 1964, (400, 2600), 2,
            pile, pile, [(CompanionKind.Owl, 1000, 1800, Pose.Walk, true, Side.Floor, 1.5f, true, false)], [], snowmen);
        var back = WorldView.Decode(v.Encode())!;
        Assert.Equal((504, 327, 300, true, Weather.Snow, (sbyte)-30), (back.Width, back.Height, back.Ground, back.Dock, back.Weather, back.Wind));
        Assert.Equal(v.Pile, back.Pile);
        Assert.Equal(new SeenPet(CompanionKind.Owl, 166, 300, Pose.Walk, true, Side.Floor, 1.5f, true, false), Assert.Single(back.Pets));
        Assert.Equal(50, Assert.Single(back.Snowmen).X);
        Assert.True(v.Encode().Length < LinkSeal.MaxBody);
        foreach (var junk in new byte[][] { [], [1, 2, 3], [.. Enumerable.Repeat((byte)0xFF, 200)], [.. v.Encode().Take(60)] }) Assert.Null(WorldView.Decode(junk));
    }

    [Fact]
    public void A_snowball_fight_is_won_with_three_bonks_and_the_score_travels()
    {
        var f = SnowFight.Start(300, 150, Weather.Snow, (CompanionKind.Cat, 1), (CompanionKind.Fox, 1), 7);
        Assert.Equal(3, f.Covers.Count);
        Assert.False(f.Throw(0, 100, 60)); // not before the countdown ends
        for (int i = 0; i < 70; i++) f.Update(0.05f);
        Assert.Equal(FightPhase.Playing, f.Phase);
        // Lob high, over the forts, until one side has been hit three times.
        for (int round = 0; round < 3000 && f.Phase == FightPhase.Playing; round++)
        {
            f.Throw(0, 78, 78); // about 45 degrees, just far enough
            f.Update(0.05f);
        }
        Assert.Equal(FightPhase.Over, f.Phase);
        Assert.Equal(0, f.Winner);
        Assert.Equal((FighterState.Won, FighterState.Lost, (byte)3), (f.Fighters[0].State, f.Fighters[1].State, f.Fighters[1].Hits));
        var seen = SnowFight.Decode(f.Encode())!;
        Assert.Equal((f.Phase, f.Winner, f.Fighters[1].Hits, f.Covers.Count), (seen.Phase, seen.Winner, seen.Fighters[1].Hits, seen.Covers.Count));
        for (int i = 0; i < 120; i++) f.Update(0.05f);
        Assert.Equal(FightPhase.Done, f.Phase);
        Assert.Null(SnowFight.Decode([9, 9, 9]));
    }

    [Fact]
    public void Covers_take_hits_and_crumble()
    {
        var f = SnowFight.Start(300, 150, Weather.Autumn, (CompanionKind.Cat, 1), (CompanionKind.Fox, 1), 3);
        for (int i = 0; i < 70; i++) f.Update(0.05f);
        float health = f.Covers[0].Health;
        // A flat throw straight into the leaves in front.
        for (int i = 0; i < 40; i++) { f.Throw(0, 100, -30); f.Update(0.05f); }
        Assert.True(f.Covers[0].Health < health);
        Assert.Equal(BallKind.Leaves, f.Ammo);
    }

    [Fact]
    public void Two_players_fight_over_the_wire()
    {
        var w = new Wire();
        var a = new Together(w.A);
        var b = new Together(w.B);
        (CompanionKind, float) cat = (CompanionKind.Cat, 1), fox = (CompanionKind.Fox, 1);
        bool answered = false;
        w.Each = now =>
        {
            foreach (var n in w.NewsA.Where(n => n.What == LinkNews.FightLetter)) a.Receive(n, cat, (300, 150), Weather.Snow, now, (long)now);
            foreach (var n in w.NewsB.Where(n => n.What == LinkNews.FightLetter)) b.Receive(n, fox, (300, 150), Weather.Snow, now, (long)now);
            w.NewsA.RemoveAll(n => n.What == LinkNews.FightLetter);
            w.NewsB.RemoveAll(n => n.What == LinkNews.FightLetter);
            if (b.Invitation.Length > 0 && !answered) { answered = true; b.Accept(fox, (300, 150), Weather.Snow, now, (long)now); }
            a.Update(now, 0.05f, (long)now);
            b.Update(now, 0.05f, (long)now);
            if (a.Fight is { } f && f.Phase == FightPhase.Playing) a.Throw(78, 78, now, (long)now);
        };
        w.Run(20);
        Assert.True(a.Challenge(22, cat, w.Now, (long)w.Now));
        w.Run(4);
        Assert.Equal((FightRole.Host, FightRole.Guest), (a.Role, b.Role));
        Assert.Equal(11UL, b.Watching);
        w.Run(2);
        Assert.NotNull(b.Seen);
        w.Run(150);
        Assert.Equal((FightRole.None, FightRole.None), (a.Role, b.Role)); // over, and both have tidied up
    }

    [Fact]
    public void Snowmen_get_built_beside_a_pet_and_drift_off_when_the_weather_changes()
    {
        var men = new Snowmen(5);
        Assert.True(men.Build(500, 1000, 0, 1920, 1));
        Assert.False(float.IsNaN(men.RollingX));
        for (int i = 0; i < 400; i++) men.Update(i * 0.05, 0.05f, true, float.NaN, 1000, 0, 1920, 1, float.NaN);
        var built = Assert.Single(men.All.ToArray());
        Assert.Equal(SnowmanState.Standing, built.State);
        Assert.InRange(MathF.Abs(built.X - 500), 60, 120);
        for (int i = 0; i < 100; i++) men.Update(30 + i * 0.05, 0.05f, false, float.NaN, 1000, 0, 1920, 1, float.NaN);
        Assert.Equal(0, men.Count);
        men.Build(500, 1000, 0, 1920, 1);
        for (int i = 0; i < 400; i++) men.Update(i * 0.05, 0.05f, true, float.NaN, 1000, 0, 1920, 1, float.NaN);
        for (int i = 0; i < 60 && men.Count > 0; i++) men.Update(40 + i * 0.05, 0.05f, true, float.NaN, 1000, 0, 1920, 1, sweepX: men.All[0].X);
        Assert.Equal(0, men.Count); // pushed off by the tractor
    }

    [Fact]
    public void A_hard_throw_at_the_edge_goes_through_when_there_is_somewhere_to_go()
    {
        var ball = new Ball { Portals = true };
        ball.Scoop(BallKind.Yarn, 1800, 900);
        ball.Update(0.02f, 1920, 1040, 1);
        ball.Carry(1860, 880);
        ball.Update(0.02f, 1920, 1040, 1);
        ball.Throw();
        for (int i = 0; i < 30 && ball.State == BallState.Flying; i++) ball.Update(0.02f, 1920, 1040, 1);
        var gone = ball.TakeGone();
        Assert.NotNull(gone);
        Assert.True(gone.Value.Right);
        Assert.Equal(BallState.None, ball.State);
        var other = new Ball();
        other.Enter(gone.Value.Kind, fromRight: !gone.Value.Right, gone.Value.Height, gone.Value.Vx, gone.Value.Vy, 2560, 1400, 1);
        Assert.Equal((BallState.Flying, BallKind.Yarn), (other.State, other.Kind));
        Assert.True(other.X < 100);
    }

    [Fact]
    public void Notes_are_kept_short_and_drawable()
    {
        Assert.Equal("Cafe - ole", Postcard.Clean("  Café — olé\n"));
        Assert.Equal(Postcard.MaxNote, Postcard.Clean(new string('a', 200)).Length);
        Assert.Equal("Hi", Postcard.Clean("Hi 🎉"));
        var lines = PixelFont.Wrap("Get off League and queue up", 60);
        Assert.True(lines.Count >= 2 && lines.All(l => PixelFont.Measure(l) <= 60));
        var card = PostcardArt.Compose(new("Good luck!", Gift.Coffee), "Ann", 1, out int w, out int h);
        Assert.Equal(w * h, card.Length);
        Assert.Contains(card, p => p == 0xFF3B2A2E);
    }
}
