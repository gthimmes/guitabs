#nullable enable
using System.IO;
using NAudio.Wave;

namespace GuitabsUI.Services;

/// <summary>
/// NAudio-based implementation of audio recording service.
/// </summary>
public sealed class AudioRecordingService : IAudioRecordingService
{
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _tempFilePath;
    private readonly System.Timers.Timer _durationTimer;
    private DateTime _recordingStartTime;
    private bool _disposed;

    public int SelectedDeviceIndex { get; set; } = 0;
    public bool IsRecording { get; private set; }
    public TimeSpan RecordingDuration { get; private set; }

    public event EventHandler<bool>? RecordingStateChanged;
    public event EventHandler<TimeSpan>? DurationChanged;
    public event EventHandler<float>? AudioLevelChanged;

    public AudioRecordingService()
    {
        _durationTimer = new System.Timers.Timer(100);
        _durationTimer.Elapsed += (s, e) =>
        {
            if (IsRecording)
            {
                RecordingDuration = DateTime.Now - _recordingStartTime;
                DurationChanged?.Invoke(this, RecordingDuration);
            }
        };
    }

    public IReadOnlyList<AudioDevice> GetInputDevices()
    {
        var devices = new List<AudioDevice>();

        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            var caps = WaveInEvent.GetCapabilities(i);
            devices.Add(new AudioDevice(i, caps.ProductName));
        }

        return devices;
    }

    public void StartRecording()
    {
        if (IsRecording)
            throw new InvalidOperationException("Already recording");

        // Create temp file for recording
        _tempFilePath = Path.Combine(Path.GetTempPath(), $"guitabs_recording_{Guid.NewGuid():N}.wav");

        // Configure wave input
        _waveIn = new WaveInEvent
        {
            DeviceNumber = SelectedDeviceIndex,
            WaveFormat = new WaveFormat(44100, 16, 1) // 44.1kHz, 16-bit, mono
        };

        _writer = new WaveFileWriter(_tempFilePath, _waveIn.WaveFormat);

        _waveIn.DataAvailable += OnDataAvailable;
        _waveIn.RecordingStopped += OnRecordingStopped;

        _recordingStartTime = DateTime.Now;
        RecordingDuration = TimeSpan.Zero;

        _waveIn.StartRecording();
        _durationTimer.Start();

        IsRecording = true;
        RecordingStateChanged?.Invoke(this, true);
    }

    public async Task<string> StopRecordingAsync()
    {
        if (!IsRecording || _waveIn == null || _writer == null)
            throw new InvalidOperationException("Not recording");

        _durationTimer.Stop();
        _waveIn.StopRecording();

        // Wait a bit for buffers to flush
        await Task.Delay(100);

        CleanupRecording();

        IsRecording = false;
        RecordingStateChanged?.Invoke(this, false);

        return _tempFilePath ?? throw new InvalidOperationException("No recording file");
    }

    public void CancelRecording()
    {
        if (!IsRecording)
            return;

        _durationTimer.Stop();
        _waveIn?.StopRecording();

        CleanupRecording();

        // Delete the temp file
        if (_tempFilePath != null && File.Exists(_tempFilePath))
        {
            try { File.Delete(_tempFilePath); } catch { }
        }

        _tempFilePath = null;
        IsRecording = false;
        RecordingDuration = TimeSpan.Zero;
        RecordingStateChanged?.Invoke(this, false);
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        _writer?.Write(e.Buffer, 0, e.BytesRecorded);

        // Calculate audio level for visualization
        float maxLevel = 0;
        for (int i = 0; i < e.BytesRecorded; i += 2)
        {
            short sample = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
            float level = Math.Abs(sample / 32768f);
            if (level > maxLevel) maxLevel = level;
        }

        AudioLevelChanged?.Invoke(this, maxLevel);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
        {
            System.Diagnostics.Debug.WriteLine($"Recording error: {e.Exception.Message}");
        }
    }

    private void CleanupRecording()
    {
        if (_writer != null)
        {
            _writer.Dispose();
            _writer = null;
        }

        if (_waveIn != null)
        {
            _waveIn.DataAvailable -= OnDataAvailable;
            _waveIn.RecordingStopped -= OnRecordingStopped;
            _waveIn.Dispose();
            _waveIn = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        CancelRecording();
        _durationTimer.Dispose();
    }
}
