using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VrcCable.Audio;

/// <summary>
/// Holds audio from one source, either the music or the mic, until the mixer needs it.
/// Audio devices run at slightly different speeds, so playback speed is adjusted by up to
/// 0.5% to stop crackles and growing delay.
/// </summary>
internal sealed class InputChannel
{
    private const int CapacityMs = 500;
    private const int TargetMs = 40;
    private const double MaxDriftCorrection = 0.005;

    private readonly object _lock = new();
    private float[] _ring = new float[2];
    private int _capacityFrames = 1;
    private int _readFrame;
    private int _countFrames;
    private int _sourceRate = 48000;
    private int _targetFrames = 1920;
    private double _frac;
    private float _prevL, _prevR;
    private double _fillAverage;
    private bool _buffering = true;
    private float[] _scratch = new float[4096];

    /// <summary>Loudest level in the last read, used by the level bars.</summary>
    public float Peak { get; private set; }

    /// <summary>Clears the buffer for a new source.</summary>
    public void Configure(int sourceRate)
    {
        lock (_lock)
        {
            _sourceRate = sourceRate;
            _capacityFrames = sourceRate * CapacityMs / 1000;
            _targetFrames = sourceRate * TargetMs / 1000;
            _ring = new float[_capacityFrames * 2];
            Clear();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _readFrame = 0;
            _countFrames = 0;
            _frac = 0;
            _prevL = _prevR = 0;
            _fillAverage = _targetFrames;
            _buffering = true;
        }
    }

    /// <summary>Adds captured audio. Called from a capture thread.</summary>
    public void Write(ReadOnlySpan<byte> data, WaveFormat format, AudioClientBufferFlags flags)
    {
        int maxFrames = data.Length / format.BlockAlign;
        if (maxFrames == 0) return;

        if (_scratch.Length < maxFrames * 2) _scratch = new float[maxFrames * 2];
        var stereo = _scratch.AsSpan(0, maxFrames * 2);

        int frames;
        if ((flags & AudioClientBufferFlags.Silent) != 0)
        {
            stereo.Clear();
            frames = maxFrames;
        }
        else
        {
            frames = SampleConverter.ToStereoFloat(data, format, stereo);
        }

        lock (_lock)
        {
            for (int f = 0; f < frames; f++)
            {
                if (_countFrames == _capacityFrames)
                {
                    // The buffer is full, so drop the oldest audio.
                    _readFrame = (_readFrame + 1) % _capacityFrames;
                    _countFrames--;
                }
                int w = (_readFrame + _countFrames) % _capacityFrames;
                _ring[w * 2] = stereo[f * 2];
                _ring[w * 2 + 1] = stereo[f * 2 + 1];
                _countFrames++;
            }
        }
    }

    /// <summary>
    /// Fills the buffer with stereo audio at the output rate, using silence if there isn't
    /// enough. Called from the output thread.
    /// </summary>
    public void Read(Span<float> destStereo, int frames, int outputRate)
    {
        destStereo = destStereo[..(frames * 2)];
        destStereo.Clear();
        float peak = 0f;

        lock (_lock)
        {
            if (_buffering)
            {
                if (_countFrames < _targetFrames) { Peak = 0; return; }
                _buffering = false;
                _fillAverage = _countFrames;
            }

            // Too far behind to catch up smoothly, so skip ahead.
            if (_countFrames > _targetFrames * 4)
            {
                int skip = _countFrames - _targetFrames;
                _readFrame = (_readFrame + skip) % _capacityFrames;
                _countFrames -= skip;
                _fillAverage = _countFrames;
            }

            _fillAverage = _fillAverage * 0.98 + _countFrames * 0.02;
            double error = (_fillAverage - _targetFrames) / _targetFrames;
            double correction = Math.Clamp(error * 0.05, -MaxDriftCorrection, MaxDriftCorrection);
            double step = (double)_sourceRate / outputRate * (1.0 + correction);

            for (int f = 0; f < frames; f++)
            {
                if (_countFrames < 3)
                {
                    _buffering = true; // Ran out of audio, so wait for more
                    break;
                }

                // Hermite interpolation keeps the treble, which linear interpolation dulls.
                int i0 = _readFrame;
                int i1 = (i0 + 1) % _capacityFrames;
                int i2 = (i0 + 2) % _capacityFrames;
                float t = (float)_frac;
                float l = Hermite(_prevL, _ring[i0 * 2], _ring[i1 * 2], _ring[i2 * 2], t);
                float r = Hermite(_prevR, _ring[i0 * 2 + 1], _ring[i1 * 2 + 1], _ring[i2 * 2 + 1], t);
                destStereo[f * 2] = l;
                destStereo[f * 2 + 1] = r;
                peak = MathF.Max(peak, MathF.Max(MathF.Abs(l), MathF.Abs(r)));

                _frac += step;
                while (_frac >= 1.0 && _countFrames > 2)
                {
                    _frac -= 1.0;
                    _prevL = _ring[_readFrame * 2];
                    _prevR = _ring[_readFrame * 2 + 1];
                    _readFrame = (_readFrame + 1) % _capacityFrames;
                    _countFrames--;
                }
            }
        }

        Peak = peak;
    }

    private static float Hermite(float xm1, float x0, float x1, float x2, float t)
    {
        float c1 = 0.5f * (x1 - xm1);
        float c2 = xm1 - 2.5f * x0 + 2f * x1 - 0.5f * x2;
        float c3 = 0.5f * (x2 - xm1) + 1.5f * (x0 - x1);
        return ((c3 * t + c2) * t + c1) * t + x0;
    }
}
