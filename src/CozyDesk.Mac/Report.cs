using System.Globalization;
using System.Text;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>What the build checks: a plain report of what CozyDesk sees and does, and a few steps to take on the way.</summary>
sealed partial class App
{
    public double ReportAfter { get; set; }
    /// <summary>Steps such as "3:visit 6:sweep", taken that many seconds in.</summary>
    public string Script { get; set; } = "";
    readonly HashSet<string> _done = [];
    double _measureFrom = -1, _cpuFrom, _framesFrom, _nextAutoThrow;
    bool _autoThrow;
    int _throws;
    FightRole _sawRole;
    string _lastFight = "none";
    int _framesTotal;

    void ReportTick(double now)
    {
        foreach (var step in Script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = step.Split(':');
            if (parts.Length != 2 || _done.Contains(step) || now < double.Parse(parts[0], CultureInfo.InvariantCulture)) continue;
            _done.Add(step);
            Console.WriteLine($"[{now:0.0}s] {parts[1]}");
            switch (parts[1])
            {
                case "visit": Summon(); break;
                case "sweep": Sweep(); break;
                case "settings": Settings.Open(); break;
                case "close": Settings.Close(); break;
                case "focus": SetFocus(25); break;
                case "celebrate": SetFocus(25); _companions.Focus.Stop(); _companions.Celebrate(); break;
                case "toggle": _config.Enabled = !_config.Enabled; Changed(); break;
                case "play": TogglePlay(); break;
                case "send": SendVisit(); break;
                case "sendbo": SendVisit(to: _link.Brain.All.FirstOrDefault(f => f.Name == "Bo").Id); break; // in a group, to one friend in particular
                case "lookover": OpenLookout(Friend); break;
                case "fight": StartFight(Friend); break;
                case "accept": if (Together.Invitation.Length > 0) JoinFight(); break;
                case "autothrow": _autoThrow = true; break;
                case "recall": Recall(); break;
                case "together": SetFocus(25, together: true); break;
                case "joinfocus": JoinFocus(); break;
                case "christmas": _holidayOverride = Holiday.Christmas; break;
                case "milestone": _companions.ShowNote(null, new("1,000 snowflakes have fallen!", Gift.Snowflake)); break;
                case "snowman" when _screens.Find(s => s.Home) is { } h: _snowmen.Build((h.Span.Left + h.Span.Right) / 2, h.Ground, h.Span.Left, h.Span.Right, h.Scale); break;
                case "measure": (_measureFrom, _cpuFrom) = (now, Environment.CpuUsage.TotalTime.TotalSeconds); _framesFrom = _framesTotal; break;
            }
        }
        // Stands in for a player: a throw every so often, about right to reach the other side.
        if (_autoThrow && now >= _nextAutoThrow && Together.Role is FightRole.Host or FightRole.Guest)
        {
            _nextAutoThrow = now + 1.1;
            bool host = Together.Role == FightRole.Host;
            if (Together.Throw((host ? 1 : -1) * 78, 78, now, LinkUp.Clock)) _throws++;
        }
        if (Together.Role != FightRole.None) _sawRole = Together.Role;
        if ((Together.Fight ?? Together.Seen) is { } fight) _lastFight = $"{fight.Phase}, score {fight.Fighters[1].Hits} - {fight.Fighters[0].Hits}, winner {fight.Winner}";
        if (ReportAfter <= 0 || now < ReportAfter) return;
        Console.WriteLine(Report(now));
        Console.Out.Flush();
        Environment.Exit(_framesTotal > 0 || !_config.Enabled ? 0 : 1);
    }

    string Report(double now)
    {
        var r = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        r.AppendLine("CozyDesk for Mac report");
        r.AppendLine(inv, $"macOS: {Read(Send(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("operatingSystemVersionString")))}");
        r.AppendLine(inv, $"GPU: {_graphics?.Gpu.Name ?? (_noGpu ? "none" : "not started")}");
        r.AppendLine(inv, $"State: {_state}; weather {_scene.Weather}, density {_scene.Density:0}");
        foreach (var s in _screens)
        {
            var d = s.Dock;
            string dock = d.AtBottom ? string.Create(inv, $"Dock {d.Left:0} to {d.Right:0}, {d.Height:0} high, {d.Icons} icons of {d.Tile:0}") : "no Dock along the bottom";
            string window = s.Overlay is { } o ? (o.Visible ? (o.Seen ? "showing" : "hidden by macOS") : "put away") : "none";
            r.AppendLine(inv, $"Screen {s.Id}: {s.Display.Frame.W:0} x {s.Display.Frame.H:0} points at {s.Scale}x{(s.Home ? ", home" : "")}; {dock}; {s.Field.FallingCount} falling, {s.Field.SettledCount} settled, {s.Field.Ledges.Length} ledges, frost {s.Field.Frost:0.00}, sweeping {s.Field.Sweeping}; window {window}");
        }
        double span = _measureFrom >= 0 ? now - _measureFrom : 0;
        double cpu = span > 0 ? (Environment.CpuUsage.TotalTime.TotalSeconds - _cpuFrom) / span * 100 : _cpuPercent;
        double fps = span > 0 ? (_framesTotal - _framesFrom) / span : _fps;
        r.AppendLine(inv, $"Speed: {fps:0.0} of {_config.TargetFps} frames a second, {_drawMs:0.00} ms of work each");
        r.AppendLine(inv, $"Cost: {cpu:0.0}% of one core, {Environment.WorkingSet / 1048576.0:0} MB, {GC.CollectionCount(0)} collections");
        r.AppendLine(inv, $"Visitors: {_visitors.Count} about, {_visitors.Arrivals} groups so far");
        int n = 0;
        foreach (var w in PetWindow.All)
            r.AppendLine(inv, $"Pet window {++n}: {(w.Visible ? "showing" : "hidden")} at {w.Frame.X:0},{w.Frame.Y:0} size {w.Frame.W:0} x {w.Frame.H:0}, takes the mouse: {(w.TakesMouse ? "yes" : "no")}");
        r.AppendLine(inv, $"Companions: {_companions.Count}, focus: {_companions.Focus.Describe(now)}");
        r.AppendLine(inv, $"Shortcut {Shortcut.Symbols(_config.Hotkey)}: {(_hotkeyOk ? "registered" : "NOT registered")}");
        r.AppendLine(inv, $"Settings window: {Settings.Describe()}");
        var brain = _link.Brain;
        r.AppendLine(inv, $"Friends: {brain.Friends} ({string.Join(", ", brain.All.Select(f => $"{f.Name} v{f.Version}"))}); link {(_link.Open ? "open" : "closed")} {_link.Trouble}");
        r.AppendLine(inv, $"Visits: pet away {brain.PetIsAway} at {brain.NameOf(brain.Host)}, sleepover {brain.OnSleepover}, guest here {brain.HasGuest}");
        r.AppendLine(inv, $"Together: watching {Together.Watching != 0}, looked at {brain.Watched(now)}, lookout {(_lookout is { Open: true } ? "open" : "closed")}, fight role {Together.Role} (was {_sawRole}), {_throws} throws, last fight {_lastFight}");
        r.AppendLine(inv, $"Snowmen: {_snowmen.Count}; ball {_ball.State}, portals {_ball.Portals}");
        var book = _journal.Book;
        r.AppendLine(inv, $"Focus together: {(brain.FocusingTogether ? "yes" : "no")}, with {string.Join(", ", brain.FocusBuddies)}; holiday {_companions.Holiday}");
        r.AppendLine(inv, $"Scrapbook: {book.TotalFallen} fallen, {book.Stats.Caught} caught, {book.Keepsakes.Count} postcards, {book.Fights.Sum(f => f.Wins + f.Losses)} fights, {book.Stats.SnowballsThrown} snowballs, walked {book.Stats.Walked.Values.Sum():0} px");
        if (_screens.Find(s => s.Home)?.Overlay is { Visible: true } home)
        {
            // Which window would a click in the middle of the screen go to? Anything but ours.
            var f = home.Frame;
            nint hit = Send(Class("NSWindow"), Sel("windowNumberAtPoint:belowWindowWithWindowNumber:"), new Dot(f.X + f.W / 2, f.Y + f.H / 2), 0);
            r.AppendLine(inv, $"Clicks pass through: {(hit != Send(home.Window, Sel("windowNumber")) ? "yes" : "NO")}");
        }
        return r.ToString();
    }
}
