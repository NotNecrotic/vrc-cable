using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace VrcCable.Audio;

internal enum SourceState { Off, NotOpen, Connected, Failed }

internal sealed class AudioEngine : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WasapiRecorder? _micRecorder;
    private WasapiRecorder? _musicRecorder;
    private WasapiPlayer? _output;
    private Timer? _watchdog;
    private int? _sourcePid;
    private string _sourceApp = "Spotify";
    private volatile bool _musicFailed;

    public InputChannel Music { get; } = new();
    public InputChannel Mic { get; } = new();
    public MixSettings Mix { get; } = new();

    public bool IsRunning { get; private set; }
    public SourceState Source { get; private set; } = SourceState.Off;
    public string SourceApp => _sourceApp;
    public string? Error { get; private set; }

    /// <summary>Raised when the status changes. Can come from any thread.</summary>
    public event EventHandler? StatusChanged;

    public async Task StartAsync(MMDevice micDevice, MMDevice cableInput, string sourceApp)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsRunning) return;
            _sourceApp = sourceApp;
            Error = null;

            // Send the mixed audio to the cable.
            WaveFormat mix;
            using (var client = cableInput.CreateAudioClient()) mix = client.MixFormat;
            var mixer = new Mixer(Music, Mic, Mix, mix.SampleRate, mix.Channels);
            _output = new WasapiPlayerBuilder()
                .WithDevice(cableInput)
                .WithSharedMode()
                .WithEventSync()
                .WithLatency(30)
                .Build();
            _output.PlaybackStopped += (_, e) =>
            {
                if (e.Exception != null) SetError($"Output stopped: {e.Exception.Message}");
            };
            _output.Init(new SampleToWaveProvider(mixer));

            // Never open the "default" mic here. The default becomes the cable while the
            // app is on, so the app would record its own output.
            _micRecorder = new WasapiRecorderBuilder()
                .WithDevice(micDevice)
                .WithSharedMode()
                .WithEventSync()
                .WithBufferLength(20)
                .Build();
            AttachChannel(_micRecorder, Mic, onStopped: ex =>
            {
                if (ex != null) SetError($"Microphone stopped: {ex.Message}");
            });

            _micRecorder.StartRecording();
            _output.Play();
            IsRunning = true;

            await AttachSourceCoreAsync().ConfigureAwait(false);
            _watchdog = new Timer(_ => _ = WatchdogTickAsync(), null, 2000, 2000);
        }
        catch
        {
            await StopCoreAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            _gate.Release();
            RaiseStatus();
        }
    }

    /// <summary>Changes the music app, even while running.</summary>
    public async Task SetSourceAppAsync(string processName)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _sourceApp = processName;
            if (IsRunning) await AttachSourceCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            RaiseStatus();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { await StopCoreAsync().ConfigureAwait(false); }
        finally
        {
            _gate.Release();
            RaiseStatus();
        }
    }

    private async Task StopCoreAsync()
    {
        IsRunning = false;
        if (_watchdog != null) await _watchdog.DisposeAsync().ConfigureAwait(false);
        _watchdog = null;

        DetachSource();
        SafeDispose(_micRecorder);
        _micRecorder = null;
        SafeDispose(_output);
        _output = null;

        Mic.Clear();
        Music.Clear();
        Source = SourceState.Off;
    }

    private async Task WatchdogTickAsync()
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return; // Already starting or stopping
        try
        {
            if (!IsRunning) return;
            bool lost = _sourcePid is int pid && !AppLocator.IsRunning(pid);
            if (_sourcePid == null || lost || _musicFailed)
            {
                await AttachSourceCoreAsync().ConfigureAwait(false);
                RaiseStatus();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task AttachSourceCoreAsync()
    {
        DetachSource();

        int? pid = AppLocator.FindRootProcessId(_sourceApp);
        if (pid == null)
        {
            Source = SourceState.NotOpen;
            return;
        }

        // App capture has no format of its own, so try float first and then 16-bit.
        WaveFormat[] formats =
        [
            WaveFormat.CreateIeeeFloatWaveFormat(48000, 2),
            new WaveFormat(48000, 16, 2),
        ];

        Exception? last = null;
        foreach (var format in formats)
        {
            try
            {
                var recorder = await new WasapiRecorderBuilder()
                    .WithProcessLoopback((uint)pid.Value, ProcessLoopbackMode.IncludeTargetProcessTree)
                    .WithFormat(format)
                    .WithBufferLength(20)
                    .BuildAsync().ConfigureAwait(false);

                AttachChannel(recorder, Music, onStopped: ex =>
                {
                    if (ex != null) _musicFailed = true; // The watchdog will reconnect
                });
                recorder.StartRecording();

                _musicRecorder = recorder;
                _sourcePid = pid;
                Source = SourceState.Connected;
                return;
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }

        Source = SourceState.Failed;
        System.Diagnostics.Debug.WriteLine($"Capture of {_sourceApp} failed: {last}");
    }

    private void DetachSource()
    {
        SafeDispose(_musicRecorder);
        _musicRecorder = null;
        _sourcePid = null;
        _musicFailed = false;
        Music.Clear();
    }

    private static void AttachChannel(WasapiRecorder recorder, InputChannel channel, Action<Exception?> onStopped)
    {
        WaveFormat? configured = null;
        recorder.DataAvailable += (buffer, flags, _, _) =>
        {
            var format = recorder.WaveFormat;
            if (!ReferenceEquals(format, configured))
            {
                channel.Configure(format.SampleRate);
                configured = format;
            }
            channel.Write(buffer, format, flags);
        };
        recorder.RecordingStopped += (_, e) => onStopped(e.Exception);
    }

    private void SetError(string message)
    {
        Error = message;
        RaiseStatus();
    }

    private void RaiseStatus() => StatusChanged?.Invoke(this, EventArgs.Empty);

    private static void SafeDispose(IDisposable? d)
    {
        try { d?.Dispose(); } catch { /* The device may already be gone */ }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}
