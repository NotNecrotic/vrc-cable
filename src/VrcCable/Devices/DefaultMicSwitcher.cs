using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;

namespace VrcCable.Devices;

/// <summary>
/// Makes CABLE Output the default Windows mic while the app is on, then restores the
/// original. The original is saved to disk first so it can be restored after a crash.
/// </summary>
internal static class DefaultMicSwitcher
{
    private static readonly Role[] Roles = [Role.Console, Role.Multimedia, Role.Communications];

    private static string StatePath => Path.Combine(AppPaths.DataDir, "restore-mic.json");

    public static void SwitchTo(string cableOutputId)
    {
        // An existing file means the last session never restored the mic. Keep it, because
        // it holds the real original.
        if (!File.Exists(StatePath))
        {
            var saved = Roles.ToDictionary(r => r.ToString(), r => DeviceCatalog.GetDefaultId(DataFlow.Capture, r));
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(saved));
        }

        foreach (var role in Roles)
            PolicyConfig.SetDefaultEndpoint(cableOutputId, role);
    }

    /// <summary>Restores the original mic if needed. Safe to call at any time.</summary>
    public static void RestoreIfPending()
    {
        if (!File.Exists(StatePath)) return;

        Dictionary<string, string?>? saved = null;
        try { saved = JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(StatePath)); }
        catch { /* The file is damaged, so there is nothing to restore */ }

        if (saved != null)
        {
            foreach (var role in Roles)
            {
                if (saved.TryGetValue(role.ToString(), out var id) && id != null &&
                    DeviceCatalog.GetActiveDevice(id) != null)
                {
                    try { PolicyConfig.SetDefaultEndpoint(id, role); }
                    catch { /* The device was just unplugged */ }
                }
            }
        }

        File.Delete(StatePath);
    }
}
