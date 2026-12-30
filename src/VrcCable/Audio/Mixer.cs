using NAudio.Wave;

namespace VrcCable.Audio;

/// <summary>
/// Mixes the music and mic at their set volumes and limits the result to prevent harsh
/// clipping. Outputs silence when there is no audio.
/// </summary>
internal sealed class Mixer : ISampleProvider
{
    private readonly InputChannel _music;
    private readonly InputChannel _mic;
    private readonly MixSettings _settings;
    private float[] _musicBuf = [];
    private float[] _micBuf = [];
    private float _lastMusicGain, _lastMicGain;

    public Mixer(InputChannel music, InputChannel mic, MixSettings settings, int sampleRate, int channels)
    {
        _music = music;
        _mic = mic;
        _settings = settings;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        int frames = buffer.Length / channels;
        if (frames == 0) return 0;
        if (_musicBuf.Length < frames * 2)
        {
            _musicBuf = new float[frames * 2];
            _micBuf = new float[frames * 2];
        }

        _music.Read(_musicBuf, frames, WaveFormat.SampleRate);
        _mic.Read(_micBuf, frames, WaveFormat.SampleRate);

        // Change volume gradually to avoid clicks.
        float musicGain = MixSettings.SliderToGain(_settings.MusicVolume);
        float micGain = MixSettings.SliderToGain(_settings.MicVolume);
        float musicStep = (musicGain - _lastMusicGain) / frames;
        float micStep = (micGain - _lastMicGain) / frames;

        for (int f = 0; f < frames; f++)
        {
            float mg = _lastMusicGain + musicStep * (f + 1);
            float vg = _lastMicGain + micStep * (f + 1);
            float l = SoftClip(_musicBuf[f * 2] * mg + _micBuf[f * 2] * vg);
            float r = SoftClip(_musicBuf[f * 2 + 1] * mg + _micBuf[f * 2 + 1] * vg);
            int o = f * channels;
            buffer[o] = l;
            if (channels > 1) buffer[o + 1] = r;
            for (int c = 2; c < channels; c++) buffer[o + c] = 0f;
        }

        _lastMusicGain = musicGain;
        _lastMicGain = micGain;
        return frames * channels;
    }

    /// <summary>Leaves audio below 0.8 alone and smoothly limits anything louder to 1.0.</summary>
    private static float SoftClip(float x)
    {
        const float knee = 0.8f;
        float a = MathF.Abs(x);
        if (a <= knee) return x;
        float y = knee + (1f - knee) * MathF.Tanh((a - knee) / (1f - knee));
        return MathF.CopySign(y, x);
    }
}
