using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CozyDesk.Core;

public enum LinkMessage : byte
{
    Hello = 1, Goodbye, AskVisit, YesVisit, NoVisit, Arrive, GoHome, Gust,
    // From version 2: older CozyDesks ignore these, so they are only sent to friends who said they understand them.
    Recall, Watch, View, Toss, Challenge, Accept, Decline, Throw, Fight,
}

/// <summary>One thing said between two desktops: a short name, and for newer letters a small body such as a postcard.</summary>
public readonly record struct Letter(LinkMessage Type, ulong Sender, ulong Id, long Time, byte Kind, byte Size, string Name, byte[]? Body = null)
{
    public ReadOnlySpan<byte> Bytes => Body ?? [];
}

/// <summary>
/// The envelope. Everything is encrypted and signed with a key made from the room code, so nobody else on the network can
/// read it, join in or pretend, and anything that does not open is ignored.
/// </summary>
public static class LinkSeal
{
    /// <summary>Version 1 letters fit in 256 bytes, and that is all older CozyDesks will open. Bodies keep within one network packet.</summary>
    public const int MaxBytes = 1400, MaxName = 20, MaxBody = 1200;
    static ReadOnlySpan<byte> Magic => "CZY2"u8;
    const int NonceBytes = 12, TagBytes = 16, Fixed = 1 + 8 + 8 + 8 + 1 + 1 + 1;

    /// <summary>Slow on purpose, so a room code cannot be guessed quickly from recorded traffic.</summary>
    public static byte[] KeyFrom(string room) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(Tidy(room)), "CozyDesk room v2"u8, 200_000, HashAlgorithmName.SHA256, 32);

    /// <summary>Capitals, spaces and odd dashes make no difference when a code is read out or pasted.</summary>
    public static string Tidy(string room) => string.Join('-', room.ToLowerInvariant().Split([' ', '-', '_', '\t', '–', '—'], StringSplitOptions.RemoveEmptyEntries));

    public static bool IsGoodRoom(string room) => Tidy(room).Length >= 10;

    public static byte[] Close(byte[] key, in Letter letter)
    {
        var name = Encoding.UTF8.GetBytes(CleanName(letter.Name));
        var body = letter.Bytes;
        if (body.Length > MaxBody) throw new ArgumentException("Too much for one letter");
        var plain = new byte[Fixed + name.Length + (letter.Body is null ? 0 : 2 + body.Length)];
        plain[0] = (byte)letter.Type;
        BinaryPrimitives.WriteUInt64LittleEndian(plain.AsSpan(1), letter.Sender);
        BinaryPrimitives.WriteUInt64LittleEndian(plain.AsSpan(9), letter.Id);
        BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(17), letter.Time);
        (plain[25], plain[26], plain[27]) = (letter.Kind, letter.Size, (byte)name.Length);
        name.CopyTo(plain, Fixed);
        if (letter.Body is not null)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(Fixed + name.Length), (ushort)body.Length);
            body.CopyTo(plain.AsSpan(Fixed + name.Length + 2));
        }

        var sealed_ = new byte[Magic.Length + NonceBytes + TagBytes + plain.Length];
        Magic.CopyTo(sealed_);
        var nonce = sealed_.AsSpan(Magic.Length, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, sealed_.AsSpan(Magic.Length + NonceBytes + TagBytes), sealed_.AsSpan(Magic.Length + NonceBytes, TagBytes), Magic);
        return sealed_;
    }

    /// <summary>Returns null for anything that is not a letter from this room.</summary>
    public static Letter? Open(byte[] key, ReadOnlySpan<byte> data)
    {
        int head = Magic.Length + NonceBytes + TagBytes;
        if (data.Length < head + Fixed || data.Length > MaxBytes || !data.StartsWith(Magic)) return null;
        var plain = new byte[data.Length - head];
        using var aes = new AesGcm(key, TagBytes);
        try { aes.Decrypt(data.Slice(Magic.Length, NonceBytes), data[head..], data.Slice(Magic.Length + NonceBytes, TagBytes), plain, Magic); }
        catch (CryptographicException) { return null; }
        if (!Enum.IsDefined((LinkMessage)plain[0]) || Fixed + plain[27] > plain.Length) return null;
        byte[]? body = null;
        int rest = plain.Length - Fixed - plain[27];
        if (rest != 0)
        {
            if (rest < 2 || BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(Fixed + plain[27])) != rest - 2) return null;
            body = plain.AsSpan(Fixed + plain[27] + 2).ToArray();
        }
        return new((LinkMessage)plain[0], BinaryPrimitives.ReadUInt64LittleEndian(plain.AsSpan(1)), BinaryPrimitives.ReadUInt64LittleEndian(plain.AsSpan(9)),
            BinaryPrimitives.ReadInt64LittleEndian(plain.AsSpan(17)), plain[25], plain[26], CleanName(Encoding.UTF8.GetString(plain, Fixed, plain[27])), body);
    }

    /// <summary>Letters, digits and simple punctuation only: it is shown on the other person's screen.</summary>
    public static string CleanName(string? name)
    {
        var kept = new StringBuilder();
        foreach (char c in (name ?? "").Trim())
            if (kept.Length < MaxName && (char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or '\'')) kept.Append(c);
        while (Encoding.UTF8.GetByteCount(kept.ToString()) > 80) kept.Length--;
        return kept.ToString().Trim();
    }

    static readonly string[] Words =
    [
        "acorn", "amber", "apple", "aspen", "badger", "bakery", "basil", "beacon", "berry", "birch", "biscuit", "blanket", "bonfire", "bramble", "breeze", "brook",
        "button", "candle", "canyon", "cedar", "cherry", "cider", "cinnamon", "clover", "cocoa", "comet", "copper", "cotton", "cricket", "cuddle", "daisy", "dapple",
        "dawn", "drizzle", "ember", "fable", "falcon", "feather", "fern", "fiddle", "firefly", "flannel", "forest", "fox", "frost", "garden", "ginger", "glade",
        "harbor", "hazel", "heather", "hollow", "honey", "ivory", "ivy", "jasmine", "juniper", "kettle", "kitten", "lantern", "lavender", "lemon", "lilac", "linen",
        "maple", "marble", "meadow", "mellow", "mint", "misty", "mitten", "moss", "muffin", "nectar", "nutmeg", "oak", "olive", "orchard", "otter", "paprika",
        "pebble", "pepper", "petal", "pickle", "pine", "plum", "pocket", "poppy", "prairie", "pumpkin", "quilt", "rabbit", "raven", "ribbon", "river", "robin",
        "rosemary", "saffron", "sage", "sandal", "scarf", "shadow", "silver", "slipper", "sparrow", "spruce", "starling", "stream", "sugar", "summer", "sunset", "teapot",
        "thistle", "thunder", "timber", "toffee", "tulip", "tundra", "twilight", "valley", "velvet", "violet", "walnut", "willow", "winter", "woolly", "wren", "zephyr",
    ];

    /// <summary>Four words and four digits: easy to read out, and far too many to guess.</summary>
    public static string NewRoom()
    {
        var parts = Enumerable.Range(0, 4).Select(_ => Words[RandomNumberGenerator.GetInt32(Words.Length)]);
        return string.Join('-', parts) + "-" + RandomNumberGenerator.GetInt32(1000, 10000).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>What the engine should do about something a friend did.</summary>
public enum LinkNews : byte { None, GuestArrives, PetMayLeave, PetReturns, GustArrives, VisitRefused, GuestRecalled, TossArrives, FightLetter }

/// <param name="Card">For arrivals and homecomings: the note and gift that came along.</param>
/// <param name="Stay">For arrivals: a sleepover, staying until called home.</param>
/// <param name="Letter">For <see cref="LinkNews.FightLetter"/> and <see cref="LinkNews.TossArrives"/>: the letter itself.</param>
public readonly record struct News(LinkNews What, byte Kind, float Size, string From, Postcard Card = default, bool Stay = false, Letter Letter = default);

/// <summary>Someone in the room, as far as this CozyDesk knows.</summary>
public readonly record struct FriendInfo(ulong Id, string Name, int Version);

/// <summary>
/// The manners of visiting, without any networking: who may call on whom, what happens when letters go missing, and how
/// often a friend may do things here. At most one companion is away and one guest is in at a time.
/// Version 2 adds sleepovers, postcards, calling a pet home, watching a friend's world, throwing through the screen's
/// edge and snowball fights. Each is used only with friends who said they speak version 2.
/// </summary>
public sealed class LinkBrain(ulong self, uint seed = 0xB5297A4D)
{
    public const int Version = 2;
    const double HelloEvery = 8, GoneAfter = 30, AskFor = 6, LongestVisit = 240, LongestSleepover = 12 * 3600, GustGap = 4, WatchFor = 5;

    readonly record struct Friend(string Name, double Seen, int Version);
    readonly Dictionary<ulong, Friend> _friends = [];
    readonly Queue<(ulong, ulong)> _recent = [];
    readonly HashSet<(ulong, ulong)> _known = [];
    readonly List<(double At, Letter Letter)> _outbox = [];
    readonly Queue<News> _news = [];
    readonly Dictionary<ulong, (byte[] Body, double At)> _views = [];
    uint _rng = seed == 0 ? 1 : seed;
    ulong _nextId = (ulong)DateTime.UtcNow.Ticks;
    double _nextHello, _nextVisit = double.NaN, _asked, _left, _lastGustIn = -100, _lastGustOut = -100, _lastGuestIn = -100, _watchedUntil;
    byte _kind, _size;
    Postcard _card;
    bool _sleepover;

    public ulong Self => self;
    public string Name { get; set; } = "";
    /// <summary>Let companions go and come without being told to.</summary>
    public bool Visits { get; set; } = true;

    enum Trip : byte { Home, Asking, Leaving, Away }
    Trip _trip;
    ulong _host, _guestFrom;

    public bool PetIsAway => _trip is Trip.Away or Trip.Leaving;
    /// <summary>Who our companion is visiting, or 0.</summary>
    public ulong Host => PetIsAway ? _host : 0;
    public bool OnSleepover => PetIsAway && _sleepover;
    public bool HasGuest => _guestFrom != 0;
    /// <summary>Whose companion is here, or 0.</summary>
    public ulong GuestFrom => _guestFrom;
    public int Friends => _friends.Count;
    public string FriendNames => string.Join(" and ", _friends.Values.Select(f => f.Name.Length > 0 ? f.Name : "a friend").Distinct().Take(3));
    public IEnumerable<FriendInfo> All => _friends.Select(f => new FriendInfo(f.Key, f.Value.Name.Length > 0 ? f.Value.Name : "a friend", f.Value.Version));
    public string NameOf(ulong id) => _friends.TryGetValue(id, out var f) && f.Name.Length > 0 ? f.Name : "a friend";
    /// <summary>Whether a friend's CozyDesk understands the newer letters.</summary>
    public bool Speaks2(ulong id) => _friends.TryGetValue(id, out var f) && f.Version >= 2;
    /// <summary>The first friend with a newer CozyDesk, or 0.</summary>
    public ulong AnyNewer => _friends.Where(f => f.Value.Version >= 2).Select(f => f.Key).FirstOrDefault();

    /// <summary>Returns the letters to send now.</summary>
    public List<Letter> Update(double now, long clock)
    {
        foreach (var gone in _friends.Where(f => now - f.Value.Seen > GoneAfter).Select(f => f.Key).ToArray()) Forget(gone);
        if (now >= _nextHello)
        {
            _nextHello = now + HelloEvery;
            Say(LinkMessage.Hello, now, clock, size: Version, once: true);
        }
        if (_trip == Trip.Asking && now - _asked > AskFor) _trip = Trip.Home;
        if (_guestFrom != 0 && !_arrived && now - _lastGuestIn > 60) _guestFrom = 0; // said yes, but nobody came
        if (PetIsAway && now - _left > (_sleepover ? LongestSleepover : LongestVisit)) ComeHome(default, "");

        var due = new List<Letter>();
        for (int i = 0; i < _outbox.Count;)
            if (_outbox[i].At <= now) { due.Add(_outbox[i].Letter); _outbox.RemoveAt(i); }
            else i++;
        return due;
    }

    /// <summary>True now and then, when it would be nice for a companion to go visiting.</summary>
    public bool WantsToVisit(double now)
    {
        if (!Visits || _friends.Count == 0 || _trip != Trip.Home) { _nextVisit = double.NaN; return false; }
        if (double.IsNaN(_nextVisit)) _nextVisit = now + Range(180, 600);
        if (now < _nextVisit) return false;
        _nextVisit = now + Range(600, 1500);
        return true;
    }

    /// <summary>Asks a friend whether a companion may come round. The answer arrives as news.</summary>
    /// <param name="card">A note and a gift for the friend, shown when the companion arrives.</param>
    /// <param name="sleepover">Stay until called home, rather than for a minute or so.</param>
    public bool AskToVisit(CompanionKind kind, float size, double now, long clock, Postcard card = default, bool sleepover = false)
    {
        if (_friends.Count == 0 || _trip != Trip.Home) return false;
        (_trip, _asked, _kind, _size, _card, _sleepover) = (Trip.Asking, now, (byte)kind, (byte)Math.Clamp(size * 20, 20, 80), card, sleepover);
        Say(LinkMessage.AskVisit, now, clock, _kind, _size);
        return true;
    }

    /// <summary>The companion has walked off this screen, so it can appear on the other.</summary>
    public void Left(double now, long clock)
    {
        if (_trip != Trip.Leaving) return;
        (_trip, _left) = (Trip.Away, now);
        if (!Speaks2(_host)) _sleepover = false;
        Say(LinkMessage.Arrive, now, clock, _kind, _size, body: Speaks2(_host) ? Pack(_card, _sleepover) : null);
    }

    /// <summary>Asks whoever has our companion to send it home now.</summary>
    public bool Recall(double now, long clock)
    {
        if (!PetIsAway || !Speaks2(_host)) return false;
        Say(LinkMessage.Recall, now, clock, body: BitConverter.GetBytes(_host));
        return true;
    }

    /// <summary>The guest has walked off this screen and is on its way home, with a souvenir.</summary>
    public void GuestLeft(double now, long clock, Postcard souvenir = default)
    {
        if (_guestFrom == 0) return;
        bool newer = Speaks2(_guestFrom);
        _guestFrom = 0;
        Say(LinkMessage.GoHome, now, clock, body: newer ? Pack(souvenir, false) : null);
    }

    public bool SendGust(Weather weather, double now, long clock)
    {
        if (_friends.Count == 0 || now - _lastGustOut < GustGap) return false;
        _lastGustOut = now;
        Say(LinkMessage.Gust, now, clock, (byte)weather);
        return true;
    }

    // ---------------------------------------------------------------- looking over, throwing across and fighting

    /// <summary>Asks a friend to show what is on their screen for a few seconds. Call again every couple of seconds to keep watching.</summary>
    public void Watch(ulong friend, double now, long clock)
    {
        if (Speaks2(friend)) Say(LinkMessage.Watch, now, clock, body: BitConverter.GetBytes(friend), once: true);
    }

    /// <summary>Somebody is looking at our world, so views are worth sending.</summary>
    public bool Watched(double now) => now < _watchedUntil;

    /// <summary>A picture of our world, in the words of <see cref="WorldView"/>. Sent once, as it will soon be out of date.</summary>
    public void SendView(byte[] view, double now, long clock)
    {
        if (_friends.Count > 0) Say(LinkMessage.View, now, clock, body: view, once: true);
    }

    /// <summary>The latest view from a friend, and how old it is, or null if none has come for a while.</summary>
    public byte[]? ViewFrom(ulong friend, double now, out double age)
    {
        age = 0;
        if (!_views.TryGetValue(friend, out var v) || now - v.At > 6) return null;
        age = now - v.At;
        return v.Body;
    }

    /// <summary>Something thrown off the edge of the screen, to come in on a friend's.</summary>
    public bool SendToss(byte[] toss, double now, long clock)
    {
        if (AnyNewer == 0) return false;
        Say(LinkMessage.Toss, now, clock, body: toss);
        return true;
    }

    /// <summary>For the snowball fight: a letter to one friend, sent several times if it matters and once if it is soon stale.</summary>
    public void SendFight(LinkMessage type, ulong to, byte[] body, double now, long clock, bool once = false)
    {
        if (!Speaks2(to)) return;
        var all = new byte[8 + body.Length];
        BitConverter.TryWriteBytes(all, to);
        body.CopyTo(all, 8);
        Say(type, now, clock, body: all, once: once);
    }

    /// <summary>Forgets everyone, as after leaving the room. A companion who was out comes straight back.</summary>
    public void Reset()
    {
        ComeHome(default, "");
        _friends.Clear();
        _outbox.Clear();
        _views.Clear();
        (_guestFrom, _nextHello, _watchedUntil) = (0, 0, 0);
    }

    /// <summary>Says goodbye, for switching off politely.</summary>
    public Letter Farewell(long clock) => new(LinkMessage.Goodbye, self, _nextId++, clock, 0, 0, Name);

    public bool TryNews(out News news) => _news.TryDequeue(out news);

    public void Receive(in Letter l, double now, long clock)
    {
        // Our own broadcast comes back to us; a letter from another day is somebody replaying it.
        if (l.Sender == self || Math.Abs(clock - l.Time) > 600) return;
        if (!_known.Add((l.Sender, l.Id))) return;
        _recent.Enqueue((l.Sender, l.Id));
        if (_recent.Count > 2000) _known.Remove(_recent.Dequeue());

        if (l.Type == LinkMessage.Goodbye) { Forget(l.Sender); return; }
        if (!_friends.ContainsKey(l.Sender))
        {
            if (_friends.Count >= 8) return;
            _nextHello = Math.Min(_nextHello, now); // answer a newcomer straight away
        }
        int version = l.Type == LinkMessage.Hello ? Math.Max(1, (int)l.Size) : _friends.TryGetValue(l.Sender, out var known) ? known.Version : 1;
        if (l.Type > LinkMessage.Gust) version = Math.Max(version, 2);
        _friends[l.Sender] = new(l.Name, now, version);

        switch (l.Type)
        {
            case LinkMessage.AskVisit:
                bool welcome = Visits && _guestFrom == 0 && now - _lastGuestIn > 20 && IsTraveller(l.Kind);
                if (welcome) (_guestFrom, _lastGuestIn, _arrived) = (l.Sender, now, false);
                Say(welcome ? LinkMessage.YesVisit : LinkMessage.NoVisit, now, clock);
                break;
            case LinkMessage.YesVisit when _trip == Trip.Asking:
                (_trip, _left, _host) = (Trip.Leaving, now, l.Sender);
                _news.Enqueue(new(LinkNews.PetMayLeave, _kind, _size / 20f, l.Name));
                break;
            case LinkMessage.NoVisit when _trip == Trip.Asking:
                _trip = Trip.Home;
                _news.Enqueue(new(LinkNews.VisitRefused, 0, 0, l.Name));
                break;
            case LinkMessage.Arrive when _guestFrom == l.Sender && !_arrived && IsTraveller(l.Kind):
                _arrived = true;
                var (card, stay) = Unpack(l.Bytes);
                _news.Enqueue(new(LinkNews.GuestArrives, l.Kind, Math.Clamp(l.Size / 20f, 1, 4), l.Name, card, stay));
                break;
            case LinkMessage.GoHome when l.Sender == _host && PetIsAway:
                ComeHome(Unpack(l.Bytes).Card, l.Name);
                break;
            case LinkMessage.Gust when now - _lastGustIn >= GustGap - 1 && Enum.IsDefined((Weather)l.Kind):
                _lastGustIn = now;
                _news.Enqueue(new(LinkNews.GustArrives, l.Kind, 1, l.Name));
                break;
            case LinkMessage.Recall when l.Sender == _guestFrom && ForMe(l.Bytes):
                _news.Enqueue(new(LinkNews.GuestRecalled, 0, 0, l.Name));
                break;
            case LinkMessage.Watch when ForMe(l.Bytes):
                _watchedUntil = now + WatchFor;
                break;
            case LinkMessage.View when l.Body is { Length: > 0 }:
                _views[l.Sender] = (l.Body, now);
                break;
            case LinkMessage.Toss when l.Body is { Length: > 0 }:
                _news.Enqueue(new(LinkNews.TossArrives, 0, 0, l.Name, Letter: l));
                break;
            case LinkMessage.Challenge or LinkMessage.Accept or LinkMessage.Decline or LinkMessage.Throw or LinkMessage.Fight when ForMe(l.Bytes):
                _news.Enqueue(new(LinkNews.FightLetter, 0, 0, l.Name, Letter: l with { Body = l.Body![8..] }));
                break;
        }
    }

    bool ForMe(ReadOnlySpan<byte> body) => body.Length >= 8 && BitConverter.ToUInt64(body) == self;

    bool _arrived;
    static bool IsTraveller(byte kind) => Enum.IsDefined((CompanionKind)kind) && Talents.Of((CompanionKind)kind).Walks;

    /// <summary>A postcard as bytes: whether to stay over, the gift, then the note.</summary>
    static byte[] Pack(Postcard card, bool stay)
    {
        var note = Encoding.UTF8.GetBytes(Postcard.Clean(card.Text));
        var body = new byte[2 + note.Length];
        (body[0], body[1]) = ((byte)(stay ? 1 : 0), (byte)card.Gift);
        note.CopyTo(body, 2);
        return body;
    }

    static (Postcard Card, bool Stay) Unpack(ReadOnlySpan<byte> body)
    {
        if (body.Length < 2) return (default, false);
        var gift = Enum.IsDefined((Gift)body[1]) ? (Gift)body[1] : Gift.None;
        Postcard card = new(Postcard.Clean(Encoding.UTF8.GetString(body[2..])), gift);
        return (card.IsEmpty ? default : card, (body[0] & 1) != 0);
    }

    /// <summary>Back through the door, whether sent home or because the line went dead.</summary>
    void ComeHome(Postcard souvenir, string from)
    {
        bool out_ = PetIsAway;
        (_trip, _host, _sleepover) = (Trip.Home, 0, false);
        if (out_) _news.Enqueue(new(LinkNews.PetReturns, _kind, _size / 20f, from, souvenir));
    }

    /// <summary>The guest never showed up, or the friend has gone: make room for another.</summary>
    void Forget(ulong friend)
    {
        _friends.Remove(friend);
        _views.Remove(friend);
        if (_host == friend) ComeHome(default, "");
        if (_guestFrom == friend) _guestFrom = 0;
    }

    void Say(LinkMessage type, double now, long clock, byte kind = 0, byte size = 0, bool once = false, byte[]? body = null)
    {
        // Letters can get lost on the way, so anything that matters is sent three times and the copies are ignored.
        var letter = new Letter(type, self, _nextId++, clock, kind, size, Name, body);
        _outbox.Add((now, letter));
        if (once) return;
        _outbox.Add((now + 0.5, letter));
        _outbox.Add((now + 1.6, letter));
    }

    double Range(double min, double max)
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return min + (max - min) * (_rng >> 8) / (1 << 24);
    }
}
