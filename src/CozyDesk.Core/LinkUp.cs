using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
namespace CozyDesk.Core;

/// <summary>
/// Carries a <see cref="LinkBrain"/>'s letters over the local network. There is no server: each side calls out to the
/// network it is on, plus one address if the user gave one. The socket exists only while the link is switched on.
/// Friends also pass on the addresses of everyone they hear from, so in a group over a VPN each person needs to type in
/// only one friend's address and the rest are found from there.
/// </summary>
public sealed class LinkUp : IDisposable
{
    public const int Port = 47624;
    /// <summary>For trying two copies on one computer: each listens on its own port and sends to the other's.</summary>
    static readonly int s_listen = Number("COZYDESK_PORT") ?? Port, s_send = Number("COZYDESK_PEER_PORT") ?? s_listen;

    static int? Number(string name) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) && n is > 1024 and < 65536 ? n : null;

    readonly LinkBrain _brain = new(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)) | 1, (uint)Environment.TickCount | 1);
    readonly byte[] _buffer = new byte[2048];
    Socket? _socket;
    byte[]? _key;
    Task<byte[]>? _newKey;
    string _room = "", _address = "";
    Task<IPAddress?>? _lookup;
    IPAddress? _direct;
    List<IPAddress> _reach = [];
    double _nextReach, _nextTry, _nextPeers;
    /// <summary>Where each friend's letters come from, and when one last came.</summary>
    readonly Dictionary<ulong, (IPEndPoint At, double Seen)> _heard = [];
    /// <summary>Addresses friends have told us about, until when they are worth trying.</summary>
    readonly Dictionary<IPEndPoint, double> _told = [];
    const int MostPeers = 8;
    const double PeersEvery = 15, HeardFor = 40, ToldFor = 90;

    public LinkBrain Brain => _brain;
    public bool Open => _socket is not null && _key is not null;
    public string Trouble { get; private set; } = "";

    /// <summary>The time letters are stamped with: seconds, the same on both computers if their clocks are right.</summary>
    public static long Clock => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public string Describe(FriendLink settings)
    {
        if (!settings.Enabled) return "";
        if (!LinkSeal.IsGoodRoom(settings.Room)) return "Make a room code, or type in your friend's";
        if (Trouble.Length > 0) return Trouble;
        if (_brain.Friends == 0) return "Waiting for a friend with the same room code…";
        return $"Connected to {_brain.FriendNames}" + (_brain.PetIsAway ? ". Your companion is visiting" : _brain.HasGuest ? ". A guest is here" : "");
    }

    public void Update(FriendLink settings, double now)
    {
        if (!settings.Active) { Close(); return; }
        (_brain.Name, _brain.Visits) = (settings.Name, settings.Visits);

        if (settings.Room != _room)
        {
            Close();
            _room = settings.Room;
            _newKey = Task.Run(() => LinkSeal.KeyFrom(settings.Room)); // deliberately slow, so not here
        }
        if (_newKey is { IsCompleted: true } ready) (_key, _newKey) = (ready.Result, null);
        if (settings.Address != _address)
        {
            (_address, _direct) = (settings.Address, null);
            _lookup = _address.Length == 0 ? null : Task.Run(() => Find(settings.Address));
        }
        if (_lookup is { IsCompleted: true } found) (_direct, _lookup) = (found.Result, null);
        if (_key is null) return;
        if (_socket is null)
        {
            if (now < _nextTry) return;
            _nextTry = now + 10;
            if (!TryOpen()) return;
        }
        if (now >= _nextReach)
        {
            _nextReach = now + 60; // networks come and go
            _reach = Broadcasts();
        }

        for (int i = 0; i < 64; i++) // a flood is dealt with a little at a time
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int length;
            try
            {
                if (_socket!.Available == 0) break;
                length = _socket.ReceiveFrom(_buffer, ref from);
            }
            catch (SocketException) { continue; } // for example a reply saying nobody is listening at an address
            if (length > LinkSeal.MaxBytes || LinkSeal.Open(_key, _buffer.AsSpan(0, length)) is not { } letter) continue;
            if (letter.Sender != _brain.Self && from is IPEndPoint at && _heard.Count < 32) _heard[letter.Sender] = (at, now);
            if (letter.Type == LinkMessage.Peers) Learn(letter.Bytes, now);
            _brain.Receive(letter, now, Clock);
        }
        Forget(now);
        if (now >= _nextPeers && _heard.Count > 0)
        {
            _nextPeers = now + PeersEvery;
            Send(new Letter(LinkMessage.Peers, _brain.Self, (ulong)Random.Shared.NextInt64(), Clock, 0, 0, _brain.Name, Describe()));
        }
        foreach (var letter in _brain.Update(now, Clock)) Send(letter);
    }

    /// <summary>The addresses we have heard friends at: four bytes and a port each.</summary>
    byte[] Describe()
    {
        var body = new List<byte>();
        foreach (var (_, (at, _)) in _heard.Take(MostPeers))
        {
            body.AddRange(at.Address.MapToIPv4().GetAddressBytes());
            body.Add((byte)(at.Port >> 8));
            body.Add((byte)at.Port);
        }
        return [.. body];
    }

    void Learn(ReadOnlySpan<byte> body, double now)
    {
        for (int i = 0; i + 6 <= body.Length && i < MostPeers * 6; i += 6)
        {
            int port = body[i + 4] << 8 | body[i + 5];
            if (port <= 1024) continue;
            var at = new IPEndPoint(new IPAddress(body.Slice(i, 4)), port);
            if (IPAddress.IsLoopback(at.Address) && port == s_listen) continue; // ourselves, on a test machine
            if (_told.Count < 16 || _told.ContainsKey(at)) _told[at] = now + ToldFor;
        }
    }

    void Forget(double now)
    {
        foreach (var (id, (_, seen)) in _heard) if (now - seen > HeardFor) _heard.Remove(id);
        foreach (var (at, until) in _told) if (now > until) _told.Remove(at);
    }

    public bool AskToVisit(CompanionKind kind, float size, double now, Postcard card = default, bool sleepover = false, ulong to = 0) =>
        Open && _brain.AskToVisit(kind, size, now, Clock, card, sleepover, to);
    public void PetLeft(double now) => _brain.Left(now, Clock);
    public void GuestLeft(double now, Postcard souvenir = default) => _brain.GuestLeft(now, Clock, souvenir);
    public bool Recall(double now) => Open && _brain.Recall(now, Clock);
    public bool SendGust(Weather weather, double now) => Open && _brain.SendGust(weather, now, Clock);

    bool TryOpen()
    {
        try
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true, Blocking = false };
            _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _socket.Bind(new IPEndPoint(IPAddress.Any, s_listen));
            Trouble = "";
            return true;
        }
        catch (SocketException)
        {
            _socket?.Dispose();
            _socket = null;
            Trouble = OperatingSystem.IsMacOS() ? "Couldn't use the network. Check Local Network in Privacy & Security" : "Couldn't use the network. Windows Firewall may be blocking CozyDesk";
            return false;
        }
    }

    readonly HashSet<IPEndPoint> _sending = [];

    void Send(in Letter letter)
    {
        var data = LinkSeal.Close(_key!, letter);
        _sending.Clear();
        foreach (var to in _reach) _sending.Add(new(to, s_send));
        if (_direct is not null) _sending.Add(new(_direct, s_send));
        // Friends heard from directly, and those a friend has told us about: over a VPN there is no "everyone here" address.
        foreach (var (_, (at, _)) in _heard) _sending.Add(at);
        foreach (var (at, _) in _told) _sending.Add(at);
        foreach (var to in _sending) SendTo(data, to);
    }

    void SendTo(byte[] data, IPEndPoint to)
    {
        try { _socket!.SendTo(data, to); }
        catch (SocketException) { } // that network is down; another may not be
    }

    /// <summary>The "everyone here" address of each network this computer is on, plus itself.</summary>
    static List<IPAddress> Broadcasts()
    {
        var all = new List<IPAddress> { IPAddress.Broadcast };
        try
        {
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in card.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork || all.Count >= 8) continue;
                    byte[] ip = a.Address.GetAddressBytes(), mask = a.IPv4Mask.GetAddressBytes();
                    for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                    var broadcast = new IPAddress(ip);
                    if (!all.Contains(broadcast)) all.Add(broadcast);
                }
            }
        }
        catch (NetworkInformationException) { }
        return all;
    }

    static async Task<IPAddress?> Find(string name)
    {
        try
        {
            if (IPAddress.TryParse(name, out var given)) return given.AddressFamily == AddressFamily.InterNetwork ? given : null;
            var found = await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork).ConfigureAwait(false);
            return found.Length > 0 ? found[0] : null;
        }
        catch (Exception e) when (e is SocketException or ArgumentException) { return null; }
    }

    void Close()
    {
        if (_socket is not null && _key is not null)
        {
            Send(_brain.Farewell(Clock));
            _brain.Reset();
        }
        _socket?.Dispose();
        (_socket, _key, _newKey, _room, Trouble) = (null, null, null, "", "");
        _heard.Clear();
        _told.Clear();
        _nextTry = 0;
    }

    public void Dispose() => Close();
}
