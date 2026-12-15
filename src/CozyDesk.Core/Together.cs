using System.Buffers.Binary;

namespace CozyDesk.Core;

public enum FightRole : byte { None, Asking, Invited, Host, Guest }

/// <summary>
/// The parts of playing together that go beyond a visit: looking over at a friend's world, and snowball fights.
/// No networking here, and nothing drawn: it says what to send, keeps track of who is doing what, and holds the
/// latest of what has arrived. Both apps drive it from their main loop.
/// </summary>
public sealed class Together(LinkBrain brain)
{
    const double WatchEvery = 2, ViewEvery = 1 / 6.0, FightEvery = 1 / 15.0, AskFor = 30, QuietFor = 8;

    readonly WorldPainter _painter = new();
    double _nextWatch, _nextView, _nextFight, _asked, _heard;

    // ---------------------------------------------------------------- looking over

    /// <summary>The friend whose world is shown, or 0.</summary>
    public ulong Watching { get; private set; }

    public void StartWatching(ulong friend) => (Watching, _nextWatch) = (friend, 0);
    public void StopWatching() { if (Role != FightRole.Guest) Watching = 0; }

    /// <summary>Whether a view of this desktop is due: somebody is looking, and the last one has had its time.</summary>
    public bool ViewDue(double now)
    {
        if (!brain.Watched(now) && Role != FightRole.Host || now < _nextView) return false;
        _nextView = now + ViewEvery;
        return true;
    }

    /// <summary>Draws the friend's world as it was a moment ago. False while nothing has arrived.</summary>
    /// <param name="aim">The throw being lined up in that window, in its pixels, from our own pet.</param>
    public bool Paint(double now, float dt, double time, (float Dx, float Dy)? aim, out uint[] pixels, out int width, out int height)
    {
        (pixels, width, height) = ([], 0, 0);
        if (Watching == 0 || brain.ViewFrom(Watching, now, out _) is not { } bytes || WorldView.Decode(bytes) is not { } view) return false;
        string name = brain.NameOf(Watching);
        bool yours = brain.Host == Watching;
        var fight = Role == FightRole.Guest && Opponent == Watching ? Seen : null;
        float left = fight is null ? 0 : FightLeft(view, fight);
        _painter.Paint(view, dt, time, $"{name}'s desk", yours, fight, left, (name, "You"), aim is { } a && fight is not null ? (1, a.Dx, a.Dy) : null);
        (pixels, width, height) = (_painter.Pixels, _painter.Width, _painter.Height);
        ViewLeft = left;
        ViewGround = view.Ground - _painter.Top;
        return true;
    }

    /// <summary>Where the arena's left end and the ground were in the last picture, for turning a drag there into a throw.</summary>
    public float ViewLeft { get; private set; }
    public int ViewGround { get; private set; }

    /// <summary>The arena is centred on the stretch the friend's companions live on.</summary>
    static float FightLeft(WorldView v, SnowFight f) => Math.Max(0, (v.SpanLeft + v.SpanRight) / 2f - f.Width / 2);

    // ---------------------------------------------------------------- snowball fights

    public FightRole Role { get; private set; }
    public ulong Opponent { get; private set; }
    public string OpponentName => Opponent == 0 ? "" : brain.NameOf(Opponent);
    /// <summary>The fight on this screen, when this side runs it.</summary>
    public SnowFight? Fight { get; private set; }
    /// <summary>The fight on the friend's screen, as last described.</summary>
    public SnowFight? Seen { get; private set; }
    /// <summary>Set when somebody has just asked us for a fight, until answered.</summary>
    public string Invitation => Role == FightRole.Invited ? OpponentName : "";
    /// <summary>Why the last challenge came to nothing, once, for a notice.</summary>
    public string? TakeNotice() { var n = _notice; _notice = null; return n; }
    string? _notice;
    (CompanionKind Kind, float Size) _theirs;
    bool _theyHost;

    /// <summary>Asks a friend for a snowball fight. It is on this screen unless our own pet is over at theirs.</summary>
    public bool Challenge(ulong friend, (CompanionKind Kind, float Size) mine, double now, long clock)
    {
        if (Role != FightRole.None || !brain.Speaks2(friend)) return false;
        bool weHost = brain.Host != friend;
        (Role, Opponent, _asked, _theyHost) = (FightRole.Asking, friend, now, !weHost);
        brain.SendFight(LinkMessage.Challenge, friend, [(byte)(weHost ? 1 : 0), (byte)mine.Kind, (byte)(mine.Size * 20)], now, clock);
        return true;
    }

    /// <summary>Says yes to a challenge.</summary>
    /// <param name="arena">How long and high the fight may be here, in art pixels, if it is on this screen.</param>
    public void Accept((CompanionKind Kind, float Size) mine, (float Width, float Ceiling) arena, Weather weather, double now, long clock)
    {
        if (Role != FightRole.Invited) return;
        brain.SendFight(LinkMessage.Accept, Opponent, [(byte)mine.Kind, (byte)(mine.Size * 20)], now, clock);
        Begin(!_theyHost, mine, arena, weather, now);
    }

    public void Decline(double now, long clock)
    {
        if (Role != FightRole.Invited) return;
        brain.SendFight(LinkMessage.Decline, Opponent, [], now, clock);
        End();
    }

    /// <summary>A throw by the player here, in art pixels with up positive. Sent across if the fight is on the friend's screen.</summary>
    public bool Throw(float dx, float dy, double now, long clock)
    {
        if (Role == FightRole.Host) { bool thrown = Fight?.Throw(0, dx, dy) ?? false; if (thrown) _throws++; return thrown; }
        if (Role != FightRole.Guest || Seen is not { Phase: FightPhase.Playing }) return false;
        _throws++;
        var body = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(body, (short)Math.Clamp(dx * 4, short.MinValue, short.MaxValue));
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(2), (short)Math.Clamp(dy * 4, short.MinValue, short.MaxValue));
        brain.SendFight(LinkMessage.Throw, Opponent, body, now, clock, once: true);
        return true;
    }

    /// <summary>Waves the white flag.</summary>
    public void Surrender(double now, long clock)
    {
        if (Role == FightRole.Host) Fight?.Surrender(0);
        else if (Role == FightRole.Guest) brain.SendFight(LinkMessage.Throw, Opponent, [0xFF], now, clock);
        else if (Role == FightRole.Asking) End();
    }

    (float Width, float Ceiling) _arena;
    Weather _weather;
    (CompanionKind Kind, float Size) _mine;

    /// <summary>Takes in a letter about fighting.</summary>
    /// <param name="mine">Who would fight for this side, if it comes to that.</param>
    public void Receive(in News news, (CompanionKind Kind, float Size)? mine, (float Width, float Ceiling) arena, Weather weather, double now, long clock)
    {
        var l = news.Letter;
        var body = l.Bytes;
        if (l.Sender == Opponent) _heard = now;
        switch (l.Type)
        {
            case LinkMessage.Challenge when body.Length >= 3:
                if (Role != FightRole.None || mine is null)
                {
                    brain.SendFight(LinkMessage.Decline, l.Sender, [], now, clock); // busy, or nobody here to fight
                    return;
                }
                (Role, Opponent, _asked, _heard, _theyHost, _theirs) = (FightRole.Invited, l.Sender, now, now, body[0] != 0, (Kind(body[1]), body[2] / 20f));
                (_arena, _weather, _mine) = (arena, weather, mine.Value);
                break;
            case LinkMessage.Accept when Role == FightRole.Asking && l.Sender == Opponent && body.Length >= 2:
                _theirs = (Kind(body[0]), body[1] / 20f);
                if (mine is { } me) Begin(!_theyHost, me, arena, weather, now);
                break;
            case LinkMessage.Decline when l.Sender == Opponent && Role is FightRole.Asking or FightRole.Invited:
                _notice = Role == FightRole.Asking ? $"{brain.NameOf(Opponent)} can't play right now" : null;
                End();
                break;
            case LinkMessage.Throw when Role == FightRole.Host && l.Sender == Opponent && Fight is { } f:
                if (body.Length >= 1 && body[0] == 0xFF && body.Length < 4) f.Surrender(1);
                else if (body.Length >= 4) f.Throw(1, BinaryPrimitives.ReadInt16LittleEndian(body) / 4f, BinaryPrimitives.ReadInt16LittleEndian(body[2..]) / 4f);
                break;
            case LinkMessage.Fight when Role == FightRole.Guest && l.Sender == Opponent:
                if (SnowFight.Decode(body) is { } seen) Seen = seen;
                break;
        }
    }

    static CompanionKind Kind(byte b) => Enum.IsDefined((CompanionKind)b) && Talents.Of((CompanionKind)b).Walks ? (CompanionKind)b : CompanionKind.Cat;

    void Begin(bool host, (CompanionKind Kind, float Size) mine, (float Width, float Ceiling) arena, Weather weather, double now)
    {
        _heard = now;
        if (host)
        {
            Role = FightRole.Host;
            Fight = SnowFight.Start(arena.Width, arena.Ceiling, weather, mine, _theirs, (uint)now.GetHashCode() | 1);
        }
        else
        {
            Role = FightRole.Guest;
            Seen = null;
            StartWatching(Opponent); // the fight is seen through their view
        }
    }

    /// <summary>Moves a fight on this screen along and sends it across, and gives up on silent friends.</summary>
    public void Update(double now, float dt, long clock)
    {
        if (Watching != 0 && now >= _nextWatch)
        {
            _nextWatch = now + WatchEvery;
            brain.Watch(Watching, now, clock);
        }
        if (Opponent != 0 && !brain.Speaks2(Opponent)) { _notice = Role == FightRole.Asking ? "Your friend went away" : null; End(); return; }
        switch (Role)
        {
            case FightRole.Asking or FightRole.Invited when now - _asked > AskFor:
                _notice = Role == FightRole.Asking ? $"No answer from {OpponentName}" : null;
                if (Role == FightRole.Invited) brain.SendFight(LinkMessage.Decline, Opponent, [], now, clock);
                End();
                break;
            case FightRole.Host when Fight is { } f:
                f.Update(dt);
                if (now >= _nextFight || f.Phase == FightPhase.Done)
                {
                    _nextFight = now + FightEvery;
                    brain.SendFight(LinkMessage.Fight, Opponent, f.Encode(), now, clock, once: f.Phase != FightPhase.Done);
                }
                if (f.Phase == FightPhase.Done || now - _heard > 60) End();
                break;
            case FightRole.Guest:
                if (Seen?.Phase == FightPhase.Done || now - _heard > QuietFor) End();
                break;
        }
    }

    /// <summary>How the last fight ended, once, for the scrapbook: who against, and whether we won.</summary>
    public (string Friend, bool Won)? TakeResult() { var r = _result; _result = null; return r; }
    (string, bool)? _result;

    /// <summary>Throws made by the player here since last asked, for the scrapbook.</summary>
    public int TakeThrows() { int n = _throws; _throws = 0; return n; }
    int _throws;

    void End()
    {
        // Side 0 is the host's. A white flag counts as a loss for whoever waved it.
        var f = Role == FightRole.Host ? Fight : Role == FightRole.Guest ? Seen : null;
        if (f is { Phase: FightPhase.Over or FightPhase.Done } && f.Winner is int winner and (0 or 1))
            _result = (OpponentName, winner == (Role == FightRole.Host ? 0 : 1));
        if (Role == FightRole.Guest) Watching = 0;
        (Role, Opponent, Fight, Seen) = (FightRole.None, 0, null, null);
    }
}

/// <summary>
/// Little buttons in a corner of the screen, just above the taskbar or Dock: what to do while a companion is away, or
/// whether to take up a challenge. Each button is a window of its own, so the rest of the corner clicks through.
/// </summary>
public sealed class CozyPanel(Func<IPetView> newView)
{
    readonly List<(IPetView View, string Text, Action? Click)> _parts = [];
    string _shown = "";

    /// <summary>Shows a line of text and buttons beneath it, stacked upwards from <paramref name="feetY"/> at one side of the screen.</summary>
    /// <param name="right">At the right-hand end rather than the left.</param>
    /// <param name="screen">The screen's own pixels: left, top and width.</param>
    public void Show(string title, ReadOnlySpan<(string Text, Action Click)> buttons, bool right, (int Left, int Top, int Width) screen, int feetY, float scale)
    {
        string key = title + "|" + string.Join("|", buttons.ToArray().Select(b => b.Text)) + right + screen + feetY + scale;
        if (key == _shown) return;
        _shown = key;
        while (_parts.Count < buttons.Length + 1)
        {
            var view = newView();
            int index = _parts.Count;
            view.Clicked = () => { if (index < _parts.Count) _parts[index].Click?.Invoke(); };
            _parts.Add((view, "", null));
        }
        int pixel = Math.Max(1, (int)MathF.Round(3 * scale)), y = feetY, margin = (int)(14 * scale);
        for (int i = _parts.Count - 1; i >= 0; i--)
        {
            bool used = i <= buttons.Length;
            var (view, _, _) = _parts[i];
            if (!used) { view.Show(false); continue; }
            bool isTitle = i == 0;
            string text = isTitle ? title : buttons[i - 1].Text;
            _parts[i] = (view, text, isTitle ? null : buttons[i - 1].Click);
        }
        // Buttons first from the bottom, then the line of text above them.
        for (int i = buttons.Length; i >= 0; i--)
        {
            var (view, text, _) = _parts[i];
            bool isTitle = i == 0;
            if (isTitle && text.Length == 0) { view.Show(false); continue; }
            var art = Label(text, !isTitle, out int w, out int h);
            int x = right ? screen.Left + screen.Width - margin - w * pixel / 2 : screen.Left + margin + w * pixel / 2;
            view.Show(true);
            view.Present(art, w, h, pixel, x, y, false, 0);
            y -= h * pixel + (int)(3 * scale);
        }
    }

    public void Hide()
    {
        if (_shown.Length == 0) return;
        _shown = "";
        foreach (var (view, _, _) in _parts) view.Show(false);
    }

    public bool Showing => _shown.Length > 0;

    /// <summary>A pill-shaped button, or a plain label in a little box.</summary>
    public static uint[] Label(string text, bool button, out int width, out int height)
    {
        int tw = PixelFont.Measure(text);
        (width, height) = (tw + 10, PixelFont.Height + 5);
        var px = new uint[width * height];
        uint fill = button ? 0xFFE9A15B : 0xFFFFF9F0, ink = button ? 0xFF2A201C : 0xFF3B2A2E, edge = button ? 0xFFB0623A : 0xFF3B2A2E;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool l = x == 0, r = x == width - 1, t = y == 0, b = y == height - 1;
                if ((l || r) && (t || b)) continue;
                px[y * width + x] = l || r || t || b ? edge : fill;
            }
        PixelFont.Draw(px, width, height, 5, 2, text, ink);
        return px;
    }

    public void Dispose()
    {
        foreach (var (view, _, _) in _parts) view.Dispose();
        _parts.Clear();
    }
}
