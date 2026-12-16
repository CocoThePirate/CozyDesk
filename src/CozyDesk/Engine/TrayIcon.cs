using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

sealed unsafe class TrayIcon : IDisposable
{
    public const uint CallbackMessage = WM_APP + 2;
    readonly nint _hwnd, _on, _off;
    bool _added;

    public TrayIcon(nint hwnd)
    {
        _hwnd = hwnd;
        int size = GetSystemMetrics(49 /* SM_CXSMICON */);
        _on = LoadIcon("cozy.ico", size);
        _off = LoadIcon("cozy-off.ico", size);
    }

    public void Update(bool enabled, string tip)
    {
        NOTIFYICONDATA d = Data();
        d.Flags = 1 | 2 | 4 | 0x80; // message, icon, tip, show tip
        d.CallbackMessage = CallbackMessage;
        d.Icon = enabled ? _on : _off;
        Copy(tip, d.Tip, 128);
        if (_added && Shell_NotifyIconW(1 /* NIM_MODIFY */, &d)) return;
        _added = Shell_NotifyIconW(0 /* NIM_ADD */, &d);
        d.Version = 4;
        Shell_NotifyIconW(4 /* NIM_SETVERSION */, &d);
    }

    /// <summary>Explorer restarted and forgot every icon.</summary>
    public void Forget() => _added = false;

    public void Notify(string title, string text)
    {
        NOTIFYICONDATA d = Data();
        d.Flags = 0x10;
        d.InfoFlags = 2; // warning
        Copy(title, d.InfoTitle, 64);
        Copy(text, d.Info, 256);
        Shell_NotifyIconW(1, &d);
    }

    NOTIFYICONDATA Data() => new() { Size = (uint)sizeof(NOTIFYICONDATA), Hwnd = _hwnd, Id = 1 };

    static void Copy(string text, char* target, int capacity)
    {
        int n = Math.Min(text.Length, capacity - 1);
        text.AsSpan(0, n).CopyTo(new Span<char>(target, capacity));
        target[n] = '\0';
    }

    /// <summary>Picks the closest image in an .ico resource that is at least the wanted size.</summary>
    static nint LoadIcon(string resource, int size)
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream(resource)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        int count = BitConverter.ToUInt16(bytes, 4), best = 0;
        for (int i = 0; i < count; i++)
        {
            best = i;
            int width = bytes[6 + i * 16]; // 0 means 256
            if (width == 0 || width >= size) break;
        }
        uint length = BitConverter.ToUInt32(bytes, 6 + best * 16 + 8);
        int offset = BitConverter.ToInt32(bytes, 6 + best * 16 + 12);
        fixed (byte* p = bytes) return CreateIconFromResourceEx(p + offset, length, 1, 0x30000, size, size, 0);
    }

    const int IdToggle = 1, IdOpen = 2, IdCompanion = 3, IdMute = 4, IdQuit = 5, IdSweep = 6, IdPlay = 7, IdSecret = 8, IdPreset = 100;

    public static string SweepLabel(Weather weather) =>
        weather switch { Weather.Snow => "Clear snow", Weather.Sakura => "Rake petals", _ => "Rake leaves" };

    /// <summary>Shows the menu at the cursor and applies the choice to <paramref name="config"/>.</summary>
    public MenuResult ShowMenu(CozyConfig config, Scene shown, bool playing)
    {
        nint menu = CreatePopupMenu(), presets = CreatePopupMenu();
        var all = Preset.BuiltIn.Concat(config.CustomPresets).ToList();
        for (int i = 0; i < all.Count; i++)
            AppendMenuW(presets, all[i].Scene == config.Scene ? 8u : 0, IdPreset + i, all[i].Name.Replace("&", "&&"));
        AppendMenuW(menu, config.Enabled ? 8u : 0, IdToggle, "Cozy weather\t" + config.Hotkey);
        AppendMenuW(menu, 0x10 /* MF_POPUP */, presets, "Presets");
        if (config.Enabled && shown.CanSweep) AppendMenuW(menu, 0, IdSweep, SweepLabel(shown.Weather));
        AppendMenuW(menu, 0x800, 0, null);
        AppendMenuW(menu, config.Companion.Visible ? 8u : 0, IdCompanion, "Desk companion");
        AppendMenuW(menu, config.Sound.Muted ? 0 : 8u, IdMute, "Ambient sound");
        AppendMenuW(menu, playing ? 8u : 0, IdPlay, "Play mode");
        AppendMenuW(menu, config.HideFromCapture ? 8u : 0, IdSecret, "Hide from screen sharing");
        AppendMenuW(menu, 0x800, 0, null);
        AppendMenuW(menu, 0, IdOpen, "Open CozyDesk…");
        AppendMenuW(menu, 0, IdQuit, "Quit");

        POINT p;
        GetCursorPos(&p);
        SetForegroundWindow(_hwnd); // otherwise the menu would not close when clicking elsewhere
        int id = TrackPopupMenuEx(menu, 0x100 | 0x80 | 2 /* RETURNCMD | NONOTIFY | RIGHTBUTTON */, p.X, p.Y, _hwnd, 0);
        DestroyMenu(menu);

        switch (id)
        {
            case IdToggle: config.Enabled = !config.Enabled; return MenuResult.Changed;
            case IdCompanion: config.Companion.Visible = !config.Companion.Visible; return MenuResult.Changed;
            case IdMute: config.Sound.Muted = !config.Sound.Muted; return MenuResult.Changed;
            case IdSecret: config.HideFromCapture = !config.HideFromCapture; return MenuResult.Changed;
            case IdPlay: return MenuResult.Play;
            case IdSweep: return MenuResult.Sweep;
            case IdOpen: return MenuResult.Open;
            case IdQuit: return MenuResult.Quit;
            case >= IdPreset:
                config.Scene = all[id - IdPreset].Scene with { };
                config.LocalWeather.Enabled = false; // choosing a look takes over from the real weather
                config.Enabled = true;
                return MenuResult.Changed;
            default: return MenuResult.None;
        }
    }

    /// <summary>The menu on a companion, with the focus timer first. Returns the choice and, for a choice about one friend, who.</summary>
    /// <param name="friends">Everyone in the room. With one friend the choices name them; with several each has a list of names.</param>
    public (PetChoice Choice, ulong Friend) ShowPetMenu(FocusTimer focus, double now, bool several, bool playing, IReadOnlyList<FriendInfo> friends)
    {
        nint menu = CreatePopupMenu();
        bool together = friends.Any(f => f.Version >= 3);
        if (focus.State != FocusState.Off)
        {
            AppendMenuW(menu, 1 /* GRAYED */, 0, focus.Describe(now).Replace("&", "&&"));
            AppendMenuW(menu, 0, (nint)PetChoice.Stop, focus.State == FocusState.Working ? "Stop focusing" : "End the break");
            AppendMenuW(menu, 0x800, 0, null);
        }
        AppendMenuW(menu, 0, (nint)PetChoice.Focus25, "Focus for 25 minutes");
        AppendMenuW(menu, 0, (nint)PetChoice.Focus50, "Focus for 50 minutes");
        if (together && focus.State == FocusState.Off)
        {
            AppendMenuW(menu, 0, (nint)PetChoice.Together25, "Focus together for 25 minutes");
            AppendMenuW(menu, 0, (nint)PetChoice.Together50, "Focus together for 50 minutes");
        }
        AppendMenuW(menu, 0x800, 0, null);
        if (several && focus.State != FocusState.Working)
        {
            AppendMenuW(menu, 0, (nint)PetChoice.Nap, "Nap together");
            AppendMenuW(menu, 0, (nint)PetChoice.Play, "Play tag");
            AppendMenuW(menu, 0x800, 0, null);
        }
        AppendMenuW(menu, playing ? 8u : 0, (nint)PetChoice.PlayMode, "Play mode: throw snowballs");
        if (friends.Count == 1)
        {
            var f = friends[0];
            string name = f.Name.Replace("&", "&&");
            AppendMenuW(menu, 0, Id(PetChoice.Visit, 0), $"Visit {name}");
            if (f.Version >= 2)
            {
                AppendMenuW(menu, 0, Id(PetChoice.Sleepover, 0), $"Sleep over at {name}'s");
                AppendMenuW(menu, 0, Id(PetChoice.Fight, 0), $"Snowball fight with {name}");
                AppendMenuW(menu, 0, Id(PetChoice.LookOver, 0), $"Look over at {name}'s desk");
            }
            AppendMenuW(menu, 0, (nint)PetChoice.Gust, $"Send a gust to {name}");
        }
        else if (friends.Count > 1)
        {
            // One list of names for each thing to do with somebody.
            void List(PetChoice choice, string title, bool newer)
            {
                nint sub = CreatePopupMenu();
                for (int i = 0; i < friends.Count; i++)
                    AppendMenuW(sub, newer && friends[i].Version < 2 ? 1u : 0, Id(choice, i), friends[i].Name.Replace("&", "&&"));
                AppendMenuW(menu, 0x10 /* MF_POPUP */, sub, title);
            }
            List(PetChoice.Visit, "Visit", false);
            if (friends.Any(f => f.Version >= 2))
            {
                List(PetChoice.Sleepover, "Sleep over at", true);
                List(PetChoice.Fight, "Snowball fight with", true);
                List(PetChoice.LookOver, "Look over at", true);
            }
            AppendMenuW(menu, 0, (nint)PetChoice.Gust, "Send a gust to everyone");
        }
        AppendMenuW(menu, 0x800, 0, null);
        AppendMenuW(menu, 0, (nint)PetChoice.Hide, "Hide this one");
        AppendMenuW(menu, 0, (nint)PetChoice.Open, "Open CozyDesk…");
        POINT p;
        GetCursorPos(&p);
        SetForegroundWindow(_hwnd);
        int id = TrackPopupMenuEx(menu, 0x100 | 0x80 | 2 | 0x20 /* BOTTOMALIGN: it sits on the taskbar */, p.X, p.Y, _hwnd, 0);
        DestroyMenu(menu); // and the lists inside it
        if (id < FriendIds) return ((PetChoice)id, 0);
        int index = id / FriendIds - 1;
        return ((PetChoice)(id % FriendIds), index < friends.Count ? friends[index].Id : 0);
    }

    /// <summary>Choices about one friend carry which one in the hundreds.</summary>
    const int FriendIds = 100;
    static nint Id(PetChoice choice, int friend) => (friend + 1) * FriendIds + (int)choice;

    /// <summary>The menu on a friend's companion who is visiting.</summary>
    public PetChoice ShowGuestMenu(string friend, bool newer)
    {
        nint menu = CreatePopupMenu();
        string name = friend.Replace("&", "&&");
        AppendMenuW(menu, 1 /* GRAYED */, 0, $"Visiting from {name}'s");
        AppendMenuW(menu, 0x800, 0, null);
        if (newer)
        {
            AppendMenuW(menu, 0, (nint)PetChoice.Fight, "Snowball fight!");
            AppendMenuW(menu, 0, (nint)PetChoice.LookOver, $"Look over at {name}'s desk");
        }
        AppendMenuW(menu, 0, (nint)PetChoice.SendHome, "Send home");
        POINT p;
        GetCursorPos(&p);
        SetForegroundWindow(_hwnd);
        int id = TrackPopupMenuEx(menu, 0x100 | 0x80 | 2 | 0x20, p.X, p.Y, _hwnd, 0);
        DestroyMenu(menu);
        return (PetChoice)id;
    }

    public void Dispose()
    {
        NOTIFYICONDATA d = Data();
        Shell_NotifyIconW(2 /* NIM_DELETE */, &d);
    }
}

enum PetChoice { None, Focus25, Focus50, Stop, Nap, Play, Hide, Open, PlayMode, Visit, Gust, Sleepover, Fight, LookOver, SendHome, Together25, Together50 }

enum MenuResult { None, Changed, Sweep, Play, Open, Quit }
