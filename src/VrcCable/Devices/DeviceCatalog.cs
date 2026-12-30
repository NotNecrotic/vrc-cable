using NAudio.CoreAudioApi;

namespace VrcCable.Devices;

internal sealed record MicInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Finds VB-Cable and the user's microphones.</summary>
internal static class DeviceCatalog
{
    // Only matches the free VB-Cable, not the paid CABLE-A and CABLE-B.
    private const string CableInputName = "CABLE Input";
    private const string CableOutputName = "CABLE Output";

    public const string VbCableDownloadUrl = "https://vb-audio.com/Cable/";

    public static MMDevice? FindCableInput() => FindByPrefix(DataFlow.Render, CableInputName);

    public static MMDevice? FindCableOutput() => FindByPrefix(DataFlow.Capture, CableOutputName);

    public static bool IsCableInstalled() => FindCableInput() != null && FindCableOutput() != null;

    public static IReadOnlyList<MicInfo> ListMicrophones()
    {
        using var e = new MMDeviceEnumerator();
        return e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Where(d => !IsVirtualCable(d))
            .Select(d => new MicInfo(d.ID, d.FriendlyName))
            .OrderBy(m => m.Name)
            .ToList();
    }

    /// <summary>The default mic, or null if it is the cable.</summary>
    public static string? GetDefaultMicId()
    {
        using var e = new MMDeviceEnumerator();
        if (!e.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications, out var d) &&
            !e.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out d))
            return null;
        return IsVirtualCable(d) ? null : d.ID;
    }

    public static string? GetDefaultId(DataFlow flow, Role role)
    {
        using var e = new MMDeviceEnumerator();
        return e.TryGetDefaultAudioEndpoint(flow, role, out var d) ? d.ID : null;
    }

    public static MMDevice? GetActiveDevice(string id)
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            var d = e.GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsVirtualCable(MMDevice d) =>
        d.FriendlyName.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase) &&
        d.FriendlyName.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase);

    private static MMDevice? FindByPrefix(DataFlow flow, string prefix)
    {
        using var e = new MMDeviceEnumerator();
        return e.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .FirstOrDefault(d => d.FriendlyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
