using System.Windows;
using VrcCable.Devices;

namespace VrcCable;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _isFirst;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Only allow one copy, since two would fight over the default mic.
        _singleInstance = new Mutex(true, @"Local\VrcCable.SingleInstance", out _isFirst);
        if (!_isFirst)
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
        // A second copy must leave the mic alone, since the first one is still using it.
        if (_isFirst) TryRestoreMic();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static void TryRestoreMic()
    {
        try { DefaultMicSwitcher.RestoreIfPending(); } catch { /* Nothing more we can do */ }
    }
}
