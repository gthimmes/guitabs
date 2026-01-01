#nullable enable
using System.Diagnostics;
using TabEngine;
using TabEngine.Mapping;

namespace Transcription.BasicPitch;

/// <summary>
/// Configuration options for Basic Pitch transcription.
/// </summary>
public sealed class BasicPitchOptions
{
    /// <summary>
    /// Minimum confidence threshold for note detection (0-1).
    /// Default: 0.5
    /// </summary>
    public float OnsetThreshold { get; init; } = 0.5f;

    /// <summary>
    /// Minimum confidence for a frame to be considered a note.
    /// Default: 0.3
    /// </summary>
    public float FrameThreshold { get; init; } = 0.3f;

    /// <summary>
    /// Minimum note duration in milliseconds.
    /// Default: 58ms (matches Basic Pitch default)
    /// </summary>
    public int MinimumNoteLengthMs { get; init; } = 58;

    /// <summary>
    /// Minimum frequency in Hz.
    /// Default: 32 Hz (C1, covers bass guitar too)
    /// </summary>
    public float MinimumFrequencyHz { get; init; } = 32f;

    /// <summary>
    /// Maximum frequency in Hz.
    /// Default: 2000 Hz (covers guitar range)
    /// </summary>
    public float MaximumFrequencyHz { get; init; } = 2000f;

    /// <summary>
    /// Whether to include pitch bend information in output.
    /// </summary>
    public bool IncludePitchBends { get; init; } = false;

    /// <summary>
    /// Whether to combine overlapping notes into chords.
    /// </summary>
    public bool CombineNotesIntoChords { get; init; } = true;

    /// <summary>
    /// Time window (seconds) to group simultaneous notes as a chord.
    /// Default: 0.05s (50ms)
    /// </summary>
    public double ChordTimeWindowSeconds { get; init; } = 0.05;
}

/// <summary>
/// Result of a Basic Pitch transcription.
/// </summary>
public sealed class BasicPitchResult
{
    public required IReadOnlyList<DetectedNote> Notes { get; init; }
    public required IReadOnlyList<DetectedChord> Chords { get; init; }
    public required string MidiFilePath { get; init; }
    public required double DurationSeconds { get; init; }
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Transcribes guitar audio to notes using Spotify's Basic Pitch ML model.
/// Requires Python with basic-pitch package installed.
/// Install with: pip install basic-pitch
/// </summary>
public sealed class BasicPitchTranscriber
{
    private readonly string _pythonPath;
    private readonly BasicPitchOptions _options;

    /// <summary>
    /// Creates a new Basic Pitch transcriber.
    /// </summary>
    /// <param name="pythonPath">Path to Python executable. Defaults to "python".</param>
    /// <param name="options">Transcription options.</param>
    public BasicPitchTranscriber(string? pythonPath = null, BasicPitchOptions? options = null)
    {
        _pythonPath = pythonPath ?? "python";
        _options = options ?? new BasicPitchOptions();
    }

    /// <summary>
    /// Checks if Basic Pitch is available.
    /// </summary>
    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _pythonPath,
                    Arguments = "-c \"import basic_pitch; print('ok')\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();

            return process.ExitCode == 0 && output.Trim() == "ok";
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Transcribes an audio file to notes and chords.
    /// </summary>
    /// <param name="audioFilePath">Path to the audio file (WAV, MP3, etc.)</param>
    /// <param name="tuning">Guitar tuning for fret mapping.</param>
    /// <param name="capo">Capo position (0 = no capo).</param>
    /// <param name="maxFret">Maximum fret to use for mapping.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<BasicPitchResult> TranscribeAsync(
        string audioFilePath,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(audioFilePath))
            throw new FileNotFoundException($"Audio file not found: {audioFilePath}");

        // Create temp directory for output
        var tempDir = Path.Combine(Path.GetTempPath(), $"basicpitch_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Run Basic Pitch CLI
            var midiPath = await RunBasicPitchAsync(audioFilePath, tempDir, cancellationToken);

            if (midiPath == null || !File.Exists(midiPath))
            {
                return new BasicPitchResult
                {
                    Notes = Array.Empty<DetectedNote>(),
                    Chords = Array.Empty<DetectedChord>(),
                    MidiFilePath = "",
                    DurationSeconds = 0,
                    Success = false,
                    ErrorMessage = "Basic Pitch failed to produce output"
                };
            }

            // Parse MIDI file
            var midiNotes = MidiParser.Parse(midiPath);

            // Convert to DetectedNote with fret mapping
            var notes = MapNotesToFrets(midiNotes, tuning, capo, maxFret);

            // Group into chords if enabled
            var chords = _options.CombineNotesIntoChords
                ? GroupNotesIntoChords(notes)
                : Array.Empty<DetectedChord>();

            double duration = notes.Count > 0
                ? notes.Max(n => n.StartTimeSeconds + n.DurationSeconds)
                : 0;

            return new BasicPitchResult
            {
                Notes = notes,
                Chords = chords,
                MidiFilePath = midiPath,
                DurationSeconds = duration,
                Success = true
            };
        }
        catch (Exception ex)
        {
            return new BasicPitchResult
            {
                Notes = Array.Empty<DetectedNote>(),
                Chords = Array.Empty<DetectedChord>(),
                MidiFilePath = "",
                DurationSeconds = 0,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    private async Task<string?> RunBasicPitchAsync(
        string audioFilePath,
        string outputDir,
        CancellationToken cancellationToken)
    {
        // Use Python API directly via temp script (avoids CLI emoji encoding issues on Windows)
        var midiOutputPath = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(audioFilePath) + "_basic_pitch.mid");
        var scriptPath = Path.Combine(outputDir, "run_basic_pitch.py");

        // Escape backslashes for Python string
        var audioPythonPath = audioFilePath.Replace("\\", "/");
        var midiPythonPath = midiOutputPath.Replace("\\", "/");

        var pythonScript = $@"
import sys
import warnings
warnings.filterwarnings('ignore')

from basic_pitch.inference import predict
from basic_pitch import ICASSP_2022_MODEL_PATH

try:
    model_output, midi_data, note_events = predict(
        '{audioPythonPath}',
        model_or_model_path=ICASSP_2022_MODEL_PATH,
        onset_threshold={_options.OnsetThreshold.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},
        frame_threshold={_options.FrameThreshold.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},
        minimum_note_length={_options.MinimumNoteLengthMs},
        minimum_frequency={_options.MinimumFrequencyHz.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)},
        maximum_frequency={_options.MaximumFrequencyHz.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)},
        melodia_trick={(_options.IncludePitchBends ? "False" : "True")}
    )
    midi_data.write('{midiPythonPath}')
    print('SUCCESS:', len(note_events), 'notes')
except Exception as e:
    print('ERROR:', str(e), file=sys.stderr)
    sys.exit(1)
";

        await File.WriteAllTextAsync(scriptPath, pythonScript, cancellationToken);

        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = _pythonPath,
                Arguments = $"\"{scriptPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();

        // Read output asynchronously
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync(cancellationToken);

        var output = await outputTask;
        var error = await errorTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Basic Pitch failed: {error}");
        }

        return File.Exists(midiOutputPath) ? midiOutputPath : null;
    }

    private List<DetectedNote> MapNotesToFrets(
        IReadOnlyList<MidiNoteEvent> midiNotes,
        Tuning tuning,
        int capo,
        int maxFret)
    {
        var notes = new List<DetectedNote>();

        foreach (var midiNote in midiNotes)
        {
            // Map MIDI note to string/fret
            var mapping = NoteMapper.TryMapPitch(
                midiNote.MidiNote, capo, maxFret, tuning.OpenStringMidi);

            if (mapping == null)
                continue;

            // Convert velocity to confidence (0-127 -> 0-1)
            float confidence = midiNote.Velocity / 127f;

            var note = new DetectedNote(
                StartTimeSeconds: midiNote.StartTimeSeconds,
                DurationSeconds: midiNote.DurationSeconds,
                MidiNote: midiNote.MidiNote,
                Confidence: confidence,
                StringIndex: mapping.Value.stringIndex,
                Fret: mapping.Value.fret
            );

            notes.Add(note);
        }

        return notes;
    }

    private IReadOnlyList<DetectedChord> GroupNotesIntoChords(IReadOnlyList<DetectedNote> notes)
    {
        if (notes.Count == 0)
            return Array.Empty<DetectedChord>();

        var chords = new List<DetectedChord>();
        var sortedNotes = notes.OrderBy(n => n.StartTimeSeconds).ToList();

        var currentChordNotes = new List<DetectedNote> { sortedNotes[0] };
        double chordStartTime = sortedNotes[0].StartTimeSeconds;

        for (int i = 1; i < sortedNotes.Count; i++)
        {
            var note = sortedNotes[i];

            // Check if this note starts within the chord time window
            if (note.StartTimeSeconds - chordStartTime <= _options.ChordTimeWindowSeconds)
            {
                currentChordNotes.Add(note);
            }
            else
            {
                // Finalize current chord
                if (currentChordNotes.Count > 0)
                {
                    chords.Add(CreateChord(currentChordNotes));
                }

                // Start new chord
                currentChordNotes = new List<DetectedNote> { note };
                chordStartTime = note.StartTimeSeconds;
            }
        }

        // Add final chord
        if (currentChordNotes.Count > 0)
        {
            chords.Add(CreateChord(currentChordNotes));
        }

        return chords;
    }

    private static DetectedChord CreateChord(List<DetectedNote> notes)
    {
        double startTime = notes.Min(n => n.StartTimeSeconds);
        double endTime = notes.Max(n => n.StartTimeSeconds + n.DurationSeconds);

        return new DetectedChord(
            StartTimeSeconds: startTime,
            DurationSeconds: endTime - startTime,
            Notes: notes.ToList()
        );
    }
}
