#nullable enable
using System.Text;
using AudioDSP;
using TabEngine;
using TabEngine.Detection;
using TabEngine.Rendering;
using Transcription;
using Transcription.BasicPitch;

namespace GuitabsUI.Services;

/// <summary>
/// Service for transcribing audio to guitar tablature.
/// </summary>
public sealed class TranscriptionService : ITranscriptionService
{
    public async Task<TranscriptionResult> TranscribeAsync(
        string audioFilePath,
        TranscriptionOptions options,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            progress?.Report("Loading audio file...");

            // Try Basic Pitch first if enabled
            if (options.UseBasicPitch)
            {
                var basicPitchResult = await TryBasicPitchAsync(
                    audioFilePath, options, progress, cancellationToken);

                if (basicPitchResult != null)
                    return basicPitchResult;

                progress?.Report("Basic Pitch not available, using built-in detector...");
            }

            // Fall back to built-in detector
            return await TranscribeWithBuiltInAsync(audioFilePath, options, progress, cancellationToken);
        }
        catch (Exception ex)
        {
            return new TranscriptionResult(
                Success: false,
                TabOutput: "",
                AlphaTexOutput: "",
                ErrorMessage: ex.Message,
                NoteCount: 0,
                ChordCount: 0,
                DurationSeconds: 0,
                DetectedTuning: Tuning.Standard,
                TempoDetected: null,
                Notes: Array.Empty<DetectedNote>(),
                Chords: Array.Empty<DetectedChord>()
            );
        }
    }

    public async Task<bool> IsBasicPitchAvailableAsync(string? pythonPath = null)
    {
        var transcriber = new BasicPitchTranscriber(pythonPath);
        return await transcriber.IsAvailableAsync();
    }

    private async Task<TranscriptionResult?> TryBasicPitchAsync(
        string audioFilePath,
        TranscriptionOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var basicPitchOptions = new BasicPitchOptions
        {
            OnsetThreshold = 0.5f,
            FrameThreshold = 0.3f,
            MinimumFrequencyHz = 80f,
            MaximumFrequencyHz = 1200f,
            CombineNotesIntoChords = options.Polyphonic,
            ChordTimeWindowSeconds = 0.05
        };

        var transcriber = new BasicPitchTranscriber(options.PythonPath, basicPitchOptions);

        if (!await transcriber.IsAvailableAsync())
            return null;

        progress?.Report("Transcribing with Basic Pitch ML model...");

        var result = await transcriber.TranscribeAsync(
            audioFilePath,
            Tuning.Standard,
            cancellationToken: cancellationToken);

        if (!result.Success)
        {
            progress?.Report($"Basic Pitch failed: {result.ErrorMessage}");
            return null;
        }

        progress?.Report($"Detected {result.Notes.Count} notes, {result.Chords.Count} chords");

        // Detect tuning
        var allMidiNotes = result.Notes.Select(n => n.MidiNote).Distinct();
        var tuningDetector = new TuningDetector();
        var detectedTuning = tuningDetector.Detect(allMidiNotes);

        progress?.Report($"Detected tuning: {detectedTuning.Tuning.Name}");

        // Parse time signature
        var timeSignature = ParseTimeSignature(options.TimeSignature);

        // Quantize if enabled
        IReadOnlyList<DetectedNote> outputNotes = result.Notes;
        IReadOnlyList<DetectedChord> outputChords = result.Chords;
        double? tempo = null;

        if (options.Quantize && result.Notes.Count > 0)
        {
            progress?.Report("Quantizing rhythm...");

            var syntheticOnsets = result.Notes
                .Select(n => new Onset(n.StartTimeSeconds, n.Confidence))
                .OrderBy(o => o.TimeSeconds)
                .ToList();

            var tempoDetector = new OnsetIntervalTempoDetector();
            var detectedTempo = tempoDetector.DetectTempo(syntheticOnsets);
            tempo = detectedTempo.Bpm;

            progress?.Report($"Detected tempo: {tempo:F0} BPM");

            var dummyTranscriber = new Transcriber(new YinPitchDetector());
            outputNotes = dummyTranscriber.QuantizeRhythm(result.Notes, syntheticOnsets, timeSignature);

            if (result.Chords.Count > 0)
            {
                outputChords = dummyTranscriber.QuantizeChordRhythm(result.Chords, syntheticOnsets, timeSignature);
            }
        }

        // Render output
        progress?.Report("Rendering tablature...");
        string tabOutput = RenderOutput(outputNotes, outputChords, options, timeSignature, tempo, detectedTuning.Tuning);
        string alphaTexOutput = AlphaTexConverter.Convert(outputNotes, outputChords, detectedTuning.Tuning, tempo, timeSignature);

        return new TranscriptionResult(
            Success: true,
            TabOutput: tabOutput,
            AlphaTexOutput: alphaTexOutput,
            ErrorMessage: null,
            NoteCount: result.Notes.Count,
            ChordCount: result.Chords.Count,
            DurationSeconds: result.DurationSeconds,
            DetectedTuning: detectedTuning.Tuning,
            TempoDetected: tempo,
            Notes: outputNotes,
            Chords: outputChords
        );
    }

    private async Task<TranscriptionResult> TranscribeWithBuiltInAsync(
        string audioFilePath,
        TranscriptionOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        // Load audio
        var reader = new AudioReader();
        var audioData = reader.Load(audioFilePath);

        progress?.Report($"Loaded {audioData.Samples.Length} samples at {audioData.SampleRate} Hz");

        var timeSignature = ParseTimeSignature(options.TimeSignature);
        var onsetDetector = new SpectralFluxOnsetDetector(threshold: 0.35, waitSeconds: 0.08);

        IReadOnlyList<DetectedNote> notes;
        IReadOnlyList<DetectedChord> chords;
        double? tempo = null;

        if (options.Polyphonic)
        {
            progress?.Report("Detecting chords with polyphonic detector...");
            var polyphonicDetector = new SpectralPeakPolyphonicDetector();
            var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector, polyphonicDetector);

            chords = transcriber.TranscribePolyphonic(audioData.Samples, audioData.SampleRate, Tuning.Standard);
            notes = chords.SelectMany(c => c.Notes).ToList();

            progress?.Report($"Detected {chords.Count} chords");

            if (options.Quantize && chords.Count > 0)
            {
                var onsets = onsetDetector.Detect(audioData.Samples, audioData.SampleRate);
                var tempoDetector = new OnsetIntervalTempoDetector();
                var detectedTempo = tempoDetector.DetectTempo(onsets);
                tempo = detectedTempo.Bpm;

                chords = transcriber.QuantizeChordRhythm(chords, onsets, timeSignature);
            }
        }
        else
        {
            progress?.Report("Detecting notes with monophonic detector...");
            var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector);

            notes = transcriber.TranscribeWithOnsets(audioData.Samples, audioData.SampleRate, Tuning.Standard);
            chords = Array.Empty<DetectedChord>();

            progress?.Report($"Detected {notes.Count} notes");

            if (options.Quantize && notes.Count > 0)
            {
                var onsets = onsetDetector.Detect(audioData.Samples, audioData.SampleRate);
                var tempoDetector = new OnsetIntervalTempoDetector();
                var detectedTempo = tempoDetector.DetectTempo(onsets);
                tempo = detectedTempo.Bpm;

                notes = transcriber.QuantizeRhythm(notes, onsets, timeSignature);
            }
        }

        // Detect tuning
        var allMidiNotes = notes.Select(n => n.MidiNote).Distinct();
        var tuningDetector = new TuningDetector();
        var detectedTuning = tuningDetector.Detect(allMidiNotes);

        // Calculate duration
        double duration = notes.Count > 0
            ? notes.Max(n => n.StartTimeSeconds + n.DurationSeconds)
            : 0;

        // Render output
        progress?.Report("Rendering tablature...");
        string tabOutput = RenderOutput(notes, chords, options, timeSignature, tempo, detectedTuning.Tuning);
        string alphaTexOutput = AlphaTexConverter.Convert(notes, chords, detectedTuning.Tuning, tempo, timeSignature);

        return new TranscriptionResult(
            Success: true,
            TabOutput: tabOutput,
            AlphaTexOutput: alphaTexOutput,
            ErrorMessage: null,
            NoteCount: notes.Count,
            ChordCount: chords.Count,
            DurationSeconds: duration,
            DetectedTuning: detectedTuning.Tuning,
            TempoDetected: tempo,
            Notes: notes,
            Chords: chords
        );
    }

    private static string RenderOutput(
        IReadOnlyList<DetectedNote> notes,
        IReadOnlyList<DetectedChord> chords,
        TranscriptionOptions options,
        TimeSignature timeSignature,
        double? tempo,
        Tuning tuning)
    {
        var sb = new StringBuilder();

        // Header
        if (tempo.HasValue)
        {
            sb.AppendLine($"{timeSignature} | {tempo.Value:F0} BPM | Tuning: {tuning.Name}");
            sb.AppendLine();
        }

        if (options.OutputFormat == "notes")
        {
            return RenderNotesFormat(notes, sb);
        }
        else if (options.OutputFormat == "chords")
        {
            return RenderChordsFormat(chords, sb);
        }
        else
        {
            // Tab format
            if (chords.Count > 0)
            {
                return RenderChordTab(chords, sb, tempo, timeSignature);
            }
            else
            {
                return RenderNoteTab(notes, sb, tempo, timeSignature);
            }
        }
    }

    private static string RenderNotesFormat(IReadOnlyList<DetectedNote> notes, StringBuilder sb)
    {
        sb.AppendLine("Time (s)\tDuration\tMIDI\tString\tFret\tConfidence");
        sb.AppendLine("--------\t--------\t----\t------\t----\t----------");

        foreach (var note in notes)
        {
            string durStr = note.QuantizedDuration.HasValue
                ? FormatDuration(note.QuantizedDuration.Value)
                : $"{note.DurationSeconds:F3}s";

            sb.AppendLine($"{note.StartTimeSeconds:F3}\t\t{durStr}\t\t{note.MidiNote}\t{note.StringIndex}\t{note.Fret}\t{note.Confidence:F2}");
        }

        return sb.ToString();
    }

    private static string RenderChordsFormat(IReadOnlyList<DetectedChord> chords, StringBuilder sb)
    {
        sb.AppendLine("Time (s)\tDuration\tNotes");
        sb.AppendLine("--------\t--------\t-----");

        foreach (var chord in chords)
        {
            string durStr = chord.QuantizedDuration.HasValue
                ? FormatDuration(chord.QuantizedDuration.Value)
                : $"{chord.DurationSeconds:F3}s";

            string notesStr = string.Join(", ", chord.Notes.Select(n => $"{n.StringIndex}:{n.Fret}"));
            sb.AppendLine($"{chord.StartTimeSeconds:F3}\t\t{durStr}\t\t{notesStr}");
        }

        return sb.ToString();
    }

    private static string RenderNoteTab(
        IReadOnlyList<DetectedNote> notes,
        StringBuilder sb,
        double? tempo,
        TimeSignature timeSignature)
    {
        if (notes.Count == 0)
        {
            sb.AppendLine("No notes detected");
            return sb.ToString();
        }

        var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
        var lines = new StringBuilder[6];

        for (int i = 0; i < 6; i++)
        {
            lines[i] = new StringBuilder();
            lines[i].Append(stringNames[i]);
            lines[i].Append('|');
        }

        int currentMeasure = 1;
        const int maxLineWidth = 80;

        foreach (var note in notes)
        {
            if (lines[0].Length > maxLineWidth)
            {
                for (int i = 0; i < 6; i++)
                {
                    lines[i].Append('|');
                    sb.AppendLine(lines[i].ToString());
                    lines[i].Clear();
                    lines[i].Append(stringNames[i]);
                    lines[i].Append('|');
                }
                sb.AppendLine();
            }

            if (note.Measure.HasValue && note.Measure.Value > currentMeasure)
            {
                for (int i = 0; i < 6; i++)
                {
                    lines[i].Append('|');
                }
                currentMeasure = note.Measure.Value;
            }

            int spacing = GetSpacingForDuration(note.QuantizedDuration);

            for (int stringIndex = 0; stringIndex < 6; stringIndex++)
            {
                int displayLine = 5 - stringIndex;

                if (stringIndex == note.StringIndex)
                {
                    var fretStr = note.Fret.ToString();
                    lines[displayLine].Append('-');
                    lines[displayLine].Append(fretStr);
                    lines[displayLine].Append(new string('-', spacing - fretStr.Length - 1));
                }
                else
                {
                    lines[displayLine].Append(new string('-', spacing));
                }
            }
        }

        for (int i = 0; i < 6; i++)
        {
            lines[i].Append('|');
            sb.AppendLine(lines[i].ToString());
        }

        return sb.ToString();
    }

    private static string RenderChordTab(
        IReadOnlyList<DetectedChord> chords,
        StringBuilder sb,
        double? tempo,
        TimeSignature timeSignature)
    {
        if (chords.Count == 0)
        {
            sb.AppendLine("No chords detected");
            return sb.ToString();
        }

        var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
        var lines = new StringBuilder[6];

        for (int i = 0; i < 6; i++)
        {
            lines[i] = new StringBuilder();
            lines[i].Append(stringNames[i]);
            lines[i].Append('|');
        }

        int currentMeasure = 1;
        const int maxLineWidth = 80;

        foreach (var chord in chords)
        {
            if (lines[0].Length > maxLineWidth)
            {
                for (int i = 0; i < 6; i++)
                {
                    lines[i].Append('|');
                    sb.AppendLine(lines[i].ToString());
                    lines[i].Clear();
                    lines[i].Append(stringNames[i]);
                    lines[i].Append('|');
                }
                sb.AppendLine();
            }

            if (chord.Measure.HasValue && chord.Measure.Value > currentMeasure)
            {
                for (int i = 0; i < 6; i++)
                {
                    lines[i].Append('|');
                }
                currentMeasure = chord.Measure.Value;
            }

            int spacing = GetSpacingForDuration(chord.QuantizedDuration);
            int maxFretWidth = chord.Notes.Any() ? chord.Notes.Max(n => n.Fret.ToString().Length) : 1;
            spacing = Math.Max(spacing, maxFretWidth + 2);

            for (int stringIdx = 0; stringIdx < 6; stringIdx++)
            {
                int displayLine = 5 - stringIdx;
                var noteOnString = chord.Notes.FirstOrDefault(n => n.StringIndex == stringIdx);

                if (noteOnString.StringIndex == stringIdx && noteOnString.Fret >= 0)
                {
                    string fretStr = noteOnString.Fret.ToString();
                    lines[displayLine].Append('-');
                    lines[displayLine].Append(fretStr);
                    lines[displayLine].Append(new string('-', spacing - fretStr.Length - 1));
                }
                else
                {
                    lines[displayLine].Append(new string('-', spacing));
                }
            }
        }

        for (int i = 0; i < 6; i++)
        {
            lines[i].Append('|');
            sb.AppendLine(lines[i].ToString());
        }

        return sb.ToString();
    }

    private static TimeSignature ParseTimeSignature(string str)
    {
        var parts = str.Split('/');
        if (parts.Length == 2 &&
            int.TryParse(parts[0], out int beats) &&
            int.TryParse(parts[1], out int beatUnit))
        {
            return new TimeSignature(beats, beatUnit);
        }
        return TimeSignature.FourFour;
    }

    private static string FormatDuration(NoteDuration duration) => duration switch
    {
        NoteDuration.Sixteenth => "16th",
        NoteDuration.Eighth => "8th",
        NoteDuration.Quarter => "qtr",
        NoteDuration.Half => "half",
        NoteDuration.Whole => "whole",
        NoteDuration.DottedEighth => "8th.",
        NoteDuration.DottedQuarter => "qtr.",
        NoteDuration.DottedHalf => "half.",
        _ => duration.ToString()
    };

    private static int GetSpacingForDuration(NoteDuration? duration)
    {
        if (!duration.HasValue) return 4;

        return duration.Value switch
        {
            NoteDuration.Sixteenth => 3,
            NoteDuration.Eighth => 4,
            NoteDuration.DottedEighth => 5,
            NoteDuration.Quarter => 6,
            NoteDuration.DottedQuarter => 8,
            NoteDuration.Half => 10,
            NoteDuration.DottedHalf => 12,
            NoteDuration.Whole => 16,
            _ => 4
        };
    }
}
