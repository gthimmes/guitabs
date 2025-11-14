
#nullable enable
using System.CommandLine;
using Transcription;
using AudioDSP;
using TabEngine;
using TabEngine.Rendering;

var input = new Argument<string>("input", description: "Path to audio file (WAV, MP3, etc.)");
var tuningOpt = new Option<string>("--tuning", () => "EADGBE", "Tuning name (EADGBE for now)");
var useOnsetsOpt = new Option<bool>("--onsets", () => true, "Use onset detection for discrete notes");
var formatOpt = new Option<string>("--format", () => "tab", "Output format: 'tab', 'notes', or 'chords'");
var quantizeOpt = new Option<bool>("--quantize", () => true, "Apply rhythm quantization");
var timeSignatureOpt = new Option<string>("--time-signature", () => "4/4", "Time signature (e.g., 4/4, 3/4, 6/8)");
var polyphonicOpt = new Option<bool>("--polyphonic", () => false, "Use polyphonic pitch detection (detects chords)");

var root = new RootCommand("guitabs - transcribe guitar audio to tabs")
{
    input, tuningOpt, useOnsetsOpt, formatOpt, quantizeOpt, timeSignatureOpt, polyphonicOpt
};

root.SetHandler((string path, string tuningName, bool useOnsets, string format, bool quantize, string timeSignatureStr, bool polyphonic) =>
{
    try
    {
        // Load audio file using AudioReader
        var reader = new AudioReader();
        Console.Error.WriteLine($"Loading audio file: {path}");
        var audioData = reader.Load(path);
        Console.Error.WriteLine($"Loaded {audioData.Samples.Length} samples at {audioData.SampleRate} Hz");

        if (useOnsets)
        {
            // Parse time signature
            var timeSignature = ParseTimeSignature(timeSignatureStr);

            if (polyphonic)
            {
                // Polyphonic transcription (chords)
                var onsetDetector = new SpectralFluxOnsetDetector();
                var polyphonicDetector = new SpectralPeakPolyphonicDetector();
                var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector, polyphonicDetector);

                Console.Error.WriteLine("Detecting onsets and polyphonic pitches...");
                var detectedChords = transcriber.TranscribePolyphonic(
                    audioData.Samples,
                    audioData.SampleRate,
                    Tuning.Standard);

                Console.Error.WriteLine($"Detected {detectedChords.Count} chords");

                // Apply rhythm quantization if enabled
                Tempo? detectedTempo = null;
                if (quantize && detectedChords.Count > 0)
                {
                    Console.Error.WriteLine("Analyzing tempo and quantizing rhythm...");

                    var onsets = onsetDetector.Detect(audioData.Samples, audioData.SampleRate);
                    var tempoDetector = new OnsetIntervalTempoDetector();
                    var tempo = tempoDetector.DetectTempo(onsets);
                    detectedTempo = tempo;

                    Console.Error.WriteLine($"Detected tempo: {tempo.Bpm:F1} BPM (confidence: {tempo.Confidence:F2})");
                    Console.Error.WriteLine($"Time signature: {timeSignature}");

                    detectedChords = transcriber.QuantizeChordRhythm(detectedChords, onsets, timeSignature);
                }

                if (format == "chords" || format == "notes")
                {
                    RenderChordsFormat(detectedChords, quantize);
                }
                else
                {
                    RenderChordTabFormatEnhanced(detectedChords, detectedTempo, timeSignature);
                }
            }
            else
            {
                // Monophonic transcription (single notes)
                var onsetDetector = new SpectralFluxOnsetDetector();
                var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector);

                Console.Error.WriteLine("Detecting onsets and pitches...");
                var detectedNotes = transcriber.TranscribeWithOnsets(
                    audioData.Samples,
                    audioData.SampleRate,
                    Tuning.Standard);

                Console.Error.WriteLine($"Detected {detectedNotes.Count} notes");

                // Apply rhythm quantization if enabled
                Tempo? detectedTempo = null;
                if (quantize && detectedNotes.Count > 0)
                {
                    Console.Error.WriteLine("Analyzing tempo and quantizing rhythm...");

                    var onsets = onsetDetector.Detect(audioData.Samples, audioData.SampleRate);
                    var tempoDetector = new OnsetIntervalTempoDetector();
                    var tempo = tempoDetector.DetectTempo(onsets);
                    detectedTempo = tempo;

                    Console.Error.WriteLine($"Detected tempo: {tempo.Bpm:F1} BPM (confidence: {tempo.Confidence:F2})");
                    Console.Error.WriteLine($"Time signature: {timeSignature}");

                    detectedNotes = transcriber.QuantizeRhythm(detectedNotes, onsets, timeSignature);
                }

                if (format == "notes")
                {
                    RenderNotesFormat(detectedNotes, quantize);
                }
                else
                {
                    RenderTabFormatEnhanced(detectedNotes, detectedTempo, timeSignature);
                }
            }
        }
        else
        {
            // Old frame-based transcription (for comparison)
            var transcriber = new Transcriber(new YinPitchDetector());
            Console.Error.WriteLine("Running pitch detection...");
            var wireFormat = transcriber.TranscribeMonophonic(
                audioData.Samples,
                audioData.SampleRate,
                Tuning.Standard);

            // Render to ASCII TAB
            Console.Error.WriteLine("Rendering tablature...");
            var notes = TabRenderer.ParseWireFormat(wireFormat);
            var renderer = new TabRenderer(Tuning.Standard);
            var tab = renderer.Render(notes);

            Console.WriteLine(tab);
        }
    }
    catch (FileNotFoundException ex)
    {
        Console.Error.WriteLine($"Error: File not found: {ex.Message}");
        Environment.Exit(1);
    }
    catch (InvalidOperationException ex)
    {
        Console.Error.WriteLine($"Error: Failed to process audio file: {ex.Message}");
        Console.Error.WriteLine("Make sure FFmpeg is installed and on your PATH.");
        Environment.Exit(1);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Unexpected error: {ex.Message}");
        Environment.Exit(1);
    }
}, input, tuningOpt, useOnsetsOpt, formatOpt, quantizeOpt, timeSignatureOpt, polyphonicOpt);

return await root.InvokeAsync(args);

static TimeSignature ParseTimeSignature(string str)
{
    var parts = str.Split('/');
    if (parts.Length != 2 || !int.TryParse(parts[0], out int beats) || !int.TryParse(parts[1], out int beatUnit))
    {
        Console.Error.WriteLine($"Invalid time signature: {str}, using 4/4");
        return TimeSignature.FourFour;
    }
    return new TimeSignature(beats, beatUnit);
}

static void RenderNotesFormat(IReadOnlyList<DetectedNote> notes, bool showQuantized)
{
    if (showQuantized && notes.Any(n => n.QuantizedStartSeconds.HasValue))
    {
        // Show quantized information
        Console.WriteLine("Measure\tBeat\tTime (s)\tQTime (s)\tDuration\tMIDI\tString\tFret\tConf");
        Console.WriteLine("-------\t----\t--------\t---------\t--------\t----\t------\t----\t----");

        foreach (var note in notes)
        {
            string durationStr = note.QuantizedDuration.HasValue
                ? FormatNoteDuration(note.QuantizedDuration.Value)
                : $"{note.DurationSeconds:F3}s";

            Console.WriteLine(
                $"{note.Measure ?? 0}\t{note.Beat ?? 0}\t{note.StartTimeSeconds:F3}\t\t{note.QuantizedStartSeconds ?? note.StartTimeSeconds:F3}\t\t{durationStr}\t\t{note.MidiNote}\t{note.StringIndex}\t{note.Fret}\t{note.Confidence:F2}");
        }
    }
    else
    {
        // Show raw timing information
        Console.WriteLine("Time (s)\tDuration (s)\tMIDI\tString\tFret\tConfidence");
        Console.WriteLine("--------\t------------\t----\t------\t----\t----------");

        foreach (var note in notes)
        {
            Console.WriteLine(
                $"{note.StartTimeSeconds:F3}\t\t{note.DurationSeconds:F3}\t\t{note.MidiNote}\t{note.StringIndex}\t{note.Fret}\t{note.Confidence:F2}");
        }
    }
}

static string FormatNoteDuration(NoteDuration duration)
{
    return duration switch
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
}

static void RenderTabFormat(IReadOnlyList<DetectedNote> notes)
{
    if (notes.Count == 0)
    {
        Console.WriteLine("No notes detected");
        return;
    }

    // Group notes into measures for better readability
    // For now, simple sequential rendering
    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
    var lines = new string[6];

    for (int i = 0; i < 6; i++)
    {
        lines[i] = stringNames[i] + "|";
    }

    int position = 0;
    const int maxWidth = 80;

    foreach (var note in notes)
    {
        var fretStr = note.Fret.ToString();

        // Check if we need to wrap to a new line
        if (position + fretStr.Length + 1 > maxWidth)
        {
            // End current section
            for (int i = 0; i < 6; i++)
            {
                lines[i] += "|";
                Console.WriteLine(lines[i]);
                lines[i] = stringNames[i] + "|";
            }
            Console.WriteLine();
            position = 0;
        }

        // Add note to appropriate string
        for (int i = 0; i < 6; i++)
        {
            if (i == note.StringIndex)
            {
                lines[i] += fretStr;
            }
            else
            {
                lines[i] += new string('-', fretStr.Length);
            }
            lines[i] += "-";
        }
        position += fretStr.Length + 1;
    }

    // Output remaining content
    for (int i = 0; i < 6; i++)
    {
        lines[i] += "|";
        Console.WriteLine(lines[i]);
    }
}

static void RenderTabFormatEnhanced(IReadOnlyList<DetectedNote> notes, Tempo? tempo, TimeSignature timeSignature)
{
    if (notes.Count == 0)
    {
        Console.WriteLine("No notes detected");
        return;
    }

    var sb = new System.Text.StringBuilder();

    // Add header
    if (tempo.HasValue || timeSignature != default)
    {
        var parts = new List<string>();
        if (timeSignature != default)
        {
            parts.Add($"Time Signature: {timeSignature}");
        }
        if (tempo.HasValue)
        {
            parts.Add($"Tempo: {tempo.Value.Bpm:F0} BPM");
        }
        parts.Add($"Tuning: EADGBE");
        sb.AppendLine(string.Join(" | ", parts));
        sb.AppendLine();
    }

    // Group notes by measure
    var measureGroups = notes.GroupBy(n => n.Measure ?? 1)
                             .OrderBy(g => g.Key)
                             .Select(g => (measureNum: g.Key, notes: g.ToList()))
                             .ToList();

    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };

    foreach (var (measureNum, measureNotes) in measureGroups)
    {
        // Measure number line
        sb.AppendLine($"Measure {measureNum}:");

        // Initialize lines for each string
        var lines = new List<System.Text.StringBuilder>();
        for (int i = 0; i < 6; i++)
        {
            var line = new System.Text.StringBuilder();
            line.Append(stringNames[i]);
            line.Append('|');
            lines.Add(line);
        }

        // Add beat markers line
        var beatLine = new System.Text.StringBuilder("  ");

        // Render notes in this measure
        int currentBeat = 1;
        foreach (var note in measureNotes)
        {
            // Update current beat
            if (note.Beat.HasValue)
            {
                currentBeat = note.Beat.Value;
            }

            // Calculate spacing based on note duration
            int spacing = GetSpacingForDuration(note.QuantizedDuration);

            // Add beat number
            beatLine.Append(currentBeat.ToString().PadRight(spacing));

            // Add note to appropriate string
            for (int i = 0; i < 6; i++)
            {
                if (i == note.StringIndex)
                {
                    var fretStr = note.Fret.ToString();
                    lines[i].Append(fretStr);
                    lines[i].Append(new string('-', spacing - fretStr.Length));
                }
                else
                {
                    lines[i].Append(new string('-', spacing));
                }
            }
        }

        // Close measure
        foreach (var line in lines)
        {
            line.Append('|');
        }

        // Output beat markers
        sb.AppendLine(beatLine.ToString());

        // Output string lines
        foreach (var line in lines)
        {
            sb.AppendLine(line.ToString());
        }

        sb.AppendLine();
    }

    Console.WriteLine(sb.ToString());
}

static void RenderChordsFormat(IReadOnlyList<DetectedChord> chords, bool showQuantized)
{
    if (showQuantized && chords.Any(c => c.QuantizedStartSeconds.HasValue))
    {
        // Show quantized information
        Console.WriteLine("Measure\tBeat\tTime (s)\tQTime (s)\tDuration\tNotes");
        Console.WriteLine("-------\t----\t--------\t---------\t--------\t-----");

        foreach (var chord in chords)
        {
            string durationStr = chord.QuantizedDuration.HasValue
                ? FormatNoteDuration(chord.QuantizedDuration.Value)
                : $"{chord.DurationSeconds:F3}s";

            string notesStr = string.Join(", ", chord.Notes.Select(n => $"{n.StringIndex}:{n.Fret}"));

            Console.WriteLine(
                $"{chord.Measure ?? 0}\t{chord.Beat ?? 0}\t{chord.StartTimeSeconds:F3}\t\t{chord.QuantizedStartSeconds ?? chord.StartTimeSeconds:F3}\t\t{durationStr}\t\t{notesStr}");
        }
    }
    else
    {
        // Show raw timing information
        Console.WriteLine("Time (s)\tDuration (s)\tNotes");
        Console.WriteLine("--------\t------------\t-----");

        foreach (var chord in chords)
        {
            string notesStr = string.Join(", ", chord.Notes.Select(n => $"{n.StringIndex}:{n.Fret}"));
            Console.WriteLine($"{chord.StartTimeSeconds:F3}\t\t{chord.DurationSeconds:F3}\t\t{notesStr}");
        }
    }
}

static void RenderChordTabFormat(IReadOnlyList<DetectedChord> chords)
{
    if (chords.Count == 0)
    {
        Console.WriteLine("No chords detected");
        return;
    }

    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
    var lines = new string[6];

    for (int i = 0; i < 6; i++)
    {
        lines[i] = stringNames[i] + "|";
    }

    int position = 0;
    const int maxWidth = 80;

    foreach (var chord in chords)
    {
        // Find max fret number width in this chord
        int maxFretWidth = chord.Notes.Any() ? chord.Notes.Max(n => n.Fret.ToString().Length) : 1;

        // Check if we need to wrap to a new line
        if (position + maxFretWidth + 1 > maxWidth)
        {
            // End current section
            for (int i = 0; i < 6; i++)
            {
                lines[i] += "|";
                Console.WriteLine(lines[i]);
                lines[i] = stringNames[i] + "|";
            }
            Console.WriteLine();
            position = 0;
        }

        // Add chord to appropriate strings (vertically aligned)
        for (int stringIdx = 0; stringIdx < 6; stringIdx++)
        {
            // Find if this string has a note in the chord
            var noteOnString = chord.Notes.FirstOrDefault(n => n.StringIndex == stringIdx);

            if (noteOnString.StringIndex == stringIdx && noteOnString.Fret >= 0)
            {
                // This string has a note
                string fretStr = noteOnString.Fret.ToString().PadLeft(maxFretWidth);
                lines[stringIdx] += fretStr;
            }
            else
            {
                // No note on this string
                lines[stringIdx] += new string('-', maxFretWidth);
            }

            lines[stringIdx] += "-";
        }

        position += maxFretWidth + 1;
    }

    // Output remaining content
    for (int i = 0; i < 6; i++)
    {
        lines[i] += "|";
        Console.WriteLine(lines[i]);
    }
}

static void RenderChordTabFormatEnhanced(IReadOnlyList<DetectedChord> chords, Tempo? tempo, TimeSignature timeSignature)
{
    if (chords.Count == 0)
    {
        Console.WriteLine("No chords detected");
        return;
    }

    var sb = new System.Text.StringBuilder();

    // Add header
    if (tempo.HasValue || timeSignature != default)
    {
        var parts = new List<string>();
        if (timeSignature != default)
        {
            parts.Add($"Time Signature: {timeSignature}");
        }
        if (tempo.HasValue)
        {
            parts.Add($"Tempo: {tempo.Value.Bpm:F0} BPM");
        }
        parts.Add($"Tuning: EADGBE");
        sb.AppendLine(string.Join(" | ", parts));
        sb.AppendLine();
    }

    // Group chords by measure
    var measureGroups = chords.GroupBy(c => c.Measure ?? 1)
                              .OrderBy(g => g.Key)
                              .Select(g => (measureNum: g.Key, chords: g.ToList()))
                              .ToList();

    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };

    foreach (var (measureNum, measureChords) in measureGroups)
    {
        // Measure number line
        sb.AppendLine($"Measure {measureNum}:");

        // Initialize lines for each string
        var lines = new List<System.Text.StringBuilder>();
        for (int i = 0; i < 6; i++)
        {
            var line = new System.Text.StringBuilder();
            line.Append(stringNames[i]);
            line.Append('|');
            lines.Add(line);
        }

        // Add chord names line
        var chordNameLine = new System.Text.StringBuilder("  ");

        // Add beat markers line
        var beatLine = new System.Text.StringBuilder("  ");

        // Render chords in this measure
        int currentBeat = 1;
        int chordIndex = 0;
        foreach (var chord in measureChords)
        {
            // Calculate spacing based on chord duration
            int spacing = GetSpacingForDuration(chord.QuantizedDuration);

            // Find max fret width in this chord
            int maxFretWidth = chord.Notes.Any() ? chord.Notes.Max(n => n.Fret.ToString().Length) : 1;
            spacing = Math.Max(spacing, maxFretWidth + 1);

            // Add chord name (placeholder - could be enhanced with chord detection)
            string chordName = $"Ch{chordIndex + 1}";
            chordNameLine.Append(chordName.PadRight(spacing));

            // Add beat marker
            if (chord.Beat.HasValue)
            {
                currentBeat = chord.Beat.Value;
            }
            beatLine.Append(currentBeat.ToString().PadRight(spacing));

            // Add chord to appropriate strings (vertically aligned)
            for (int stringIdx = 0; stringIdx < 6; stringIdx++)
            {
                // Find if this string has a note in the chord
                var noteOnString = chord.Notes.FirstOrDefault(n => n.StringIndex == stringIdx);

                if (noteOnString.StringIndex == stringIdx && noteOnString.Fret >= 0)
                {
                    // This string has a note
                    string fretStr = noteOnString.Fret.ToString();
                    lines[stringIdx].Append(fretStr);
                    lines[stringIdx].Append(new string('-', spacing - fretStr.Length));
                }
                else
                {
                    // No note on this string
                    lines[stringIdx].Append(new string('-', spacing));
                }
            }

            chordIndex++;
        }

        // Close measure
        foreach (var line in lines)
        {
            line.Append('|');
        }

        // Output chord names
        sb.AppendLine(chordNameLine.ToString());

        // Output beat markers
        sb.AppendLine(beatLine.ToString());

        // Output string lines
        foreach (var line in lines)
        {
            sb.AppendLine(line.ToString());
        }

        sb.AppendLine();
    }

    Console.WriteLine(sb.ToString());
}

static int GetSpacingForDuration(NoteDuration? duration)
{
    if (!duration.HasValue)
        return 4; // Default spacing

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
