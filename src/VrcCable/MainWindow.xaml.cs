using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using VrcCable.Audio;
using VrcCable.Devices;

namespace VrcCable;

public partial class MainWindow : Window
{
    private static readonly MicInfo DefaultMicOption = new("", "System default");

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly AudioEngine _engine = new();
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _vrChatTimer;
    private bool _vrChatOpen = IsVrChatOpen();
    private bool _busy;
    private bool _closingAfterStop;
    private bool _populatingApps;
    private string? _error;
    private string? _errorDetails;

    public MainWindow()
    {
        InitializeComponent();

        MusicBar.Value = _settings.MusicVolume;
        MicBar.Value = _settings.MicVolume;
        ApplyVolumes();
        // Listen only after both volumes are loaded, or the first would overwrite the second.
        MusicBar.Changed += Volume_Changed;
        MicBar.Changed += Volume_Changed;
        PopulateMics();
        PopulateApps();

        _engine.StatusChanged += (_, _) => Dispatcher.BeginInvoke(RefreshStatus);

        _meterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _meterTimer.Tick += (_, _) => UpdateMeters();
        _meterTimer.Start();

        _vrChatTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _vrChatTimer.Tick += (_, _) => VrChatTick();
        _vrChatTimer.Start();

        RefreshSetup();
        RefreshStatus();
    }

    // On and off

    private async void Power_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_engine.IsRunning) await TurnOffAsync();
        else await TurnOnAsync();
    }

    private async Task TurnOnAsync()
    {
        _busy = true;
        PowerButton.IsEnabled = false;
        ShowError(null);
        try
        {
            var cableIn = DeviceCatalog.FindCableInput();
            var cableOut = DeviceCatalog.FindCableOutput();
            if (cableIn == null || cableOut == null)
            {
                RefreshSetup();
                return;
            }

            // Find the real mic before the Windows default changes.
            var mic = ResolveMic();
            if (mic == null)
            {
                ShowError("No microphone found.");
                return;
            }

            await _engine.StartAsync(mic, cableIn, _settings.SourceApp);

            try
            {
                DefaultMicSwitcher.SwitchTo(cableOut.ID);
            }
            catch (Exception ex)
            {
                await _engine.StopAsync();
                ShowError("Couldn't switch your mic. Try again.", ex);
                return;
            }
        }
        catch (Exception ex)
        {
            ShowError("Couldn't start. Try another microphone.", ex);
        }
        finally
        {
            _busy = false;
            PowerButton.IsEnabled = true;
            RefreshStatus();
        }
    }

    private async Task TurnOffAsync()
    {
        _busy = true;
        PowerButton.IsEnabled = false;
        ShowError(null);
        try
        {
            // Restore the mic first in case stopping the audio fails.
            try { DefaultMicSwitcher.RestoreIfPending(); }
            catch (Exception ex) { ShowError("Couldn't restore your mic.", ex); }

            await _engine.StopAsync();
        }
        finally
        {
            _busy = false;
            PowerButton.IsEnabled = true;
            RefreshStatus();
        }
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_engine.IsRunning && !_closingAfterStop)
        {
            e.Cancel = true;
            _closingAfterStop = true;
            await TurnOffAsync();
            Close();
            return;
        }
        _settings.Save();
        base.OnClosing(e);
    }

    /// <summary>Updates the status when VRChat opens or closes.</summary>
    private void VrChatTick()
    {
        bool open = IsVrChatOpen();
        if (open == _vrChatOpen) return;
        _vrChatOpen = open;
        RefreshStatus();
    }

    private static bool IsVrChatOpen()
    {
        var procs = Process.GetProcessesByName("VRChat");
        foreach (var p in procs) p.Dispose();
        return procs.Length > 0;
    }

    // Microphone

    private MMDevice? ResolveMic()
    {
        string? id = string.IsNullOrEmpty(_settings.MicDeviceId)
            ? DeviceCatalog.GetDefaultMicId()
            : _settings.MicDeviceId;

        var device = id != null ? DeviceCatalog.GetActiveDevice(id) : null;
        if (device != null) return device;

        var any = DeviceCatalog.ListMicrophones().FirstOrDefault();
        return any != null ? DeviceCatalog.GetActiveDevice(any.Id) : null;
    }

    private void PopulateMics()
    {
        var items = new List<MicInfo> { DefaultMicOption };
        items.AddRange(DeviceCatalog.ListMicrophones());
        MicCombo.ItemsSource = items;
        MicCombo.SelectedItem =
            items.FirstOrDefault(m => m.Id == (_settings.MicDeviceId ?? "")) ?? DefaultMicOption;
    }

    private async void MicCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MicCombo.SelectedItem is not MicInfo mic) return;
        string? newId = mic.Id == "" ? null : mic.Id;
        if (newId == _settings.MicDeviceId) return;

        _settings.MicDeviceId = newId;
        _settings.Save();
        ShowError(null);
        RefreshStatus();

        // Restart the audio with the new mic.
        if (!_engine.IsRunning || _busy) return;
        _busy = true;
        PowerButton.IsEnabled = false;
        try
        {
            var cableIn = DeviceCatalog.FindCableInput();
            var newMic = ResolveMic();
            await _engine.StopAsync();
            if (cableIn != null && newMic != null) await _engine.StartAsync(newMic, cableIn, _settings.SourceApp);
            else ShowError("That microphone isn't available.");
        }
        catch (Exception ex)
        {
            ShowError("Couldn't use that microphone.", ex);
        }
        finally
        {
            _busy = false;
            PowerButton.IsEnabled = true;
            RefreshStatus();
        }
    }

    // Music app

    /// <summary>Lists apps playing audio, plus the saved choice.</summary>
    private void PopulateApps()
    {
        var apps = AppLocator.ListAudioApps().ToList();
        var current = apps.FirstOrDefault(a => a.ProcessName.Equals(_settings.SourceApp, StringComparison.OrdinalIgnoreCase));
        if (current == null)
        {
            current = AppLocator.Describe(_settings.SourceApp);
            apps.Insert(0, current);
        }

        _populatingApps = true;
        AppCombo.ItemsSource = apps;
        AppCombo.SelectedItem = current;
        _populatingApps = false;
    }

    private void AppCombo_DropDownOpened(object? sender, EventArgs e) => PopulateApps();

    private async void AppCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_populatingApps || AppCombo.SelectedItem is not AudioApp app) return;
        if (app.ProcessName.Equals(_settings.SourceApp, StringComparison.OrdinalIgnoreCase)) return;

        _settings.SourceApp = app.ProcessName;
        _settings.Save();
        RefreshStatus();
        await _engine.SetSourceAppAsync(app.ProcessName);
    }

    // Setup

    private void RefreshSetup()
    {
        bool installed = DeviceCatalog.IsCableInstalled();
        SetupPanel.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        MainPanel.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DownloadCable_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(DeviceCatalog.VbCableDownloadUrl) { UseShellExecute = true });

    private void CheckAgain_Click(object sender, RoutedEventArgs e)
    {
        RefreshSetup();
        PopulateMics();
    }

    // Volume and level bars

    private void Volume_Changed(object? sender, EventArgs e)
    {
        _settings.MusicVolume = MusicBar.Value;
        _settings.MicVolume = MicBar.Value;
        ApplyVolumes();
        RefreshStatus();
    }

    private void ApplyVolumes()
    {
        var mix = _engine.Mix;
        mix.MusicVolume = (float)MusicBar.Value;
        mix.MicVolume = (float)MicBar.Value;
        mix.MusicMuted = MusicBar.IsMuted;
        mix.MicMuted = MicBar.IsMuted;
    }

    private void UpdateMeters()
    {
        bool on = _engine.IsRunning;
        MusicBar.Level = on ? _engine.Music.Peak * _engine.Mix.MusicGain : 0;
        MicBar.Level = on ? _engine.Mic.Peak * _engine.Mix.MicGain : 0;
    }

    // Status

    private void RefreshStatus()
    {
        if (_engine.IsRunning && _engine.Error != null) ShowError("Audio stopped. Turn it off and on again.", details: _engine.Error);
        ShowStatus(_engine.IsRunning, _engine.Source, _vrChatOpen);
    }

    private void ShowStatus(bool on, SourceState source, bool vrChatOpen)
    {
        PowerButton.Tag = PowerButton.Content = on ? "On" : "Off";

        string app = (AppCombo.SelectedItem as AudioApp)?.DisplayName ?? _settings.SourceApp;
        var (text, color) = _error != null
            ? (_error, "Bad")
            : StatusLine(on, source, vrChatOpen, app);
        StatusText.Text = text;
        StatusText.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Foreground = (Brush)FindResource(color);
        StatusText.ToolTip = _error != null ? _errorDetails : null;

        MicTip.Visibility = on && vrChatOpen && !_settings.MicTipDone ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Describes a problem, or is empty if there is none.</summary>
    private static (string Text, string Color) StatusLine(
        bool on, SourceState source, bool vrChatOpen, string app)
    {
        if (!on) return ("", "Text");
        if (source == SourceState.NotOpen) return ($"{app} isn't open", "Warn");
        if (source == SourceState.Failed) return ($"Can't get sound from {app}. Try restarting it.", "Bad");
        if (!vrChatOpen) return ("VRChat isn't open", "Warn");
        return ("", "Text");
    }

    private void ShowError(string? message, Exception? ex = null, string? details = null)
    {
        _error = message;
        _errorDetails = ex?.Message ?? details;
    }

    private void GotIt_Click(object sender, RoutedEventArgs e)
    {
        _settings.MicTipDone = true;
        _settings.Save();
        RefreshStatus();
    }

    // Title bar

    private void Minimise_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
