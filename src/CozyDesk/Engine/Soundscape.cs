using System.Runtime.InteropServices;
using CozyDesk.Core;

namespace CozyDesk.Engine;

/// <summary>
/// Plays <see cref="SoundSynth"/> through the default audio device. The thread and device exist only while
/// something is audible, so a muted CozyDesk lets the audio hardware sleep.
/// </summary>
sealed unsafe partial class Soundscape : IDisposable
{
    const int SampleRate = 32000, FramesPerBuffer = SampleRate / 10, BufferCount = 3, BufferBytes = FramesPerBuffer * 4;

    volatile Sound _sound = new();
    volatile bool _audible, _hoot;
    volatile int _chime; // 1 rising, 2 falling
    Thread? _thread;

    public void Set(Sound sound, bool allowed)
    {
        _sound = sound;
        _audible = allowed && sound.Audible;
        if (_audible || _chime != 0) Start();
    }

    void Start()
    {
        if (_thread is { IsAlive: true }) return;
        _thread = new Thread(Play) { IsBackground = true, Name = "Soundscape", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>The focus timer's bells, heard even while ambient sound is off.</summary>
    public void Chime(bool rising)
    {
        _chime = rising ? 1 : 2;
        Start();
    }

    /// <summary>One owl call, if sound is on at all.</summary>
    public void Hoot() => _hoot = _audible;

    void Play()
    {
        WAVEFORMATEX format = new() { Tag = 1, Channels = 2, Rate = SampleRate, BytesPerSec = SampleRate * 4, BlockAlign = 4, Bits = 16 };
        using var ready = new AutoResetEvent(false);
        nint device;
        if (waveOutOpen(&device, uint.MaxValue /* WAVE_MAPPER */, &format, ready.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000 /* CALLBACK_EVENT */) != 0) return;

        var synth = new SoundSynth(SampleRate);
        var memory = (byte*)NativeMemory.AllocZeroed(BufferCount * (nuint)(BufferBytes + sizeof(WAVEHDR)));
        var headers = (WAVEHDR*)(memory + BufferCount * BufferBytes);
        for (int i = 0; i < BufferCount; i++)
        {
            headers[i] = new() { Data = memory + i * BufferBytes, Length = BufferBytes };
            waveOutPrepareHeader(device, &headers[i], (uint)sizeof(WAVEHDR));
            headers[i].Flags |= WHDR_DONE;
        }

        int silentBuffers = 0;
        bool failed = false;
        while (!failed && silentBuffers < 10) // after a second of silence (the fade-out), shut down
        {
            for (int i = 0; i < BufferCount; i++)
            {
                if ((headers[i].Flags & WHDR_DONE) == 0) continue;
                bool audible = _audible;
                if (_chime is > 0 and var bells) { _chime = 0; synth.Chime(bells == 1); }
                silentBuffers = audible || synth.Chiming ? 0 : silentBuffers + 1;
                if (_hoot) { _hoot = false; synth.Hoot(); }
                synth.Fill(new Span<short>(headers[i].Data, BufferBytes / 2), _sound, audible);
                headers[i].Flags &= ~WHDR_DONE;
                failed |= waveOutWrite(device, &headers[i], (uint)sizeof(WAVEHDR)) != 0;
            }
            ready.WaitOne(500);
        }

        waveOutReset(device);
        for (int i = 0; i < BufferCount; i++) waveOutUnprepareHeader(device, &headers[i], (uint)sizeof(WAVEHDR));
        waveOutClose(device);
        NativeMemory.Free(memory);
    }

    public void Dispose()
    {
        _audible = false;
        _thread?.Join(1500);
    }

    const uint WHDR_DONE = 1;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WAVEFORMATEX { public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort BlockAlign, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public byte* Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }

    [LibraryImport("winmm")] private static partial int waveOutOpen(nint* device, uint id, WAVEFORMATEX* format, nint callback, nint instance, uint flags);
    [LibraryImport("winmm")] private static partial int waveOutPrepareHeader(nint device, WAVEHDR* header, uint size);
    [LibraryImport("winmm")] private static partial int waveOutUnprepareHeader(nint device, WAVEHDR* header, uint size);
    [LibraryImport("winmm")] private static partial int waveOutWrite(nint device, WAVEHDR* header, uint size);
    [LibraryImport("winmm")] private static partial int waveOutReset(nint device);
    [LibraryImport("winmm")] private static partial int waveOutClose(nint device);
}
