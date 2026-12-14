namespace CozyDesk.Core;

/// <summary>Procedural ambience: filtered noise for rain and wind, random pops over a rumble for fire. Never allocates.</summary>
public sealed class SoundSynth(int sampleRate = 32000)
{
    uint _rng = 0xC02ED35C;
    float _master, _rain, _fire, _wind;
    Channel _left, _right;
    float _pop, _popDecay, _popTone, _popPan = 0.5f, _gust, _gustTarget;
    double _gustClock;

    struct Channel { public float RainLow, RainHigh, Brown, WindBand, WindLow, PopLow; }

    /// <summary>Fills interleaved stereo 16-bit samples, gliding to the requested levels to avoid clicks.</summary>
    public void Fill(Span<short> stereo, Sound s, bool audible)
    {
        float master = audible && !s.Muted ? Curve(s.Volume) : 0;
        float rain = Curve(s.Rain), fire = Curve(s.Fire), wind = Curve(s.Wind);
        float glide = 1f / (0.15f * sampleRate);
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            _master += (master - _master) * glide;
            _rain += (rain - _rain) * glide;
            _fire += (fire - _fire) * glide;
            _wind += (wind - _wind) * glide;

            _gustClock += 1.0 / sampleRate;
            if (_gustClock > 3) { _gustClock = 0; _gustTarget = Unit(); }
            _gust += (_gustTarget - _gust) * (0.5f / sampleRate);

            if (Unit() < 7f / sampleRate)
            {
                float u = Unit();
                _pop = 0.15f + 0.85f * u * u * u;
                _popDecay = MathF.Exp(-1f / ((0.0015f + 0.008f * Unit()) * sampleRate));
                _popTone = 0.2f + 0.6f * Unit();
                _popPan = 0.2f + 0.6f * Unit();
            }
            _pop *= _popDecay;

            stereo[i] = Render(ref _left, 1 - _popPan);
            stereo[i + 1] = Render(ref _right, _popPan);
        }
    }

    short Render(ref Channel c, float pan)
    {
        float noise = Noise();
        c.RainLow += (noise - c.RainLow) * 0.42f;
        c.RainHigh += (c.RainLow - c.RainHigh) * 0.06f;
        float rain = (c.RainLow - c.RainHigh) * 0.5f;

        c.Brown = (c.Brown + Noise() * 0.02f) * 0.996f;
        c.PopLow += (Noise() * _pop - c.PopLow) * _popTone;
        float fire = c.Brown * 0.9f + c.PopLow * pan * 1.6f;

        // State-variable band-pass whose pitch and loudness follow the gusts.
        float f = 0.035f + 0.09f * _gust;
        c.WindLow += f * c.WindBand;
        float high = Noise() * 0.35f - c.WindLow - 0.35f * c.WindBand;
        c.WindBand += f * high;
        float wind = c.WindBand * (0.35f + 0.9f * _gust);

        float mix = (rain * _rain + fire * _fire + wind * _wind) * _master * 1.4f;
        return (short)(MathF.Tanh(mix) * 32000);
    }

    static float Curve(double percent) { float v = (float)Math.Clamp(percent, 0, 100) / 100; return v * v; }

    float Noise() => Unit() * 2 - 1;

    float Unit()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }
}
