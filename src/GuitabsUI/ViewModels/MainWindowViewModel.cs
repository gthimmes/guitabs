#nullable enable
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitabsUI.Services;
using Microsoft.Win32;

namespace GuitabsUI.ViewModels;

public partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IAudioRecordingService _recordingService;
    private readonly ITranscriptionService _transcriptionService;
    private CancellationTokenSource? _transcriptionCts;

    [ObservableProperty]
    private ObservableCollection<AudioDevice> _audioDevices = new();

    [ObservableProperty]
    private AudioDevice? _selectedDevice;

    [ObservableProperty]
    private bool _isRecording;

    [ObservableProperty]
    private bool _isTranscribing;

    [ObservableProperty]
    private string _recordingDuration = "00:00";

    [ObservableProperty]
    private float _audioLevel;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private string _tabOutput = "";

    [ObservableProperty]
    private string _alphaTexOutput = "";

    [ObservableProperty]
    private bool _hasTabOutput;

    [ObservableProperty]
    private bool _useGraphicalView = true;

    [ObservableProperty]
    private string _transcriptionInfo = "";

    [ObservableProperty]
    private bool _useBasicPitch = true;

    [ObservableProperty]
    private bool _isBasicPitchAvailable;

    [ObservableProperty]
    private string _pythonPath = "";

    [ObservableProperty]
    private bool _polyphonicMode = true;

    [ObservableProperty]
    private bool _quantizeRhythm = true;

    [ObservableProperty]
    private string _timeSignature = "4/4";

    private string? _lastRecordingPath;

    public MainWindowViewModel() : this(new AudioRecordingService(), new TranscriptionService())
    {
    }

    public MainWindowViewModel(IAudioRecordingService recordingService, ITranscriptionService transcriptionService)
    {
        _recordingService = recordingService;
        _transcriptionService = transcriptionService;

        _recordingService.RecordingStateChanged += OnRecordingStateChanged;
        _recordingService.DurationChanged += OnDurationChanged;
        _recordingService.AudioLevelChanged += OnAudioLevelChanged;

        LoadAudioDevices();
        _ = CheckBasicPitchAvailabilityAsync();
    }

    private void LoadAudioDevices()
    {
        AudioDevices.Clear();
        var devices = _recordingService.GetInputDevices();

        foreach (var device in devices)
        {
            AudioDevices.Add(device);
        }

        if (AudioDevices.Count > 0)
        {
            SelectedDevice = AudioDevices[0];
        }
    }

    partial void OnSelectedDeviceChanged(AudioDevice? value)
    {
        if (value != null)
        {
            _recordingService.SelectedDeviceIndex = value.DeviceIndex;
        }
    }

    private async Task CheckBasicPitchAvailabilityAsync()
    {
        try
        {
            string? pythonPath = string.IsNullOrWhiteSpace(PythonPath) ? null : PythonPath;
            IsBasicPitchAvailable = await _transcriptionService.IsBasicPitchAvailableAsync(pythonPath);

            if (!IsBasicPitchAvailable)
            {
                StatusMessage = "Basic Pitch not available - using built-in detector";
            }
        }
        catch
        {
            IsBasicPitchAvailable = false;
        }
    }

    partial void OnPythonPathChanged(string value)
    {
        _ = CheckBasicPitchAvailabilityAsync();
    }

    [RelayCommand(CanExecute = nameof(CanToggleRecording))]
    private async Task ToggleRecordingAsync()
    {
        if (IsRecording)
        {
            await StopRecordingAsync();
        }
        else
        {
            StartRecording();
        }
    }

    private bool CanToggleRecording() => !IsTranscribing && AudioDevices.Count > 0;

    private void StartRecording()
    {
        try
        {
            TabOutput = "";
            HasTabOutput = false;
            TranscriptionInfo = "";
            _lastRecordingPath = null;

            _recordingService.StartRecording();
            StatusMessage = "Recording...";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to start recording: {ex.Message}";
        }
    }

    private async Task StopRecordingAsync()
    {
        try
        {
            StatusMessage = "Stopping recording...";
            _lastRecordingPath = await _recordingService.StopRecordingAsync();

            StatusMessage = "Recording saved. Transcribing...";
            await TranscribeAsync(_lastRecordingPath);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to stop recording: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenFile))]
    private async Task OpenFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open Audio File",
            Filter = "Audio Files|*.wav;*.mp3;*.m4a;*.flac;*.ogg|All Files|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog() == true)
        {
            _lastRecordingPath = dialog.FileName;
            await TranscribeAsync(dialog.FileName);
        }
    }

    private bool CanOpenFile() => !IsRecording && !IsTranscribing;

    private async Task TranscribeAsync(string audioFilePath)
    {
        if (IsTranscribing) return;

        IsTranscribing = true;
        _transcriptionCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<string>(msg => StatusMessage = msg);

            var options = new TranscriptionOptions
            {
                UseBasicPitch = UseBasicPitch && IsBasicPitchAvailable,
                PythonPath = string.IsNullOrWhiteSpace(PythonPath) ? null : PythonPath,
                Polyphonic = PolyphonicMode,
                Quantize = QuantizeRhythm,
                TimeSignature = TimeSignature,
                OutputFormat = "tab"
            };

            var result = await _transcriptionService.TranscribeAsync(
                audioFilePath, options, progress, _transcriptionCts.Token);

            if (result.Success)
            {
                TabOutput = result.TabOutput;
                AlphaTexOutput = result.AlphaTexOutput;
                HasTabOutput = true;
                TranscriptionInfo = $"Notes: {result.NoteCount} | Chords: {result.ChordCount} | " +
                                   $"Duration: {result.DurationSeconds:F1}s | " +
                                   $"Tuning: {result.DetectedTuning.Name}" +
                                   (result.TempoDetected.HasValue ? $" | Tempo: {result.TempoDetected:F0} BPM" : "");
                StatusMessage = "Transcription complete!";
            }
            else
            {
                StatusMessage = $"Transcription failed: {result.ErrorMessage}";
                TabOutput = "";
                AlphaTexOutput = "";
                HasTabOutput = false;
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Transcription cancelled";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Transcription error: {ex.Message}";
        }
        finally
        {
            IsTranscribing = false;
            _transcriptionCts?.Dispose();
            _transcriptionCts = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelTranscription))]
    private void CancelTranscription()
    {
        _transcriptionCts?.Cancel();
    }

    private bool CanCancelTranscription() => IsTranscribing;

    [RelayCommand(CanExecute = nameof(CanSaveTab))]
    private void SaveTab()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save Tablature",
            Filter = "Text File|*.txt|All Files|*.*",
            FilterIndex = 1,
            FileName = "guitar_tab.txt"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                File.WriteAllText(dialog.FileName, TabOutput);
                StatusMessage = $"Saved to {Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Failed to save: {ex.Message}";
            }
        }
    }

    private bool CanSaveTab() => HasTabOutput && !string.IsNullOrWhiteSpace(TabOutput);

    [RelayCommand]
    private void RefreshDevices()
    {
        LoadAudioDevices();
        StatusMessage = $"Found {AudioDevices.Count} audio device(s)";
    }

    [RelayCommand]
    private void BrowsePythonPath()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Python Executable",
            Filter = "Python|python.exe;python3.exe|All Files|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog() == true)
        {
            PythonPath = dialog.FileName;
        }
    }

    private void OnRecordingStateChanged(object? sender, bool isRecording)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            IsRecording = isRecording;
            ToggleRecordingCommand.NotifyCanExecuteChanged();
            OpenFileCommand.NotifyCanExecuteChanged();
        });
    }

    private void OnDurationChanged(object? sender, TimeSpan duration)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            RecordingDuration = duration.ToString(@"mm\:ss");
        });
    }

    private void OnAudioLevelChanged(object? sender, float level)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            AudioLevel = level;
        });
    }

    public void Dispose()
    {
        _recordingService.RecordingStateChanged -= OnRecordingStateChanged;
        _recordingService.DurationChanged -= OnDurationChanged;
        _recordingService.AudioLevelChanged -= OnAudioLevelChanged;

        _transcriptionCts?.Cancel();
        _transcriptionCts?.Dispose();
        _recordingService.Dispose();
    }
}
