using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

enum Choice
{
    None, Toggle, Sweep, Companion, Sound, Play, Secret, Open, Quit,
    Focus25, Focus50, StopFocus, Nap, Tag, Hide, Visit, Gust, Sleepover, Fight, LookOver, SendHome, Together25, Together50,
    Preset = 1000,
}

/// <summary>The ❄︎ in the menu bar, and the menu on a companion. Both are built afresh each time they open.</summary>
static unsafe class Menus
{
    static nint s_item, s_menu, s_target;
    static Choice s_chosen;
    static bool s_on = true;

    /// <summary>Asked for the menu's contents just before it opens.</summary>
    public static Action<nint>? Fill;
    public static Action<Choice>? Chosen;

    public static void Create()
    {
        s_target = New(MakeClass("CozyMenuTarget", "NSObject",
            ("choose:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnChoose, "v@:@"),
            ("menuNeedsUpdate:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnOpening, "v@:@")));
        s_item = Keep(Send(Send(Class("NSStatusBar"), Sel("systemStatusBar")), Sel("statusItemWithLength:"), -1.0));
        Send(Send(s_item, Sel("button")), Sel("setTitle:"), Text("❄︎"));
        s_menu = Keep(New("NSMenu"));
        Send(s_menu, Sel("setDelegate:"), s_target);
        Send(s_item, Sel("setMenu:"), s_menu);
    }

    /// <summary>Greys the icon while CozyDesk is switched off.</summary>
    public static void Update(bool on, string tip)
    {
        nint button = Send(s_item, Sel("button"));
        if (on != s_on) Send(button, Sel("setAppearsDisabled:"), on ? 0 : 1);
        s_on = on;
        Send(button, Sel("setToolTip:"), Text(tip));
    }

    [UnmanagedCallersOnly]
    static void OnOpening(nint self, nint what, nint menu)
    {
        if (menu != s_menu) return;
        Send(menu, Sel("removeAllItems"));
        Fill?.Invoke(menu);
    }

    [UnmanagedCallersOnly]
    static void OnChoose(nint self, nint what, nint item)
    {
        s_chosen = (Choice)Send(item, Sel("tag"));
        if (s_popping) return; // a companion's menu reports once it has closed
        Chosen?.Invoke(s_chosen);
    }

    public static nint Add(nint menu, string title, Choice choice, bool ticked = false, bool enabled = true, string key = "")
    {
        nint item = Send(menu, Sel("addItemWithTitle:action:keyEquivalent:"), Text(title), enabled ? Sel("choose:") : 0, Text(key));
        Send(item, Sel("setTarget:"), s_target);
        Send(item, Sel("setTag:"), (nint)choice);
        if (ticked) Send(item, Sel("setState:"), 1);
        if (!enabled) Send(item, Sel("setEnabled:"), 0);
        return item;
    }

    public static void Line(nint menu) => Send(menu, Sel("addItem:"), Send(Class("NSMenuItem"), Sel("separatorItem")));

    public static nint Submenu(nint menu, string title)
    {
        nint item = Send(menu, Sel("addItemWithTitle:action:keyEquivalent:"), Text(title), 0, Text(""));
        nint inner = Send(New("NSMenu"), Sel("autorelease"));
        Send(item, Sel("setSubmenu:"), inner);
        return inner;
    }

    public static string SweepLabel(Weather weather) =>
        weather switch { Weather.Snow => "Clear snow", Weather.Sakura => "Rake petals", _ => "Rake leaves" };

    /// <summary>The main menu's contents.</summary>
    public static void Build(nint menu, CozyConfig config, Scene shown, bool playing)
    {
        Add(menu, "Cozy weather", Choice.Toggle, config.Enabled);
        nint presets = Submenu(menu, "Presets");
        var all = Preset.BuiltIn.Concat(config.CustomPresets).ToList();
        for (int i = 0; i < all.Count; i++) Add(presets, all[i].Name, Choice.Preset + i, all[i].Scene == config.Scene);
        if (config.Enabled && shown.CanSweep) Add(menu, SweepLabel(shown.Weather), Choice.Sweep);
        Line(menu);
        Add(menu, "Desk companions", Choice.Companion, config.Companion.Visible);
        Add(menu, "Ambient sound", Choice.Sound, !config.Sound.Muted);
        Add(menu, "Play mode", Choice.Play, playing);
        Add(menu, "Hide from screenshots", Choice.Secret, config.HideFromCapture);
        Line(menu);
        Add(menu, "Open CozyDesk…", Choice.Open, key: ",");
        Add(menu, "Quit CozyDesk", Choice.Quit, key: "q");
    }

    static bool s_popping;

    /// <summary>The menu on a companion, at the pointer. Returns what was chosen once it closes and, for a choice about one friend, who.</summary>
    /// <param name="friends">Everyone in the room. With one friend the choices name them; with several each has a list of names.</param>
    public static (Choice Choice, ulong Friend) Pet(FocusTimer focus, double now, bool several, bool playing, IReadOnlyList<FriendInfo> friends)
    {
        nint menu = Send(New("NSMenu"), Sel("autorelease"));
        Send(menu, Sel("setAutoenablesItems:"), 0);
        if (focus.State != FocusState.Off)
        {
            Add(menu, focus.Describe(now), Choice.None, enabled: false);
            Add(menu, focus.State == FocusState.Working ? "Stop focusing" : "End the break", Choice.StopFocus);
            Line(menu);
        }
        Add(menu, "Focus for 25 minutes", Choice.Focus25);
        Add(menu, "Focus for 50 minutes", Choice.Focus50);
        if (focus.State == FocusState.Off && friends.Any(f => f.Version >= 3))
        {
            Add(menu, "Focus together for 25 minutes", Choice.Together25);
            Add(menu, "Focus together for 50 minutes", Choice.Together50);
        }
        Line(menu);
        if (several && focus.State != FocusState.Working)
        {
            Add(menu, "Nap together", Choice.Nap);
            Add(menu, "Play tag", Choice.Tag);
            Line(menu);
        }
        Add(menu, "Play mode: throw snowballs", Choice.Play, playing);
        if (friends.Count == 1)
        {
            var f = friends[0];
            Add(menu, $"Visit {f.Name}", Id(Choice.Visit, 0));
            if (f.Version >= 2)
            {
                Add(menu, $"Sleep over at {f.Name}'s", Id(Choice.Sleepover, 0));
                Add(menu, $"Snowball fight with {f.Name}", Id(Choice.Fight, 0));
                Add(menu, $"Look over at {f.Name}'s desk", Id(Choice.LookOver, 0));
            }
            Add(menu, $"Send a gust to {f.Name}", Choice.Gust);
        }
        else if (friends.Count > 1)
        {
            void List(Choice choice, string title, bool newer)
            {
                nint sub = Submenu(menu, title);
                Send(sub, Sel("setAutoenablesItems:"), 0);
                for (int i = 0; i < friends.Count; i++) Add(sub, friends[i].Name, Id(choice, i), enabled: !newer || friends[i].Version >= 2);
            }
            List(Choice.Visit, "Visit", false);
            if (friends.Any(f => f.Version >= 2))
            {
                List(Choice.Sleepover, "Sleep over at", true);
                List(Choice.Fight, "Snowball fight with", true);
                List(Choice.LookOver, "Look over at", true);
            }
            Add(menu, "Send a gust to everyone", Choice.Gust);
        }
        Line(menu);
        Add(menu, "Hide this one", Choice.Hide);
        Add(menu, "Open CozyDesk…", Choice.Open);
        var chosen = Pop(menu);
        if ((int)chosen < FriendIds) return (chosen, 0);
        int index = (int)chosen / FriendIds - 1;
        return ((Choice)((int)chosen % FriendIds), index < friends.Count ? friends[index].Id : 0);
    }

    /// <summary>Choices about one friend carry which one in the hundreds.</summary>
    const int FriendIds = 100;
    static Choice Id(Choice choice, int friend) => (Choice)((friend + 1) * FriendIds + (int)choice);

    /// <summary>The menu on a friend's companion who is visiting.</summary>
    public static Choice Guest(string friend, bool newer)
    {
        nint menu = Send(New("NSMenu"), Sel("autorelease"));
        Send(menu, Sel("setAutoenablesItems:"), 0);
        Add(menu, $"Visiting from {friend}'s", Choice.None, enabled: false);
        Line(menu);
        if (newer)
        {
            Add(menu, "Snowball fight!", Choice.Fight);
            Add(menu, $"Look over at {friend}'s desk", Choice.LookOver);
        }
        Add(menu, "Send home", Choice.SendHome);
        return Pop(menu);
    }

    static Choice Pop(nint menu)
    {
        s_chosen = Choice.None;
        s_popping = true;
        Send(menu, Sel("popUpMenuPositioningItem:atLocation:inView:"), 0, MacState.Pointer, 0);
        s_popping = false;
        return s_chosen;
    }
}
