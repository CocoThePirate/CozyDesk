using System.Buffers.Binary;

namespace CozyDesk.Core;

public enum FightPhase : byte { Countdown, Playing, Over, Done }
public enum FighterState : byte { Ready, Throwing, Ducking, Dizzy, Won, Lost }
public enum CoverKind : byte { Snowman, Fort, Leaves, Bush }
public enum FightEvent : byte { Splat, Bonk, Crumble }

public struct Fighter
{
    /// <summary>Feet, in art pixels from the left of the arena.</summary>
    public float X, Hop;
    public FighterState State;
    public float Timer, Cooldown;
    public byte Hits;
    public CompanionKind Kind;
    public float Size;
    public bool FacesRight;
}

public struct Shot
{
    /// <summary>In art pixels: across from the arena's left, and up from the ground.</summary>
    public float X, Y, Vx, Vy;
    public byte Owner;
    public BallKind Kind;
    public bool Judged0, Judged1;
}

public struct Cover
{
    public float X;
    public CoverKind Kind;
    public float Health;
}

/// <summary>
/// A snowball fight between two companions on one player's taskbar or Dock: each player aims and throws for their own
/// pet, pets duck by themselves when something is coming, and three bonks win. The player whose screen it is on runs it;
/// the other sees it through <see cref="Encode"/> and sends throws. Everything is in art pixels, the companions' own grid,
/// with y going up from the ground.
/// </summary>
public sealed class SnowFight
{
    public const int ToWin = 3, MaxShots = 16;
    public const float Gravity = 500, MinSpeed = 110, MaxSpeed = 430, CountdownSeconds = 3, OverSeconds = 5, LongestFight = 180;
    const float Reload = 0.9f, DizzyFor = 1.3f, DuckFor = 0.7f, ThrowFor = 0.25f;

    public float Width { get; private set; }
    /// <summary>How high the arena's picture goes. Throws are kept below it.</summary>
    public float Ceiling { get; private set; }
    public FightPhase Phase { get; private set; }
    public float Timer { get; private set; }
    public Weather Weather { get; private set; }
    public readonly Fighter[] Fighters = new Fighter[2];
    public readonly List<Shot> Shots = [];
    public readonly List<Cover> Covers = [];
    /// <summary>Things that just happened, for puffs of snow and the like. Kept for a moment, then dropped.</summary>
    public readonly List<(FightEvent What, float X, float Y, float Age, byte Id)> Events = [];
    byte _nextEvent;
    uint _rng;

    /// <summary>0 or 1 for the winner, 2 for a draw, -1 while it is still on.</summary>
    public int Winner { get; private set; } = -1;

    public BallKind Ammo => Weather switch { Weather.Snow => BallKind.Snow, Weather.Autumn => BallKind.Leaves, Weather.Sakura => BallKind.Petals, _ => BallKind.Yarn };

    SnowFight() { }

    /// <param name="width">The arena's length in art pixels: a stretch of the taskbar or Dock.</param>
    /// <param name="left">The pet on the left, which belongs to the player whose screen it is.</param>
    public static SnowFight Start(float width, float ceiling, Weather weather, (CompanionKind Kind, float Size) left, (CompanionKind Kind, float Size) right, uint seed)
    {
        var f = new SnowFight { Width = Math.Clamp(width, 160, 340), Ceiling = Math.Max(80, ceiling), Weather = weather, _rng = seed | 1 };
        f.Fighters[0] = new() { X = 22, Kind = left.Kind, Size = Math.Clamp(left.Size, 1, 2), FacesRight = true };
        f.Fighters[1] = new() { X = f.Width - 22, Kind = right.Kind, Size = Math.Clamp(right.Size, 1, 2), FacesRight = false };
        CoverKind front = weather switch { Weather.Snow => CoverKind.Fort, Weather.Autumn => CoverKind.Leaves, _ => CoverKind.Bush };
        f.Covers.Add(new() { X = 48, Kind = front, Health = 1 });
        f.Covers.Add(new() { X = f.Width - 48, Kind = front, Health = 1 });
        if (f.Width > 220) f.Covers.Add(new() { X = f.Width / 2, Kind = weather == Weather.Snow ? CoverKind.Snowman : front, Health = 1 });
        return f;
    }

    /// <summary>A throw by one side: the direction and pull of the drag, in art pixels with up positive. False if not ready.</summary>
    public bool Throw(int side, float dx, float dy)
    {
        ref var f = ref Fighters[side];
        if (Phase != FightPhase.Playing || f.Cooldown > 0 || f.State is FighterState.Dizzy or FighterState.Won or FighterState.Lost || Shots.Count >= MaxShots) return false;
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 6) return false;
        float speed = Math.Clamp(length * 3.2f, MinSpeed, MaxSpeed);
        float vx = dx / length * speed, vy = dy / length * speed;
        // Nothing may go higher than the picture of the arena.
        float most = MathF.Sqrt(2 * Gravity * Math.Max(20, Ceiling - 30 * f.Size));
        if (vy > most) vy = most;
        (f.State, f.Timer, f.Cooldown, f.FacesRight) = (FighterState.Throwing, ThrowFor, Reload, vx > 0);
        Shots.Add(new() { X = f.X + (vx > 0 ? 7 : -7) * f.Size, Y = 15 * f.Size, Vx = vx, Vy = vy, Owner = (byte)side, Kind = Ammo });
        return true;
    }

    /// <summary>A white flag: the other side wins.</summary>
    public void Surrender(int side)
    {
        if (Phase is FightPhase.Over or FightPhase.Done) return;
        Finish(1 - side);
    }

    public void Update(float dt)
    {
        dt = Math.Clamp(dt, 0, 0.1f);
        Timer += dt;
        for (int i = Events.Count - 1; i >= 0; i--)
        {
            var e = Events[i];
            if ((e.Age += dt) > 0.6f) Events.RemoveAt(i);
            else Events[i] = e;
        }
        if (Phase == FightPhase.Countdown)
        {
            if (Timer >= CountdownSeconds) (Phase, Timer) = (FightPhase.Playing, 0);
            return;
        }
        if (Phase == FightPhase.Over)
        {
            for (int i = 0; i < 2; i++)
            {
                ref var f = ref Fighters[i];
                f.Hop = f.State == FighterState.Won ? MathF.Abs(MathF.Sin(Timer * 7)) * 6 : 0;
            }
            if (Timer >= OverSeconds) Phase = FightPhase.Done;
            return;
        }
        if (Phase == FightPhase.Done) return;

        for (int i = 0; i < 2; i++)
        {
            ref var f = ref Fighters[i];
            f.Cooldown = Math.Max(0, f.Cooldown - dt);
            if (f.State is FighterState.Throwing or FighterState.Ducking or FighterState.Dizzy && (f.Timer -= dt) <= 0) f.State = FighterState.Ready;
            f.Hop = f.State == FighterState.Throwing ? 3 : 0;
        }
        for (int s = Shots.Count - 1; s >= 0; s--)
        {
            var shot = Shots[s];
            shot.Vy -= Gravity * dt;
            shot.X += shot.Vx * dt;
            shot.Y += shot.Vy * dt;
            Dodge(ref shot, 0);
            Dodge(ref shot, 1);
            if (Hits(shot))
            {
                if (Phase != FightPhase.Playing) break; // that was the winning bonk, and the air has been cleared
                Shots.RemoveAt(s);
                continue;
            }
            if (shot.Y <= 0 || shot.X < -20 || shot.X > Width + 20)
            {
                if (shot.Y <= 0) Say(FightEvent.Splat, shot.X, 0);
                Shots.RemoveAt(s);
                continue;
            }
            Shots[s] = shot;
        }
        if (Timer >= LongestFight) Finish(Fighters[0].Hits == Fighters[1].Hits ? 2 : Fighters[0].Hits < Fighters[1].Hits ? 0 : 1);
    }

    /// <summary>Ducks, more often than not, when a throw from the other side is about to arrive at head height.</summary>
    void Dodge(ref Shot shot, int side)
    {
        if (shot.Owner == side || (side == 0 ? shot.Judged0 : shot.Judged1)) return;
        ref var f = ref Fighters[side];
        if (f.State is not FighterState.Ready || MathF.Abs(shot.Vx) < 1) return;
        float t = (f.X - shot.X) / shot.Vx;
        if (t is < 0 or > 0.45f) return;
        if (side == 0) shot.Judged0 = true; else shot.Judged1 = true;
        float y = shot.Y + shot.Vy * t - Gravity / 2 * t * t;
        if (y > 0 && y < 24 * f.Size && Next() < 0.55f) (f.State, f.Timer) = (FighterState.Ducking, DuckFor);
    }

    bool Hits(in Shot shot)
    {
        for (int c = 0; c < Covers.Count; c++)
        {
            var cover = Covers[c];
            if (cover.Health <= 0) continue;
            var (half, high) = Box(cover);
            if (MathF.Abs(shot.X - cover.X) > half || shot.Y > high || shot.Y < 0) continue;
            cover.Health = Math.Max(0, cover.Health - 0.25f);
            Covers[c] = cover;
            Say(cover.Health <= 0 ? FightEvent.Crumble : FightEvent.Splat, shot.X, shot.Y);
            return true;
        }
        int target = 1 - shot.Owner;
        ref var f = ref Fighters[target];
        if (f.State is FighterState.Won or FighterState.Lost) return false;
        float tall = (f.State == FighterState.Ducking ? 9 : 20) * f.Size, wide = 7 * f.Size;
        if (MathF.Abs(shot.X - f.X) > wide || shot.Y > tall + f.Hop || shot.Y < 0) return false;
        Say(FightEvent.Bonk, f.X, tall);
        if (f.State == FighterState.Dizzy) return true; // already seeing stars: no double points
        f.Hits++;
        (f.State, f.Timer) = (FighterState.Dizzy, DizzyFor);
        if (f.Hits >= ToWin) Finish(shot.Owner);
        return true;
    }

    /// <summary>Half the width and the height of what a cover protects, in art pixels.</summary>
    public static (float Half, float High) Box(in Cover c) => c.Kind switch
    {
        CoverKind.Snowman => (5, 20 * c.Health + 2),
        CoverKind.Fort => (9, 13 * c.Health + 1),
        _ => (9, 11 * c.Health + 1),
    };

    void Finish(int winner)
    {
        (Phase, Timer, Winner) = (FightPhase.Over, 0, winner);
        Shots.Clear();
        for (int i = 0; i < 2; i++)
            Fighters[i].State = winner == 2 ? FighterState.Won : i == winner ? FighterState.Won : FighterState.Lost;
    }

    void Say(FightEvent what, float x, float y) => Events.Add((what, x, y, 0, _nextEvent++));

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }

    // ---------------------------------------------------------------- over the network

    /// <summary>Everything the other player needs to draw it, in a few hundred bytes.</summary>
    public byte[] Encode()
    {
        var b = new List<byte>(160) { 1, (byte)Phase, (byte)Math.Clamp(Timer * 10, 0, 255), (byte)Weather, (byte)(Winner + 1) };
        Short(b, Width);
        Short(b, Ceiling);
        foreach (var f in Fighters)
        {
            Short(b, f.X);
            b.AddRange([(byte)Math.Clamp(f.Hop * 10, 0, 255), (byte)f.State, f.Hits, (byte)f.Kind, (byte)(f.Size * 20), (byte)(f.FacesRight ? 1 : 0), (byte)Math.Clamp(f.Cooldown * 50, 0, 255)]);
        }
        b.Add((byte)Covers.Count);
        foreach (var c in Covers) { Short(b, c.X); b.Add((byte)c.Kind); b.Add((byte)(c.Health * 255)); }
        b.Add((byte)Shots.Count);
        foreach (var s in Shots) { Short(b, s.X); Short(b, s.Y); b.Add((byte)s.Kind); b.Add(s.Owner); }
        b.Add((byte)Events.Count);
        foreach (var e in Events) { b.Add((byte)e.What); b.Add(e.Id); Short(b, e.X); Short(b, e.Y); }
        return [.. b];
    }

    /// <summary>The fight as the other player last described it, for drawing. Null if it makes no sense.</summary>
    public static SnowFight? Decode(ReadOnlySpan<byte> b)
    {
        try
        {
            if (b.Length < 9 || b[0] != 1) return null;
            var f = new SnowFight { Phase = (FightPhase)b[1], Timer = b[2] / 10f, Weather = (Weather)b[3], Winner = b[4] - 1 };
            int i = 5;
            f.Width = Read(b, ref i);
            f.Ceiling = Read(b, ref i);
            for (int n = 0; n < 2; n++)
            {
                float x = Read(b, ref i);
                f.Fighters[n] = new()
                {
                    X = x, Hop = b[i] / 10f, State = (FighterState)b[i + 1], Hits = b[i + 2], Kind = Enum.IsDefined((CompanionKind)b[i + 3]) ? (CompanionKind)b[i + 3] : CompanionKind.Cat,
                    Size = Math.Clamp(b[i + 4] / 20f, 1, 2), FacesRight = b[i + 5] != 0, Cooldown = b[i + 6] / 50f,
                };
                i += 7;
            }
            for (int n = b[i++]; n > 0; n--) { float x = Read(b, ref i); f.Covers.Add(new() { X = x, Kind = (CoverKind)b[i], Health = b[i + 1] / 255f }); i += 2; }
            for (int n = b[i++]; n > 0; n--) { float x = Read(b, ref i), y = Read(b, ref i); f.Shots.Add(new() { X = x, Y = y, Kind = (BallKind)b[i], Owner = b[i + 1] }); i += 2; }
            for (int n = b[i++]; n > 0; n--) { var what = (FightEvent)b[i]; byte id = b[i + 1]; i += 2; float x = Read(b, ref i), y = Read(b, ref i); f.Events.Add((what, x, y, 0, id)); }
            return f;
        }
        catch (IndexOutOfRangeException) { return null; }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    static void Short(List<byte> b, float v)
    {
        short s = (short)Math.Clamp(v * 4, short.MinValue, short.MaxValue);
        b.Add((byte)s);
        b.Add((byte)(s >> 8));
    }

    static float Read(ReadOnlySpan<byte> b, ref int i)
    {
        float v = BinaryPrimitives.ReadInt16LittleEndian(b[i..]) / 4f;
        i += 2;
        return v;
    }
}

/// <summary>Draws a fight into pixel art: the covers, both companions, what is in the air, the score and the end.</summary>
public static class FightPainter
{
    const uint Ink = 0xFF3B2A2E, Paper = 0xFFFFF9F0, Gold = 0xFFF2C744;
    static readonly uint[] PetArt = new uint[CompanionArt.Width * CompanionArt.Height], Scratch = new uint[CompanionArt.Width * CompanionArt.Height];
    static readonly uint[] Piece = new uint[ObstacleArt.Width * ObstacleArt.Height], BallArt = new uint[Ball.Size * Ball.Size];

    /// <param name="left">Where the arena's left end is, in the picture.</param>
    /// <param name="ground">The row the companions stand on, in the picture.</param>
    /// <param name="names">What to call each side on the scoreboard.</param>
    /// <param name="aim">The drag being made by the player watching, from their own pet, or null.</param>
    public static void Paint(Span<uint> px, int w, int h, SnowFight f, int left, int ground, double time, (string Left, string Right) names, (int Side, float Dx, float Dy)? aim)
    {
        foreach (var c in f.Covers)
        {
            if (c.Health <= 0) continue;
            switch (c.Kind)
            {
                case CoverKind.Snowman: ObstacleArt.Snowman(Piece, false, 1, 3); break;
                case CoverKind.Fort: ObstacleArt.Fort(Piece, c.Health); break;
                default: ObstacleArt.Heap(Piece, c.Health, c.Kind == CoverKind.Bush, (uint)c.X * 7919); break;
            }
            PixelCanvas.Blit(px, w, h, Piece, ObstacleArt.Width, ObstacleArt.Height, left + (int)c.X - ObstacleArt.Width / 2, ground - ObstacleArt.Height + 1,
                alpha: c.Kind == CoverKind.Snowman ? Math.Min(1, 0.4f + c.Health) : 1);
        }

        for (int side = 0; side < 2; side++)
        {
            var fighter = f.Fighters[side];
            var pose = fighter.State switch
            {
                FighterState.Throwing => Pose.Leap,
                FighterState.Ducking => Pose.Sleep,
                FighterState.Won => fighter.Hop > 2 ? Pose.Leap : Pose.Sit,
                _ => Pose.Sit,
            };
            var look = new PetLook(fighter.Kind, pose, f.Weather, (float)Math.Floor(time * CompanionArt.TicksPerSecond), -1000) { Awake = true };
            PetPainter.Compose(PetArt, Scratch, CompanionArt.Width, CompanionArt.Height, false, look);
            int zoom = Math.Max(1, (int)MathF.Round(fighter.Size));
            int x = left + (int)fighter.X - CompanionArt.Width * zoom / 2, y = ground - CompanionArt.Height * zoom + 1 - (int)fighter.Hop;
            PixelCanvas.Blit(px, w, h, PetArt, CompanionArt.Width, CompanionArt.Height, x, y, mirror: fighter.FacesRight, zoom: zoom);
            int head = y + 2;
            if (fighter.State == FighterState.Dizzy) Stars(px, w, h, left + (int)fighter.X, head - 3, time);
            if (fighter.State == FighterState.Lost) Flag(px, w, h, left + (int)fighter.X + (fighter.FacesRight ? 8 : -12) * zoom, ground - 18 * zoom, time);
            // Reloading shows as a little bar under the feet.
            if (f.Phase == FightPhase.Playing && fighter.Cooldown > 0)
                PixelCanvas.Fill(px, w, h, left + (int)fighter.X - 6, ground + 2, (int)(12 * (1 - fighter.Cooldown / 0.9f)), 1, PixelCanvas.Colour(0xFFFFFFFF, 0.7f));
        }

        foreach (var s in f.Shots)
        {
            Ball.Compose(BallArt, s.Kind, (int)(time * 8) & 3);
            PixelCanvas.Blit(px, w, h, BallArt, Ball.Size, Ball.Size, left + (int)s.X - Ball.Size / 2, ground - (int)s.Y - Ball.Size / 2);
        }
        foreach (var e in f.Events)
        {
            // A puff that spreads and fades.
            int r = 1 + (int)(e.Age * 10);
            uint c = PixelCanvas.Colour(e.What == FightEvent.Bonk ? Gold : 0xFFFFFFFF, 1 - e.Age / 0.6f);
            for (int k = 0; k < 8; k++)
            {
                var (sin, cos) = MathF.SinCos(k * MathF.PI / 4);
                PixelCanvas.Dot(px, w, h, left + (int)(e.X + cos * r), ground - (int)(e.Y + sin * r), c);
            }
        }

        if (aim is { } a && f.Phase == FightPhase.Playing) Arc(px, w, h, f, a.Side, a.Dx, a.Dy, left, ground);

        // The score, in a little sign above the middle.
        string score = f.Phase switch
        {
            FightPhase.Countdown => f.Timer < 1 ? "3" : f.Timer < 2 ? "2" : "1",
            FightPhase.Playing when f.Timer < 0.8f => "Go!",
            FightPhase.Over or FightPhase.Done => f.Winner == 2 ? "A draw!" : (f.Winner == 0 ? names.Left : names.Right) is var who && who == "You" ? "You win!" : $"{who} wins!",
            _ => $"{names.Left}  {f.Fighters[1].Hits} - {f.Fighters[0].Hits}  {names.Right}",
        };
        int tw = PixelFont.Measure(score), sx = left + (int)(f.Width / 2) - tw / 2, sy = Math.Max(1, ground - 48);
        PixelCanvas.Fill(px, w, h, sx - 4, sy - 3, tw + 8, PixelFont.Height + 4, PixelCanvas.Colour(Paper, 0.92f));
        PixelCanvas.Fill(px, w, h, sx - 4, sy - 3, tw + 8, 1, Ink);
        PixelCanvas.Fill(px, w, h, sx - 4, sy + PixelFont.Height, tw + 8, 1, Ink);
        PixelFont.Draw(px, w, h, sx, sy - 1, score, Ink);
    }

    /// <summary>Where a throw made now would go: a dotted arc from the pet.</summary>
    static void Arc(Span<uint> px, int w, int h, SnowFight f, int side, float dx, float dy, int left, int ground)
    {
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 6) return;
        var fighter = f.Fighters[side];
        float speed = Math.Clamp(length * 3.2f, SnowFight.MinSpeed, SnowFight.MaxSpeed), vx = dx / length * speed, vy = dy / length * speed;
        float most = MathF.Sqrt(2 * SnowFight.Gravity * Math.Max(20, f.Ceiling - 30 * fighter.Size));
        vy = Math.Min(vy, most);
        float x = fighter.X + (vx > 0 ? 7 : -7) * fighter.Size, y = 15 * fighter.Size;
        uint dot = PixelCanvas.Colour(fighter.Cooldown > 0 ? 0xFF9AA7B8 : 0xFFFFFFFF, 0.85f);
        for (int i = 0; i < 14; i++)
        {
            float t = i * 0.06f;
            float ax = x + vx * t, ay = y + vy * t - SnowFight.Gravity / 2 * t * t;
            if (ay < 0) break;
            PixelCanvas.Dot(px, w, h, left + (int)ax, ground - (int)ay, dot);
            PixelCanvas.Dot(px, w, h, left + (int)ax + 1, ground - (int)ay, dot);
        }
    }

    static void Stars(Span<uint> px, int w, int h, int cx, int cy, double time)
    {
        for (int k = 0; k < 3; k++)
        {
            double a = time * 5 + k * 2.1;
            int x = cx + (int)(Math.Cos(a) * 7), y = cy + (int)(Math.Sin(a) * 2);
            PixelCanvas.Dot(px, w, h, x, y, Gold);
            PixelCanvas.Dot(px, w, h, x - 1, y, Gold); PixelCanvas.Dot(px, w, h, x + 1, y, Gold);
            PixelCanvas.Dot(px, w, h, x, y - 1, Gold); PixelCanvas.Dot(px, w, h, x, y + 1, Gold);
        }
    }

    /// <summary>A white flag on a stick, waving.</summary>
    static void Flag(Span<uint> px, int w, int h, int x, int y, double time)
    {
        for (int i = 0; i < 12; i++) PixelCanvas.Dot(px, w, h, x, y + i, 0xFF7A4B32);
        int wave = (int)(time * 4) & 1;
        for (int fy = 0; fy < 5; fy++)
            for (int fx = 1; fx <= 7; fx++)
                PixelCanvas.Dot(px, w, h, x + fx, y + fy + (fx > 3 ? wave : 0), fy == 0 || fy == 4 || fx == 7 ? 0xFFC9C2BA : 0xFFFFFFFF);
    }
}
