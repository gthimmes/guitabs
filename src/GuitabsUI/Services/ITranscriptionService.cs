#nullable enable
using TabEngine;
using Transcription;

namespace GuitabsUI.Services;

/// <summary>
/// Result of a transcription operation.
/// </summary>
public record TranscriptionResult(
    bool Success,
    string TabOutput,
    string AlphaTexOutput,
    string? ErrorMessage,
    int NoteCount,
    int ChordCount,
    double DurationSeconds,
    Tuning DetectedTuning,
    double? TempoDetected,
    IReadOnlyList<DetectedNote> Notes,
    IReadOnlyList<DetectedChord> Chords
);

/// <summary>
/// Options for transcription.
/// </summary>
public class TranscriptionOptions
{
    public bool UseBasicPitch { get; set; } = true;
    public string? PythonPath { get; set; }
    public bool Polyphonic { get; set; } = true;
    public bool Quantize { get; set; } = true;
    public string TimeSignature { get; set; } = "4/4";
    public string OutputFormat { get; set; } = "tab"; // "tab", "notes", "chords"
}

/// <summary>
/// Service for transcribing audio to guitar tablature.
/// </summary>
public interface ITranscriptionService
{
    /// <summary>
    /// Transcribes an audio file to guitar tablature.
    /// </summary>
    /// <param name="audioFilePath">Path to the audio file.</param>
    /// <param name="options">Transcription options.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transcription result.</returns>
    Task<TranscriptionResult> TranscribeAsync(
        string audioFilePath,
        TranscriptionOptions options,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if Basic Pitch is available.
    /// </summary>
    Task<bool> IsBasicPitchAvailableAsync(string? pythonPath = null);
}
