#nullable enable
namespace GuitabsUI.Services;

/// <summary>
/// Represents an audio input device.
/// </summary>
public record AudioDevice(int DeviceIndex, string Name);

/// <summary>
/// Service for recording audio from microphone.
/// </summary>
public interface IAudioRecordingService : IDisposable
{
    /// <summary>
    /// Gets available audio input devices.
    /// </summary>
    IReadOnlyList<AudioDevice> GetInputDevices();

    /// <summary>
    /// Gets or sets the selected input device index.
    /// </summary>
    int SelectedDeviceIndex { get; set; }

    /// <summary>
    /// Gets whether recording is currently in progress.
    /// </summary>
    bool IsRecording { get; }

    /// <summary>
    /// Gets the current recording duration.
    /// </summary>
    TimeSpan RecordingDuration { get; }

    /// <summary>
    /// Starts recording audio.
    /// </summary>
    void StartRecording();

    /// <summary>
    /// Stops recording and returns the recorded audio file path.
    /// </summary>
    /// <returns>Path to the recorded WAV file.</returns>
    Task<string> StopRecordingAsync();

    /// <summary>
    /// Cancels the current recording without saving.
    /// </summary>
    void CancelRecording();

    /// <summary>
    /// Event raised when recording state changes.
    /// </summary>
    event EventHandler<bool>? RecordingStateChanged;

    /// <summary>
    /// Event raised when recording duration updates.
    /// </summary>
    event EventHandler<TimeSpan>? DurationChanged;

    /// <summary>
    /// Event raised when audio level changes (for visualization).
    /// </summary>
    event EventHandler<float>? AudioLevelChanged;
}
