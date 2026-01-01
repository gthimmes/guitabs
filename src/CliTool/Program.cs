
#nullable enable
using System.CommandLine;
using Transcription;
using Transcription.BasicPitch;
using AudioDSP;
using TabEngine;
using TabEngine.Rendering;
using TabEngine.Detection;

var input = new Argument<string>("input", description: "Path to audio file (WAV, MP3, etc.)");
var tuningOpt = new Option<string>("--tuning", () => "EADGBE", "Tuning name (EADGBE for now)");
var useOnsetsOpt = new Option<bool>("--onsets", () => true, "Use onset detection for discrete notes");
var formatOpt = new Option<string>("--format", () => "tab", "Output format: 'tab', 'notes', or 'chords'");
var quantizeOpt = new Option<bool>("--quantize", () => true, "Apply rhythm quantization");
var timeSignatureOpt = new Option<string>("--time-signature", () => "4/4", "Time signature (e.g., 4/4, 3/4, 6/8)");
var polyphonicOpt = new Option<bool>("--polyphonic", () => false, "Use polyphonic pitch detection (detects chords)");
var basicPitchOpt = new Option<bool>("--basic-pitch", () => false, "Use Spotify's Basic Pitch ML model (requires Python + basic-pitch)");
var pythonPathOpt = new Option<string?>("--python", () => null, "Path to Python executable (default: 'python')");

var root = new RootCommand("guitabs - transcribe guitar audio to tabs")
{
    input, tuningOpt, useOnsetsOpt, formatOpt, quantizeOpt, timeSignatureOpt, polyphonicOpt, basicPitchOpt, pythonPathOpt
};

root.SetHandler(async (context) =>
{
    var path = context.ParseResult.GetValueForArgument(input);
    var tuningName = context.ParseResult.GetValueForOption(tuningOpt)!;
    var useOnsets = context.ParseResult.GetValueForOption(useOnsetsOpt);
    var format = context.ParseResult.GetValueForOption(formatOpt)!;
    var quantize = context.ParseResult.GetValueForOption(quantizeOpt);
    var timeSignatureStr = context.ParseResult.GetValueForOption(timeSignatureOpt)!;
    var polyphonic = context.ParseResult.GetValueForOption(polyphonicOpt);
    var useBasicPitch = context.ParseResult.GetValueForOption(basicPitchOpt);
    var pythonPath = context.ParseResult.GetValueForOption(pythonPathOpt);

    try
    {
        // Parse time signature
        var timeSignature = ParseTimeSignature(timeSignatureStr);

        // Use Basic Pitch if requested
        if (useBasicPitch)
        {
            await RunBasicPitchTranscription(path, tuningName, format, quantize, timeSignature, pythonPath);
            return;
        }

        // Load audio file using AudioReader
        var reader = new AudioReader();
        Console.Error.WriteLine($"Loading audio file: {path}");
        var audioData = reader.Load(path);
        Console.Error.WriteLine($"Loaded {audioData.Samples.Length} samples at {audioData.SampleRate} Hz");

        if (useOnsets)
        {
            if (polyphonic)
            {
                // Polyphonic transcription (chords)
                // Use moderately sensitive onset detection to balance false positives vs missing notes
                var onsetDetector = new SpectralFluxOnsetDetector(
                    threshold: 0.35,     // Balanced threshold (default 0.3, was 0.5)
                    waitSeconds: 0.08);  // Moderate wait between onsets (default 0.05, was 0.15)
                var polyphonicDetector = CreatePolyphonicDetector();
                var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector, polyphonicDetector);

                Console.Error.WriteLine("Detecting onsets and polyphonic pitches...");
                var detectedChords = transcriber.TranscribePolyphonic(
                    audioData.Samples,
                    audioData.SampleRate,
                    Tuning.Standard);

                Console.Error.WriteLine($"Detected {detectedChords.Count} chords");

                // Detect tuning from the audio
                var allMidiNotes = detectedChords.SelectMany(c => c.Notes).Select(n => n.MidiNote).Distinct();
                var tuningDetector = new TuningDetector();
                var detectedTuning = tuningDetector.Detect(allMidiNotes);
                Console.Error.WriteLine($"Detected tuning: {detectedTuning} (confidence: {detectedTuning.Confidence:F2})");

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
                    RenderChordTabFormatEnhanced(detectedChords, detectedTempo, timeSignature, detectedTuning.Tuning.Name);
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

                // Detect tuning from the audio
                var allMidiNotes = detectedNotes.Select(n => n.MidiNote).Distinct();
                var tuningDetector = new TuningDetector();
                var detectedTuning = tuningDetector.Detect(allMidiNotes);
                Console.Error.WriteLine($"Detected tuning: {detectedTuning} (confidence: {detectedTuning.Confidence:F2})");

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
                    RenderTabFormatEnhanced(detectedNotes, detectedTempo, timeSignature, detectedTuning.Tuning.Name);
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
});

return await root.InvokeAsync(args);

async Task RunBasicPitchTranscription(string path, string tuningName, string format, bool quantize, TimeSignature timeSignature, string? pythonPath)
{
    Console.Error.WriteLine("Using Spotify's Basic Pitch for transcription...");

    var options = new BasicPitchOptions
    {
        OnsetThreshold = 0.5f,
        FrameThreshold = 0.3f,
        MinimumFrequencyHz = 80f,  // Guitar range
        MaximumFrequencyHz = 1200f,
        CombineNotesIntoChords = true,
        ChordTimeWindowSeconds = 0.05
    };

    var transcriber = new BasicPitchTranscriber(pythonPath, options);

    // Check availability
    var isAvailable = await transcriber.IsAvailableAsync();
    if (!isAvailable)
    {
        Console.Error.WriteLine("Error: Basic Pitch is not available.");
        Console.Error.WriteLine("Install it with: pip install basic-pitch");
        Console.Error.WriteLine("Falling back to built-in detector...");

        // Fall back to built-in detector
        var reader = new AudioReader();
        var audioData = reader.Load(path);
        var onsetDetector = new SpectralFluxOnsetDetector(threshold: 0.35, waitSeconds: 0.08);
        var polyphonicDetector = new SpectralPeakPolyphonicDetector();
        var fallbackTranscriber = new Transcriber(new YinPitchDetector(), onsetDetector, polyphonicDetector);

        var chords = fallbackTranscriber.TranscribePolyphonic(audioData.Samples, audioData.SampleRate, Tuning.Standard);
        var onsets = onsetDetector.Detect(audioData.Samples, audioData.SampleRate);

        if (quantize && chords.Count > 0)
        {
            chords = fallbackTranscriber.QuantizeChordRhythm(chords, onsets, timeSignature);
        }

        if (format == "chords" || format == "notes")
        {
            RenderChordsFormat(chords, quantize);
        }
        else
        {
            var tempoDetector = new OnsetIntervalTempoDetector();
            var tempo = tempoDetector.DetectTempo(onsets);
            RenderChordTabFormatEnhanced(chords, tempo, timeSignature);
        }
        return;
    }

    Console.Error.WriteLine($"Transcribing: {path}");

    var result = await transcriber.TranscribeAsync(path, Tuning.Standard);

    if (!result.Success)
    {
        Console.Error.WriteLine($"Error: {result.ErrorMessage}");
        Environment.Exit(1);
        return;
    }

    Console.Error.WriteLine($"Detected {result.Notes.Count} notes, {result.Chords.Count} chords");
    Console.Error.WriteLine($"Duration: {result.DurationSeconds:F2}s");

    // Detect tuning from the notes
    var allMidiNotes = result.Notes.Select(n => n.MidiNote).Distinct();
    var tuningDetector = new TuningDetector();
    var detectedTuning = tuningDetector.Detect(allMidiNotes);
    Console.Error.WriteLine($"Detected tuning: {detectedTuning} (confidence: {detectedTuning.Confidence:F2})");

    // Apply rhythm quantization if needed
    IReadOnlyList<DetectedChord> outputChords = result.Chords;
    IReadOnlyList<DetectedNote> outputNotes = result.Notes;
    Tempo? detectedTempo = null;

    if (quantize && result.Notes.Count > 0)
    {
        Console.Error.WriteLine("Analyzing tempo and quantizing rhythm...");

        // Create onsets from note start times for tempo detection
        var syntheticOnsets = result.Notes
            .Select(n => new Onset(n.StartTimeSeconds, n.Confidence))
            .OrderBy(o => o.TimeSeconds)
            .ToList();

        var tempoDetector = new OnsetIntervalTempoDetector();
        detectedTempo = tempoDetector.DetectTempo(syntheticOnsets);

        Console.Error.WriteLine($"Detected tempo: {detectedTempo.Value.Bpm:F1} BPM (confidence: {detectedTempo.Value.Confidence:F2})");

        // Quantize using existing transcriber
        var dummyTranscriber = new Transcriber(new YinPitchDetector());
        outputNotes = dummyTranscriber.QuantizeRhythm(result.Notes, syntheticOnsets, timeSignature);

        // Re-group into chords after quantization
        if (result.Chords.Count > 0)
        {
            outputChords = dummyTranscriber.QuantizeChordRhythm(result.Chords, syntheticOnsets, timeSignature);
        }
    }

    // Render output
    if (format == "notes")
    {
        RenderNotesFormat(outputNotes, quantize);
    }
    else if (format == "chords")
    {
        RenderChordsFormat(outputChords, quantize);
    }
    else
    {
        // Tab format - use chords if available, otherwise notes
        if (outputChords.Count > 0)
        {
            RenderChordTabFormatEnhanced(outputChords, detectedTempo, timeSignature, detectedTuning.Tuning.Name);
        }
        else
        {
            RenderTabFormatEnhanced(outputNotes, detectedTempo, timeSignature, detectedTuning.Tuning.Name);
        }
    }
}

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

static void RenderTabFormatEnhanced(IReadOnlyList<DetectedNote> notes, Tempo? tempo, TimeSignature timeSignature, string tuningName = "EADGBE")
{
    if (notes.Count == 0)
    {
        Console.WriteLine("No notes detected");
        return;
    }

    // Add compact header
    if (tempo.HasValue && timeSignature != default)
    {
        Console.WriteLine($"{timeSignature} | {tempo.Value.Bpm:F0} BPM | Tuning: {tuningName}");
        Console.WriteLine();
    }

    // String names in display order (high to low)
    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
    var lines = new System.Text.StringBuilder[6];

    // Initialize lines for each string (index 0 = high e, index 5 = low E)
    for (int i = 0; i < 6; i++)
    {
        lines[i] = new System.Text.StringBuilder();
        lines[i].Append(stringNames[i]);
        lines[i].Append("|");
    }

    int currentMeasure = 1;
    const int maxLineWidth = 80;

    foreach (var note in notes)
    {
        // Check if we need to start a new line due to width
        if (lines[0].Length > maxLineWidth)
        {
            // Close current section
            for (int i = 0; i < 6; i++)
            {
                lines[i].Append('|');
                Console.WriteLine(lines[i].ToString());
                lines[i].Clear();
                lines[i].Append(stringNames[i]);
                lines[i].Append('|');
            }
            Console.WriteLine();
        }

        // Add measure separator if we're starting a new measure
        if (note.Measure.HasValue && note.Measure.Value > currentMeasure)
        {
            for (int i = 0; i < 6; i++)
            {
                lines[i].Append('|');
            }
            currentMeasure = note.Measure.Value;
        }

        // Calculate spacing based on note duration
        int spacing = GetSpacingForDuration(note.QuantizedDuration);

        // Add note to appropriate string
        // Note: stringIndex 0 = low E, but display line 0 = high e
        // So we need to reverse: displayLine = 5 - stringIndex
        for (int stringIndex = 0; stringIndex < 6; stringIndex++)
        {
            int displayLine = 5 - stringIndex; // Reverse for display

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

    // Close final section
    for (int i = 0; i < 6; i++)
    {
        lines[i].Append('|');
        Console.WriteLine(lines[i].ToString());
    }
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

static void RenderChordTabFormatEnhanced(IReadOnlyList<DetectedChord> chords, Tempo? tempo, TimeSignature timeSignature, string tuningName = "EADGBE")
{
    if (chords.Count == 0)
    {
        Console.WriteLine("No chords detected");
        return;
    }

    // Add compact header
    if (tempo.HasValue && timeSignature != default)
    {
        Console.WriteLine($"{timeSignature} | {tempo.Value.Bpm:F0} BPM | Tuning: {tuningName}");
        Console.WriteLine();
    }

    var stringNames = new[] { "e", "B", "G", "D", "A", "E" };
    var lines = new System.Text.StringBuilder[6];
    var chordNameLine = new System.Text.StringBuilder("  ");

    for (int i = 0; i < 6; i++)
    {
        lines[i] = new System.Text.StringBuilder();
        lines[i].Append(stringNames[i]);
        lines[i].Append('|');
    }

    int currentMeasure = 1;
    int chordIndex = 0;
    const int maxLineWidth = 80;

    foreach (var chord in chords)
    {
        // Check if we need to start a new line due to width
        if (lines[0].Length > maxLineWidth)
        {
            // Output current section
            Console.WriteLine(chordNameLine.ToString());
            for (int i = 0; i < 6; i++)
            {
                lines[i].Append('|');
                Console.WriteLine(lines[i].ToString());
            }
            Console.WriteLine();

            // Reset for new line
            chordNameLine.Clear();
            chordNameLine.Append("  ");
            for (int i = 0; i < 6; i++)
            {
                lines[i].Clear();
                lines[i].Append(stringNames[i]);
                lines[i].Append('|');
            }
        }

        // Add measure separator if we're starting a new measure
        if (chord.Measure.HasValue && chord.Measure.Value > currentMeasure)
        {
            for (int i = 0; i < 6; i++)
            {
                lines[i].Append('|');
            }
            chordNameLine.Append("  ");
            currentMeasure = chord.Measure.Value;
        }

        // Calculate spacing based on chord duration
        int spacing = GetSpacingForDuration(chord.QuantizedDuration);

        // Find max fret width in this chord
        int maxFretWidth = chord.Notes.Any() ? chord.Notes.Max(n => n.Fret.ToString().Length) : 1;
        spacing = Math.Max(spacing, maxFretWidth + 1);

        // Add chord name (placeholder - format as "(Ch1)", "(Ch2)", etc.)
        string chordName = $"({chordIndex + 1})";
        chordNameLine.Append(chordName.PadRight(spacing));

        // Add chord to appropriate strings (vertically aligned)
        // Note: stringIndex 0 = low E, but display line 0 = high e
        // So we need to reverse: displayLine = 5 - stringIndex
        for (int stringIdx = 0; stringIdx < 6; stringIdx++)
        {
            int displayLine = 5 - stringIdx; // Reverse for display

            // Find if this string has a note in the chord
            var noteOnString = chord.Notes.FirstOrDefault(n => n.StringIndex == stringIdx);

            if (noteOnString.StringIndex == stringIdx && noteOnString.Fret >= 0)
            {
                // This string has a note
                string fretStr = noteOnString.Fret.ToString();
                lines[displayLine].Append('-');
                lines[displayLine].Append(fretStr);
                lines[displayLine].Append(new string('-', spacing - fretStr.Length - 1));
            }
            else
            {
                // No note on this string
                lines[displayLine].Append(new string('-', spacing));
            }
        }

        chordIndex++;
    }

    // Output final section
    Console.WriteLine(chordNameLine.ToString());
    for (int i = 0; i < 6; i++)
    {
        lines[i].Append('|');
        Console.WriteLine(lines[i].ToString());
    }
}

static IPolyphonicPitchDetector CreatePolyphonicDetector()
{
    try
    {
        // Try to get the Basic Pitch ONNX model
        var modelManager = new ModelManager();

        // Check if model is cached to avoid download message on every run
        if (!modelManager.IsBasicPitchModelCached())
        {
            Console.Error.WriteLine("Basic Pitch model not found, downloading...");
        }

        var modelPath = modelManager.GetBasicPitchModelAsync().GetAwaiter().GetResult();

        if (modelPath != null)
        {
            Console.Error.WriteLine("Using Basic Pitch ML model for polyphonic detection");
            return new OnnxPolyphonicPitchDetector(modelPath);
        }
        else
        {
            Console.Error.WriteLine("Warning: Failed to download Basic Pitch model");
            Console.Error.WriteLine("Falling back to spectral peak detector (less accurate)");
            return new SpectralPeakPolyphonicDetector();
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Warning: Failed to initialize ML model: {ex.Message}");
        Console.Error.WriteLine("Falling back to spectral peak detector (less accurate)");
        return new SpectralPeakPolyphonicDetector();
    }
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
