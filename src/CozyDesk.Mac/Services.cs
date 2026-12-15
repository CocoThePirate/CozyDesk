using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// Plays <see cref="SoundSynth"/> through the default output. The audio queue exists only while something is audible,
/// so a muted CozyDesk lets the sound hardware sleep. macOS fills it from a thread of its own.
/// </summary>
sealed unsafe class Soundscape : IDisposable
{
    const int SampleRate = 32000, FramesPerBuffer = SampleRate / 10, BufferBytes = FramesPerBuffer * 4, Buffers = 3;

    readonly SoundSynth _synth = new(SampleRate);
    readonly GCHandle _self;
    volatile Sound _sound = new();
    volatile bool _audible, _hoot;
    volatile int _chime, _silent; // chime: 1 rising, 2 falling
    nint _queue;

    public Soundscape() => _self = GCHandle.Alloc(this);

    public void Set(Sound sound, bool allowed)
    {
        _sound = sound;
        _audible = allowed && sound.Audible;
        if (_audible || _chime != 0) Start();
        else if (_queue != 0 && _silent >= 10) Stop(); // a second of silence after the fade-out
    }

    /// <summary>The focus timer's bells, heard even while ambient sound is off.</summary>
    public void Chime(bool rising)
    {
        _chime = rising ? 1 : 2;
        Start();
    }

    public void Hoot() => _hoot = _audible;

    void Start()
    {
        if (_queue != 0) return;
        var format = new StreamFormat
        {
            Rate = SampleRate, Format = 0x6C70636D /* lpcm */, Flags = 4 | 8 /* signed, packed */,
            BytesPerPacket = 4, FramesPerPacket = 1, BytesPerFrame = 4, Channels = 2, Bits = 16,
        };
        nint queue;
        if (AudioQueueNewOutput(&format, &Fill, GCHandle.ToIntPtr(_self), 0, 0, 0, &queue) != 0) return;
        _silent = 0;
        for (int i = 0; i < Buffers; i++)
        {
            nint buffer;
            if (AudioQueueAllocateBuffer(queue, BufferBytes, &buffer) != 0) continue;
            Render(buffer);
            AudioQueueEnqueueBuffer(queue, buffer, 0, 0);
        }
        if (AudioQueueStart(queue, 0) != 0) { AudioQueueDispose(queue, 1); return; }
        _queue = queue;
    }

    void Stop()
    {
        AudioQueueStop(_queue, 1);
        AudioQueueDispose(_queue, 1);
        _queue = 0;
    }

    /// <summary>Fills one buffer: capacity at 0, data at 8, size used at 16.</summary>
    void Render(nint buffer)
    {
        bool audible = _audible;
        if (_chime is > 0 and var bells) { _chime = 0; _synth.Chime(bells == 1); }
        if (_hoot) { _hoot = false; _synth.Hoot(); }
        _silent = audible || _synth.Chiming ? 0 : _silent + 1;
        _synth.Fill(new Span<short>(*(void**)(buffer + 8), BufferBytes / 2), _sound, audible);
        *(uint*)(buffer + 16) = BufferBytes;
    }

    [UnmanagedCallersOnly]
    static void Fill(nint user, nint queue, nint buffer)
    {
        if (GCHandle.FromIntPtr(user).Target is not Soundscape me) return;
        me.Render(buffer);
        AudioQueueEnqueueBuffer(queue, buffer, 0, 0);
    }

    public void Dispose()
    {
        if (_queue != 0) Stop();
        _self.Free();
    }
}

/// <summary>The on/off shortcut, held by macOS for the whole system. Needs no permission.</summary>
static unsafe class Shortcut
{
    static nint s_key;
    static bool s_listening;
    public static Action? Pressed;

    /// <summary>Takes the shortcut, or returns false if it makes no sense or another app has it.</summary>
    public static bool Take(string text)
    {
        if (s_key != 0) { UnregisterEventHotKey(s_key); s_key = 0; }
        if (!Hotkey.TryParse(text, out var h) || KeyCode(h.Key) is not { } code) return false;
        if (!s_listening)
        {
            var type = new EventType { Class = 0x6B657962 /* keyb */, Kind = 5 /* hot key pressed */ };
            nint handler;
            InstallEventHandler(GetApplicationEventTarget(), &OnKey, 1, &type, 0, &handler);
            s_listening = true;
        }
        uint mods = ((h.Modifiers & Hotkey.Win) != 0 ? 0x100u : 0) | ((h.Modifiers & Hotkey.Shift) != 0 ? 0x200u : 0)
            | ((h.Modifiers & Hotkey.Alt) != 0 ? 0x800u : 0) | ((h.Modifiers & Hotkey.Ctrl) != 0 ? 0x1000u : 0);
        nint key;
        if (RegisterEventHotKey(code, mods, new HotKeyId { Signature = 0x437A4B79 /* CzKy */, Id = 1 }, GetApplicationEventTarget(), 0, &key) != 0) return false;
        s_key = key;
        return true;
    }

    [UnmanagedCallersOnly]
    static int OnKey(nint call, nint e, nint user)
    {
        Pressed?.Invoke();
        return 0;
    }

    /// <summary>Where a key is on a US keyboard, which is what macOS goes by for shortcuts.</summary>
    static uint? KeyCode(uint key)
    {
        const string letters = "ASDFHGZXCV?BQWERYT123465?97?80?OU?IP?LJ?K????NM";
        if (key is >= 'A' and <= 'Z' or >= '0' and <= '9') { int i = letters.IndexOf((char)key); return i < 0 ? null : (uint)i; }
        ReadOnlySpan<uint> f = [0x7A, 0x78, 0x63, 0x76, 0x60, 0x61, 0x62, 0x64, 0x65, 0x6D, 0x67, 0x6F, 0x69, 0x6B, 0x71, 0x6A, 0x40, 0x4F, 0x50, 0x5A];
        return key is >= 0x70 and < 0x70 + 20 ? f[(int)key - 0x70] : null;
    }

    /// <summary>"Ctrl+Alt+C" as a Mac shows it: ⌃⌥C.</summary>
    public static string Symbols(string text)
    {
        if (!Hotkey.TryParse(text, out var h)) return text;
        string key = h.Key >= 0x70 ? $"F{h.Key - 0x6F}" : ((char)h.Key).ToString();
        return ((h.Modifiers & Hotkey.Ctrl) != 0 ? "⌃" : "") + ((h.Modifiers & Hotkey.Alt) != 0 ? "⌥" : "")
            + ((h.Modifiers & Hotkey.Shift) != 0 ? "⇧" : "") + ((h.Modifiers & Hotkey.Win) != 0 ? "⌘" : "") + key;
    }
}

/// <summary>What the Mac is doing: locked, asleep, on battery, and how long since anyone touched it.</summary>
static class MacState
{
    public static SystemState Read()
    {
        bool locked = false;
        nint session = CGSessionCopyCurrentDictionary();
        if (session != 0)
        {
            locked = Double(Get(session, "CGSSessionScreenIsLocked")) != 0;
            CFRelease(session);
        }
        bool saver = SendBool(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("isLowPowerModeEnabled")) != 0;
        bool onBattery = false;
        int? percent = null;
        nint blob = IOPSCopyPowerSourcesInfo();
        if (blob != 0)
        {
            onBattery = Mac.Read(IOPSGetProvidingPowerSourceType(blob)) == "Battery Power";
            nint sources = IOPSCopyPowerSourcesList(blob);
            for (nint i = 0, n = Count(sources); i < n; i++)
            {
                nint about = IOPSGetPowerSourceDescription(blob, At(sources, i));
                double now = Double(Get(about, "Current Capacity"), -1), most = Double(Get(about, "Max Capacity"), 0);
                if (now >= 0 && most > 0) { percent = (int)Math.Round(now * 100 / most); break; }
            }
            if (sources != 0) CFRelease(sources);
            CFRelease(blob);
        }
        return new(locked, CGDisplayIsAsleep(CGMainDisplayID()) != 0, saver, onBattery, percent);
    }

    /// <summary>Seconds since the last key press, click or mouse movement anywhere.</summary>
    public static double InputAge => CGEventSourceSecondsSinceLastEventType(0 /* combined session */, uint.MaxValue /* any input */);

    /// <summary>The pointer, in points from the bottom-left of the main screen.</summary>
    public static Dot Pointer => SendDot(Class("NSEvent"), Sel("mouseLocation"));

    /// <summary>Control and Shift held together, read without needing any permission.</summary>
    public static bool ControlShift => (Send(Class("NSEvent"), Sel("modifierFlags")) & (1 << 17 | 1 << 18)) == (1 << 17 | 1 << 18);

    /// <summary>True when running as an app with its bundle, rather than as a bare program.</summary>
    public static bool Bundled => Send(Send(Class("NSBundle"), Sel("mainBundle")), Sel("bundleIdentifier")) != 0;

    static bool s_asked;

    /// <summary>A notification in the corner of the screen. macOS asks the user once whether CozyDesk may show them.</summary>
    public static void Notify(string title, string text)
    {
        if (!Bundled || Class("UNUserNotificationCenter") == 0) return;
        nint centre = Send(Class("UNUserNotificationCenter"), Sel("currentNotificationCenter"));
        if (!s_asked)
        {
            s_asked = true;
            Send(centre, Sel("requestAuthorizationWithOptions:completionHandler:"), 1 << 1 | 1 << 2 /* sound, alert */, EmptyBlock);
        }
        nint content = Send(New("UNMutableNotificationContent"), Sel("autorelease"));
        Send(content, Sel("setTitle:"), Text(title));
        Send(content, Sel("setBody:"), Text(text));
        nint request = Send(Class("UNNotificationRequest"), Sel("requestWithIdentifier:content:trigger:"), Text(Guid.NewGuid().ToString()), content, 0);
        Send(centre, Sel("addNotificationRequest:withCompletionHandler:"), request, EmptyBlock);
    }

    /// <summary>Opens CozyDesk when the user logs in, through macOS's own Login Items. Returns false if macOS said no.</summary>
    public static unsafe bool OpenAtLogin(bool on)
    {
        if (!Bundled || Class("SMAppService") == 0) return false;
        nint service = Send(Class("SMAppService"), Sel("mainAppService"));
        bool already = Send(service, Sel("status")) == 1;
        if (already == on) return true;
        nint error = 0;
        return Send(service, Sel(on ? "registerAndReturnError:" : "unregisterAndReturnError:"), (nint)(&error)) != 0;
    }
}
