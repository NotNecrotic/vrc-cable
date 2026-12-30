using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace VrcCable.Audio;

/// <summary>An app that can be used as the music source.</summary>
internal sealed record AudioApp(string ProcessName, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>Finds apps that are playing audio.</summary>
internal static class AppLocator
{
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "VrcCable", "audiodg", "System", "Idle",
    };

    /// <summary>Lists apps with audio open on any output device except the cable.</summary>
    public static IReadOnlyList<AudioApp> ListAudioApps()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var apps = new List<AudioApp>();

        using var e = new MMDeviceEnumerator();
        foreach (var device in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            if (device.FriendlyName.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var manager = device.AudioSessionManager;
                manager.RefreshSessions();
                var sessions = manager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var session = sessions[i];
                    if (session.IsSystemSoundsSession) continue;
                    var app = DescribeProcess((int)session.GetProcessID);
                    if (app != null && seen.Add(app.ProcessName)) apps.Add(app);
                }
            }
            catch
            {
                // The device was unplugged while listing, so skip it.
            }
        }

        return apps.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Gets the display name for an app, even if it is closed.</summary>
    public static AudioApp Describe(string processName)
    {
        var procs = Process.GetProcessesByName(processName);
        try
        {
            foreach (var p in procs)
            {
                var app = DescribeProcess(p.Id);
                if (app != null) return app;
            }
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
        return new AudioApp(processName, processName);
    }

    /// <summary>
    /// Finds the app's main process. Browsers and Spotify run several processes,
    /// and capturing the main one includes the audio from all of them.
    /// </summary>
    public static int? FindRootProcessId(string processName)
    {
        var procs = Process.GetProcessesByName(processName);
        try
        {
            if (procs.Length == 0) return null;

            // The main process usually owns the window.
            var withWindow = procs.FirstOrDefault(p => Try(() => p.MainWindowHandle != IntPtr.Zero));
            if (withWindow != null) return withWindow.Id;

            // If there is no window, use the oldest process.
            return procs.OrderBy(p => Try(() => p.StartTime, DateTime.MaxValue)).First().Id;
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    public static bool IsRunning(int processId)
    {
        try
        {
            using var p = Process.GetProcessById(processId);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private static AudioApp? DescribeProcess(int pid)
    {
        if (pid <= 4 || pid == Environment.ProcessId) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            if (Excluded.Contains(p.ProcessName)) return null;
            string? description = Try(() => p.MainModule?.FileVersionInfo.FileDescription, null);
            return new AudioApp(p.ProcessName,
                string.IsNullOrWhiteSpace(description) ? p.ProcessName : description.Trim());
        }
        catch
        {
            return null; // The process has closed
        }
    }

    private static T Try<T>(Func<T> f, T fallback = default!)
    {
        try { return f(); } catch { return fallback; }
    }
}
