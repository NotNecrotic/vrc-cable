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
    private bool _loadingSliders;
    private bool _populatingApps;

    public MainWindow()
    {
        InitializeComponent();

        // Setting one slider would save the other before it has loaded, so ignore changes here.
        _loadingSliders = true;
        MusicSlider.Value = _settings.MusicVolume;
        MicSlider.Value = _settings.MicVolume;
        _loadingSliders = false;
        ApplyVolumes();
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

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _loadingSliders) return;
        _settings.MusicVolume = MusicSlider.Value;
        _settings.MicVolume = MicSlider.Value;
        ApplyVolumes();
    }

    private void ApplyVolumes()
    {
        var mix = _engine.Mix;
        mix.MusicVolume = (float)MusicSlider.Value;
        mix.MicVolume = (float)MicSlider.Value;
    }

    private void UpdateMeters()
    {
        bool on = _engine.IsRunning;
        var mix = _engine.Mix;
        MusicMeter.Value = on ? Math.Min(1, _engine.Music.Peak * MixSettings.SliderToGain(mix.MusicVolume)) : 0;
        MicMeter.Value = on ? Math.Min(1, _engine.Mic.Peak * MixSettings.SliderToGain(mix.MicVolume)) : 0;
    }

    // Status

    private void RefreshStatus()
    {
        bool on = _engine.IsRunning;
        PowerButton.Tag = on ? "On" : "Off";
        StateText.Text = on ? "Live" : "Off";

        string app = (AppCombo.SelectedItem as AudioApp)?.DisplayName ?? _settings.SourceApp;
        var (sourceText, sourceColor) = !on ? (app, "Idle") : _engine.Source switch
        {
            SourceState.Connected => (app, "Accent"),
            SourceState.NotOpen => ($"Open {app}", "Warn"),
            SourceState.Failed => ($"{app} error", "Bad"),
            _ => (app, "Idle"),
        };
        SourceText.Text = sourceText;
        SourceDot.Fill = (Brush)FindResource(sourceColor);

        VrChatDot.Fill = (Brush)FindResource(on && _vrChatOpen ? "Accent" : "Idle");

        if (_engine.Error != null) ShowError("Audio stopped. Turn it off and on again.", details: _engine.Error);
    }

    private void ShowError(string? message, Exception? ex = null, string? details = null)
    {
        ErrorText.Text = message ?? "";
        ErrorText.ToolTip = ex?.Message ?? details;
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
