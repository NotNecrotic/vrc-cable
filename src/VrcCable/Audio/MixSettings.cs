namespace VrcCable.Audio;

/// <summary>Current volumes, shared between the window and the audio thread.</summary>
internal sealed class MixSettings
{
    /// <summary>Music volume from 0 to 100.</summary>
    public volatile float MusicVolume = 80;

    /// <summary>Mic volume from 0 to 100.</summary>
    public volatile float MicVolume = 100;

    public volatile bool MusicMuted;
    public volatile bool MicMuted;

    /// <summary>Music multiplier after volume and mute.</summary>
    public float MusicGain => MusicMuted ? 0 : SliderToGain(MusicVolume);

    /// <summary>Mic multiplier after volume and mute.</summary>
    public float MicGain => MicMuted ? 0 : SliderToGain(MicVolume);

    /// <summary>Converts a volume to a multiplier. 100 is unchanged and 70 is about half.</summary>
    public static float SliderToGain(float v) => (float)Math.Pow(v / 100.0, 2);
}
