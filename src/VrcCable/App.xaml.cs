using System.Windows;
using VrcCable.Devices;

namespace VrcCable;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Only allow one copy, since two would fight over the default mic.
        _singleInstance = new Mutex(true, @"Local\VrcCable.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("VRC Cable is already running.", "VRC Cable");
            Shutdown();
            return;
        }

        // Restore the user's mic if the app crashed while it was on.
        TryRestoreMic();

        AppDomain.CurrentDomain.UnhandledException += (_, _) => TryRestoreMic();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryRestoreMic();
        SessionEnding += (_, _) => TryRestoreMic();

        base.OnStartup(e);
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        TryRestoreMic();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static void TryRestoreMic()
    {
        try { DefaultMicSwitcher.RestoreIfPending(); } catch { /* Nothing more we can do */ }
    }
}
