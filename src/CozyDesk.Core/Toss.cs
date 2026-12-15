namespace CozyDesk.Core;

public enum BallKind : byte { Snow, Leaves, Petals, Yarn }
public enum BallState : byte { None, Held, Flying, Resting }

/// <summary>Something scooped off the taskbar and thrown for the companions to chase.</summary>
public sealed class Ball
{
    public const float Radius = 13.5f;
    const float Gravity = 1500, RestFor = 9;

    float _vx, _vy, _rest, _spin, _lastX, _lastY, _scale = 1;

    public BallState State { get; private set; }
    public BallKind Kind { get; private set; }
    public float X { get; private set; }
    public float Y { get; private set; }
    /// <summary>Quarter turns, for the picture.</summary>
    public int Turn => (int)MathF.Floor(_spin) & 3;
    /// <summary>It is on the ground and slow enough to pounce on.</summary>
    public bool Catchable => State is BallState.Flying or BallState.Resting && MathF.Abs(_vx) < 260 * _scale && _vy > -60 * _scale;

    public void Scoop(BallKind kind, float x, float y) => (State, Kind, X, Y, _lastX, _lastY, _vx, _vy) = (BallState.Held, kind, x, y, x, y, 0, 0);

    public void Carry(float x, float y)
    {
        if (State == BallState.Held) (X, Y) = (x, y);
    }

    public void Throw()
    {
        if (State != BallState.Held) return;
        State = BallState.Flying;
        float most = 2600 * _scale;
        (_vx, _vy) = (Math.Clamp(_vx * 1.15f, -most, most), Math.Clamp(_vy * 1.15f, -most, most));
    }

    public void Clear() => State = BallState.None;

    /// <summary>Thrown hard at the left or right edge, it goes through to a friend's screen instead of bouncing.</summary>
    public bool Portals { get; set; }

    /// <summary>Set once a ball has gone through an edge, until taken.</summary>
    public (bool Right, float Height, float Vx, float Vy, BallKind Kind)? Gone { get; private set; }

    public (bool Right, float Height, float Vx, float Vy, BallKind Kind)? TakeGone()
    {
        var gone = Gone;
        Gone = null;
        return gone;
    }

    /// <summary>Comes flying in from a side of the screen, thrown on a friend's.</summary>
    /// <param name="height">0 at the ground to 1 at the top of the screen.</param>
    /// <param name="vx">Speed across, in pixels a second at a scale of 1, positive to the right.</param>
    public void Enter(BallKind kind, bool fromRight, float height, float vx, float vy, float width, float ground, float scale)
    {
        _scale = scale;
        float r = Radius * scale;
        (State, Kind, X, Y) = (BallState.Flying, kind, fromRight ? width - r : r, Math.Clamp(ground * (1 - height), r, ground - r));
        (_vx, _vy) = (MathF.Abs(vx) * scale * (fromRight ? -1 : 1), vy * scale);
    }

    /// <summary>Returns true once, when it has lain about long enough to fall apart.</summary>
    public bool Update(float dt, float width, float ground, float scale)
    {
        _scale = scale;
        if (State == BallState.None || dt <= 0) return false;
        if (State == BallState.Held)
        {
            // How fast the hand is moving, smoothed over the last few frames.
            float blend = Math.Min(1, dt * 16);
            _vx += ((X - _lastX) / dt - _vx) * blend;
            _vy += ((Y - _lastY) / dt - _vy) * blend;
            (_lastX, _lastY) = (X, Y);
            return false;
        }
        float r = Radius * scale, floor = ground - r;
        if (State == BallState.Flying)
        {
            _vy += Gravity * scale * dt;
            X += _vx * dt;
            Y += _vy * dt;
            if ((X < r || X > width - r) && Portals && MathF.Abs(_vx) > 400 * scale)
            {
                Gone = (X > width / 2, Math.Clamp(1 - Y / Math.Max(1, ground), 0, 1), _vx / scale, _vy / scale, Kind);
                State = BallState.None;
                return false;
            }
            if (X < r || X > width - r)
            {
                X = Math.Clamp(X, r, width - r);
                _vx *= -0.5f;
            }
            if (Y < r) (Y, _vy) = (r, Math.Abs(_vy) * 0.3f);
            if (Y >= floor)
            {
                Y = floor;
                float bounce = Kind == BallKind.Yarn ? 0.5f : 0.28f;
                _vy = _vy > 130 * scale ? -_vy * bounce : 0;
                _vx *= MathF.Exp(-(Kind == BallKind.Yarn ? 1.6f : 3.4f) * dt) * (_vy < 0 ? 0.8f : 1);
                if (_vy == 0 && MathF.Abs(_vx) < 8 * scale) (State, _rest, _vx) = (BallState.Resting, 0, 0);
            }
            _spin += _vx * dt / (r * 1.6f);
            return false;
        }
        Y = floor;
        if ((_rest += dt) < RestFor) return false;
        State = BallState.None;
        return true;
    }

    static readonly string[] Round =
    [
        "..KKKKK..",
        ".KAAAAAK.",
        "KAAAAABBK",
        "KAABAAABK",
        "KAAAAAAAK",
        "KAAAABAAK",
        "KBAAAAABK",
        ".KBAAABK.",
        "..KKKKK..",
    ];

    static readonly string[] Wool =
    [
        "..KKKKK..",
        ".KABAABK.",
        "KABAABAAK",
        "KBAABAABK",
        "KAABAABAK",
        "KCCBAABAK",
        "KAACCBAAK",
        ".KAAACCK.",
        "..KKKKKCC",
    ];

    public const int Size = 9;

    /// <summary>A 9 by 9 picture on the companions' pixel grid, given a quarter turn at a time.</summary>
    public static void Compose(Span<uint> px, BallKind kind, int turn)
    {
        var rows = kind == BallKind.Yarn ? Wool : Round;
        var (light, dark, ink) = kind switch
        {
            BallKind.Snow => (0xFFFFFFFFu, 0xFFC6DAF2u, 0xFF7F9CC4u),
            BallKind.Leaves => (0xFFE08A3Cu, 0xFFB5501Fu, 0xFF5E2E1Cu),
            BallKind.Petals => (0xFFF8BDD0u, 0xFFE58CAAu, 0xFF9C4A68u),
            _ => (0xFFE8697Au, 0xFFC24A60u, 0xFF5A2430u),
        };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var (sx, sy) = turn switch { 0 => (x, y), 1 => (y, Size - 1 - x), 2 => (Size - 1 - x, Size - 1 - y), _ => (Size - 1 - y, x) };
                px[y * Size + x] = rows[sy][sx] switch { 'K' => ink, 'A' => light, 'B' => dark, 'C' => 0xFFF6A9B4, _ => 0 };
            }
    }
}
