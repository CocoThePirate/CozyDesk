namespace CozyDesk.Core;

/// <summary>A global shortcut. Modifier bits match Win32 MOD_* values.</summary>
public readonly record struct Hotkey(uint Modifiers, uint Key)
{
    public const string Default = "Ctrl+Alt+C";
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    /// <summary>Accepts e.g. "Ctrl+Alt+C" or "Win+Shift+F9". Needs Ctrl, Alt or Win, so typing is never hijacked.</summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint mods = 0, key = 0;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim().ToUpperInvariant();
            switch (part)
            {
                case "CTRL": mods |= Ctrl; continue;
                case "ALT": mods |= Alt; continue;
                case "SHIFT": mods |= Shift; continue;
                case "WIN": mods |= Win; continue;
            }
            if (key != 0) return false;
            if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) key = part[0];
            else if (part.Length is 2 or 3 && part[0] == 'F' && int.TryParse(part.AsSpan(1), out int f) && f is >= 1 and <= 24) key = (uint)(0x70 + f - 1);
            else return false;
        }
        if (key == 0 || (mods & (Ctrl | Alt | Win)) == 0) return false;
        hotkey = new(mods, key);
        return true;
    }
}
