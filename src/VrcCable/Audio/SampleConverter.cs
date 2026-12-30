using NAudio.Wave;

namespace VrcCable.Audio;

/// <summary>Converts captured audio from any supported format to stereo float.</summary>
internal static class SampleConverter
{
    private static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    public static bool IsFloat(WaveFormat format) =>
        format.Encoding == WaveFormatEncoding.IeeeFloat ||
        (format is WaveFormatExtensible ext && ext.SubFormat == FloatSubFormat);

    /// <summary>Converts the audio and returns the number of frames written.</summary>
    public static int ToStereoFloat(ReadOnlySpan<byte> src, WaveFormat format, Span<float> destStereo)
    {
        int channels = format.Channels;
        int bytesPerSample = format.BitsPerSample / 8;
        int frameBytes = bytesPerSample * channels;
        int frames = Math.Min(src.Length / frameBytes, destStereo.Length / 2);
        bool isFloat = IsFloat(format);

        for (int f = 0; f < frames; f++)
        {
            var frame = src.Slice(f * frameBytes, frameBytes);
            float l = ReadSample(frame, 0, bytesPerSample, isFloat);
            float r = channels > 1 ? ReadSample(frame, 1, bytesPerSample, isFloat) : l;
            destStereo[f * 2] = l;
            destStereo[f * 2 + 1] = r;
        }
        return frames;
    }

    private static float ReadSample(ReadOnlySpan<byte> frame, int channel, int bytesPerSample, bool isFloat)
    {
        var s = frame.Slice(channel * bytesPerSample, bytesPerSample);
        return (bytesPerSample, isFloat) switch
        {
            (4, true) => BitConverter.ToSingle(s),
            (2, false) => BitConverter.ToInt16(s) / 32768f,
            (3, false) => ((s[0] << 8) | (s[1] << 16) | (s[2] << 24)) / 2147483648f,
            (4, false) => BitConverter.ToInt32(s) / 2147483648f,
            _ => 0f,
        };
    }
}
