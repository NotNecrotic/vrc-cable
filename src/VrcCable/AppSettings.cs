using System.IO;
using System.Text.Json;

namespace VrcCable;

internal static class AppPaths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VrcCable");
}

internal sealed class AppSettings
{
    /// <summary>The chosen mic. Null uses the Windows default.</summary>
    public string? MicDeviceId { get; set; }
    /// <summary>Process name of the music app, such as Spotify or chrome.</summary>
    public string SourceApp { get; set; } = "Spotify";
    // Volumes from 0 to 100, where 100 is unchanged.
    public double MusicVolume { get; set; } = 80;
    public double MicVolume { get; set; } = 100;
    /// <summary>True once the user has dismissed the VRChat mic reminder.</summary>
    public bool MicTipDone { get; set; }

    private static string FilePath => Path.Combine(AppPaths.DataDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* Use the defaults */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* The app still works without saved settings */ }
    }
}
