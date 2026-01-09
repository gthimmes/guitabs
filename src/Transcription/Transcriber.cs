
#nullable enable
using System.Linq;
using TabEngine;
using TabEngine.Mapping;
using AudioDSP;
using Transcription.PitchModulation;

namespace Transcription;

/// <summary>
/// Represents a discrete note with timing, pitch, and fret information.
/// </summary>
public readonly record struct DetectedNote(
    double StartTimeSeconds,
    double DurationSeconds,
    int MidiNote,
    float Confidence,
    int StringIndex,
    int Fret,
    double? QuantizedStartSeconds = null,
    NoteDuration? QuantizedDuration = null,
    int? Beat = null,
    int? Measure = null,
    PitchModulationInfo? PitchModulation = null
)
{
    /// <summary>Whether this note has pitch bend or vibrato.</summary>
    public bool HasPitchModulation => PitchModulation.HasValue && PitchModulation.Value.Type != ModulationType.None;

    /// <summary>Bend amount in semitones (0 if no bend).</summary>
    public float BendSemitones => PitchModulation?.BendSemitones ?? 0;

    /// <summary>Whether this note has vibrato.</summary>
    public bool HasVibrato => PitchModulation?.Type == ModulationType.Vibrato;
}

/// <summary>
/// Represents multiple simultaneous notes (a chord) with timing information.
/// </summary>
public readonly record struct DetectedChord(
    double StartTimeSeconds,
    double DurationSeconds,
    IReadOnlyList<DetectedNote> Notes,
    double? QuantizedStartSeconds = null,
    NoteDuration? QuantizedDuration = null,
    int? Beat = null,
    int? Measure = null
);

public sealed class Transcriber
{
    private readonly IMonophonicPitchDetector _pitch;
    private readonly IOnsetDetector? _onsetDetector;
    private readonly IPolyphonicPitchDetector? _polyphonicDetector;

    public Transcriber(
        IMonophonicPitchDetector pitch,
        IOnsetDetector? onsetDetector = null,
        IPolyphonicPitchDetector? polyphonicDetector = null)
    {
        _pitch = pitch;
        _onsetDetector = onsetDetector;
        _polyphonicDetector = polyphonicDetector;
    }

    /// <summary>
    /// Transcribes monophonic audio into a simple placeholder string format for testing.
    /// </summary>
    public string TranscribeMonophonic(float[] mono, int sampleRate, Tuning tuning, int capo = 0, int maxFret = 20)
    {
        var frames = _pitch.Detect(mono, sampleRate);
        var lines = new List<string>();
        foreach (var (midi, conf) in frames)
        {
            if (midi is null) { lines.Add("x"); continue; }
            var map = NoteMapper.TryMapPitch(midi.Value, capo, maxFret, tuning.OpenStringMidi);
            lines.Add(map is null ? "x" : $"{map.Value.stringIndex}:{map.Value.fret}");
        }
        return string.Join(" ", lines);
    }

    /// <summary>
    /// Transcribes monophonic audio into discrete notes using onset detection.
    /// </summary>
    public IReadOnlyList<DetectedNote> TranscribeWithOnsets(
        float[] mono,
        int sampleRate,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20)
    {
        if (mono == null) throw new ArgumentNullException(nameof(mono));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (_onsetDetector == null)
        {
            throw new InvalidOperationException(
                "Onset detector is required for note-based transcription. " +
                "Pass an IOnsetDetector to the Transcriber constructor.");
        }

        // Step 1: Detect pitch for all frames
        var pitchFrames = _pitch.Detect(mono, sampleRate);
        if (pitchFrames.Count == 0)
            return Array.Empty<DetectedNote>();

        // Step 2: Detect onsets
        var onsets = _onsetDetector.Detect(mono, sampleRate);
        if (onsets.Count == 0)
            return Array.Empty<DetectedNote>();

        // Step 3: Segment notes based on onsets
        var notes = SegmentNotes(pitchFrames, onsets, sampleRate, tuning, capo, maxFret);

        return notes;
    }

    /// <summary>
    /// Segments continuous pitch frames into discrete notes based on onset times.
    /// </summary>
    private IReadOnlyList<DetectedNote> SegmentNotes(
        IReadOnlyList<(int? midi, float confidence)> pitchFrames,
        IReadOnlyList<Onset> onsets,
        int sampleRate,
        Tuning tuning,
        int capo,
        int maxFret)
    {
        var notes = new List<DetectedNote>();

        // YIN detector parameters (should match actual detector settings)
        const int hopSize = 256;
        double frameDuration = (double)hopSize / sampleRate;

        for (int i = 0; i < onsets.Count; i++)
        {
            var onset = onsets[i];

            // Find the pitch frame closest to this onset time
            int frameIndex = (int)(onset.TimeSeconds / frameDuration);

            if (frameIndex >= pitchFrames.Count)
                continue;

            // Get pitch at onset
            var (midi, confidence) = pitchFrames[frameIndex];

            if (midi == null)
                continue;

            // Try to map pitch to fret
            var mapping = NoteMapper.TryMapPitch(midi.Value, capo, maxFret, tuning.OpenStringMidi);

            if (mapping == null)
                continue;

            // Calculate note duration (time until next onset or end)
            double duration;
            if (i < onsets.Count - 1)
            {
                duration = onsets[i + 1].TimeSeconds - onset.TimeSeconds;
            }
            else
            {
                // Last note: duration until end of audio or until pitch changes
                duration = CalculateNoteDuration(pitchFrames, frameIndex, frameDuration, midi.Value);
            }

            var note = new DetectedNote(
                StartTimeSeconds: onset.TimeSeconds,
                DurationSeconds: duration,
                MidiNote: midi.Value,
                Confidence: confidence,
                StringIndex: mapping.Value.stringIndex,
                Fret: mapping.Value.fret
            );

            notes.Add(note);
        }

        return notes;
    }

    /// <summary>
    /// Calculates note duration by finding when pitch changes or becomes unvoiced.
    /// </summary>
    private double CalculateNoteDuration(
        IReadOnlyList<(int? midi, float confidence)> pitchFrames,
        int startFrameIndex,
        double frameDuration,
        int expectedMidi)
    {
        const int MaxFramesToCheck = 100; // Limit search to avoid long loops
        int endFrameIndex = startFrameIndex;

        for (int i = startFrameIndex + 1; i < Math.Min(pitchFrames.Count, startFrameIndex + MaxFramesToCheck); i++)
        {
            var (midi, _) = pitchFrames[i];

            // Stop if pitch becomes null or changes significantly (more than 1 semitone)
            if (midi == null || Math.Abs(midi.Value - expectedMidi) > 1)
            {
                break;
            }

            endFrameIndex = i;
        }

        return (endFrameIndex - startFrameIndex + 1) * frameDuration;
    }

    /// <summary>
    /// Applies rhythm quantization to detected notes.
    /// </summary>
    public IReadOnlyList<DetectedNote> QuantizeRhythm(
        IReadOnlyList<DetectedNote> notes,
        IReadOnlyList<Onset> onsets,
        TimeSignature timeSignature)
    {
        if (notes == null) throw new ArgumentNullException(nameof(notes));
        if (onsets == null) throw new ArgumentNullException(nameof(onsets));

        if (notes.Count == 0 || onsets.Count == 0)
            return notes;

        // Detect tempo from onsets
        var tempoDetector = new OnsetIntervalTempoDetector();
        var tempo = tempoDetector.DetectTempo(onsets);

        if (tempo.Bpm <= 0)
            return notes; // Can't quantize without valid tempo

        // Create beat tracker and quantizer
        var beatTracker = new BeatTracker(tempo, timeSignature);
        var quantizer = new NoteQuantizer(tempo, timeSignature);

        // Generate beat grid
        double maxTime = notes.Max(n => n.StartTimeSeconds + n.DurationSeconds);
        var beatGrid = beatTracker.GenerateBeatGrid(onsets, maxTime);

        if (beatGrid.Count == 0)
            return notes;

        // Quantize each note
        var quantizedNotes = new List<DetectedNote>();
        double beatPeriod = 60.0 / tempo.Bpm;
        double measureDuration = beatPeriod * timeSignature.BeatsPerMeasure;

        foreach (var note in notes)
        {
            // Quantize start time
            double quantizedStart = quantizer.QuantizeTime(note.StartTimeSeconds, beatGrid);

            // Quantize duration
            var (quantizedDurationType, quantizedDurationSeconds) = quantizer.QuantizeDuration(note.DurationSeconds);

            // Calculate beat and measure numbers
            double timeFromStart = note.StartTimeSeconds - beatGrid[0];
            int measure = (int)(timeFromStart / measureDuration) + 1;
            int beat = (int)((timeFromStart % measureDuration) / beatPeriod) + 1;

            var quantizedNote = note with
            {
                QuantizedStartSeconds = quantizedStart,
                QuantizedDuration = quantizedDurationType,
                Beat = beat,
                Measure = measure
            };

            quantizedNotes.Add(quantizedNote);
        }

        return quantizedNotes;
    }

    /// <summary>
    /// Transcribes polyphonic audio into chords using onset detection and polyphonic pitch detection.
    /// </summary>
    public IReadOnlyList<DetectedChord> TranscribePolyphonic(
        float[] mono,
        int sampleRate,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20)
    {
        if (mono == null) throw new ArgumentNullException(nameof(mono));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (_polyphonicDetector == null)
        {
            throw new InvalidOperationException(
                "Polyphonic detector is required for polyphonic transcription. " +
                "Pass an IPolyphonicPitchDetector to the Transcriber constructor.");
        }

        if (_onsetDetector == null)
        {
            throw new InvalidOperationException(
                "Onset detector is required for polyphonic transcription. " +
                "Pass an IOnsetDetector to the Transcriber constructor.");
        }

        // Step 1: Detect onsets
        var onsets = _onsetDetector.Detect(mono, sampleRate);
        if (onsets.Count == 0)
            return Array.Empty<DetectedChord>();

        // Step 2: Detect polyphonic pitches for all frames
        var polyphonicFrames = _polyphonicDetector.DetectPolyphonic(mono, sampleRate);
        if (polyphonicFrames.Count == 0)
            return Array.Empty<DetectedChord>();

        // Step 3: Segment into chords based on onsets
        var chords = SegmentChords(polyphonicFrames, onsets, sampleRate, tuning, capo, maxFret);

        return chords;
    }

    /// <summary>
    /// Segments polyphonic frames into chord events based on onset times.
    /// </summary>
    private IReadOnlyList<DetectedChord> SegmentChords(
        IReadOnlyList<PolyphonicFrame> frames,
        IReadOnlyList<Onset> onsets,
        int sampleRate,
        Tuning tuning,
        int capo,
        int maxFret)
    {
        var chords = new List<DetectedChord>();

        // Frame parameters (should match polyphonic detector settings)
        const int hopSize = 512; // Default from SpectralPeakPolyphonicDetector
        double frameDuration = (double)hopSize / sampleRate;

        for (int i = 0; i < onsets.Count; i++)
        {
            var onset = onsets[i];

            // Find the frame closest to this onset
            int frameIndex = (int)(onset.TimeSeconds / frameDuration);

            if (frameIndex >= frames.Count)
                continue;

            var frame = frames[frameIndex];

            // Convert polyphonic pitches to notes
            var notes = new List<DetectedNote>();

            foreach (var (midi, confidence) in frame.Pitches)
            {
                // Try to map pitch to fret
                var mapping = NoteMapper.TryMapPitch(midi, capo, maxFret, tuning.OpenStringMidi);

                if (mapping != null)
                {
                    // Calculate duration (time until next onset or end)
                    double duration;
                    if (i < onsets.Count - 1)
                    {
                        duration = onsets[i + 1].TimeSeconds - onset.TimeSeconds;
                    }
                    else
                    {
                        // Last chord: estimate duration
                        duration = CalculateChordDuration(frames, frameIndex, frameDuration, frame.Pitches);
                    }

                    var note = new DetectedNote(
                        StartTimeSeconds: onset.TimeSeconds,
                        DurationSeconds: duration,
                        MidiNote: midi,
                        Confidence: confidence,
                        StringIndex: mapping.Value.stringIndex,
                        Fret: mapping.Value.fret
                    );

                    notes.Add(note);
                }
            }

            // Only create chord if we have at least one note
            if (notes.Count > 0)
            {
                double chordDuration = notes.Count > 0 ? notes[0].DurationSeconds : 0.0;

                var chord = new DetectedChord(
                    StartTimeSeconds: onset.TimeSeconds,
                    DurationSeconds: chordDuration,
                    Notes: notes
                );

                chords.Add(chord);
            }
        }

        return chords;
    }

    /// <summary>
    /// Calculates chord duration by checking when the polyphonic content changes significantly.
    /// </summary>
    private double CalculateChordDuration(
        IReadOnlyList<PolyphonicFrame> frames,
        int startFrameIndex,
        double frameDuration,
        IReadOnlyList<(int midi, float confidence)> expectedPitches)
    {
        const int MaxFramesToCheck = 100;
        int endFrameIndex = startFrameIndex;

        var expectedMidis = expectedPitches.Select(p => p.midi).ToHashSet();

        for (int i = startFrameIndex + 1; i < Math.Min(frames.Count, startFrameIndex + MaxFramesToCheck); i++)
        {
            var frameMidis = frames[i].Pitches.Select(p => p.midi).ToHashSet();

            // If the pitch content changes significantly (more than 50% different), end the chord
            int commonPitches = expectedMidis.Intersect(frameMidis).Count();
            double similarity = expectedMidis.Count > 0 ? (double)commonPitches / expectedMidis.Count : 0;

            if (similarity < 0.5)
            {
                break;
            }

            endFrameIndex = i;
        }

        return (endFrameIndex - startFrameIndex + 1) * frameDuration;
    }

    /// <summary>
    /// Applies rhythm quantization to detected chords.
    /// </summary>
    public IReadOnlyList<DetectedChord> QuantizeChordRhythm(
        IReadOnlyList<DetectedChord> chords,
        IReadOnlyList<Onset> onsets,
        TimeSignature timeSignature)
    {
        if (chords == null) throw new ArgumentNullException(nameof(chords));
        if (onsets == null) throw new ArgumentNullException(nameof(onsets));

        if (chords.Count == 0 || onsets.Count == 0)
            return chords;

        // Detect tempo
        var tempoDetector = new OnsetIntervalTempoDetector();
        var tempo = tempoDetector.DetectTempo(onsets);

        if (tempo.Bpm <= 0)
            return chords;

        // Create beat tracker and quantizer
        var beatTracker = new BeatTracker(tempo, timeSignature);
        var quantizer = new NoteQuantizer(tempo, timeSignature);

        // Generate beat grid
        double maxTime = chords.Max(c => c.StartTimeSeconds + c.DurationSeconds);
        var beatGrid = beatTracker.GenerateBeatGrid(onsets, maxTime);

        if (beatGrid.Count == 0)
            return chords;

        // Quantize each chord
        var quantizedChords = new List<DetectedChord>();
        double beatPeriod = 60.0 / tempo.Bpm;
        double measureDuration = beatPeriod * timeSignature.BeatsPerMeasure;

        foreach (var chord in chords)
        {
            // Quantize start time
            double quantizedStart = quantizer.QuantizeTime(chord.StartTimeSeconds, beatGrid);

            // Quantize duration
            var (quantizedDurationType, quantizedDurationSeconds) = quantizer.QuantizeDuration(chord.DurationSeconds);

            // Calculate beat and measure numbers
            double timeFromStart = chord.StartTimeSeconds - beatGrid[0];
            int measure = (int)(timeFromStart / measureDuration) + 1;
            int beat = (int)((timeFromStart % measureDuration) / beatPeriod) + 1;

            // Also quantize individual notes within the chord
            var quantizedNotes = chord.Notes.Select(note => note with
            {
                QuantizedStartSeconds = quantizedStart,
                QuantizedDuration = quantizedDurationType,
                Beat = beat,
                Measure = measure
            }).ToList();

            var quantizedChord = chord with
            {
                QuantizedStartSeconds = quantizedStart,
                QuantizedDuration = quantizedDurationType,
                Beat = beat,
                Measure = measure,
                Notes = quantizedNotes
            };

            quantizedChords.Add(quantizedChord);
        }

        return quantizedChords;
    }

    /// <summary>
    /// Applies Viterbi optimization to a sequence of notes for better playability.
    /// This re-maps fret positions to minimize hand movement and stretching.
    /// </summary>
    public IReadOnlyList<DetectedNote> OptimizeWithViterbi(
        IReadOnlyList<DetectedNote> notes,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        ViterbiCostConfig? config = null)
    {
        if (notes == null || notes.Count == 0)
            return notes ?? Array.Empty<DetectedNote>();

        var optimizer = new ViterbiTabOptimizer(tuning, capo, maxFret, config);

        // Extract MIDI pitches
        var midiPitches = notes.Select(n => n.MidiNote).ToArray();

        // Run Viterbi optimization
        var optimizedPositions = optimizer.OptimizeNoteSequence(midiPitches);

        // Create new notes with optimized positions
        var optimizedNotes = new List<DetectedNote>();
        for (int i = 0; i < notes.Count; i++)
        {
            var originalNote = notes[i];
            var newPosition = optimizedPositions[i];

            // Handle unmappable notes (sentinel value -1)
            if (newPosition.StringIndex < 0)
            {
                // Keep original mapping or mark as unmappable
                optimizedNotes.Add(originalNote);
            }
            else
            {
                var optimizedNote = originalNote with
                {
                    StringIndex = newPosition.StringIndex,
                    Fret = newPosition.Fret
                };
                optimizedNotes.Add(optimizedNote);
            }
        }

        return optimizedNotes;
    }

    /// <summary>
    /// Applies Viterbi optimization to a sequence of chords for better playability.
    /// </summary>
    public IReadOnlyList<DetectedChord> OptimizeChordsWithViterbi(
        IReadOnlyList<DetectedChord> chords,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        ViterbiCostConfig? config = null)
    {
        if (chords == null || chords.Count == 0)
            return chords ?? Array.Empty<DetectedChord>();

        var optimizer = new ViterbiTabOptimizer(tuning, capo, maxFret, config);

        // Extract chord MIDI pitches
        var chordPitches = chords
            .Select(c => c.Notes.Select(n => n.MidiNote).ToArray())
            .ToArray();

        // Run Viterbi optimization on chord sequence
        var optimizedPositions = optimizer.OptimizeChordSequence(chordPitches);

        // Create new chords with optimized positions
        var optimizedChords = new List<DetectedChord>();
        for (int i = 0; i < chords.Count; i++)
        {
            var originalChord = chords[i];
            var newPositions = optimizedPositions[i];

            var optimizedNotes = new List<DetectedNote>();
            for (int j = 0; j < originalChord.Notes.Count && j < newPositions.Length; j++)
            {
                var originalNote = originalChord.Notes[j];
                var newPosition = newPositions[j];

                if (newPosition.StringIndex >= 0)
                {
                    var optimizedNote = originalNote with
                    {
                        StringIndex = newPosition.StringIndex,
                        Fret = newPosition.Fret
                    };
                    optimizedNotes.Add(optimizedNote);
                }
                else
                {
                    optimizedNotes.Add(originalNote);
                }
            }

            var optimizedChord = originalChord with
            {
                Notes = optimizedNotes
            };
            optimizedChords.Add(optimizedChord);
        }

        return optimizedChords;
    }

    /// <summary>
    /// Transcribes with onset detection and automatically applies Viterbi optimization.
    /// </summary>
    public IReadOnlyList<DetectedNote> TranscribeWithOnsetsOptimized(
        float[] mono,
        int sampleRate,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        ViterbiCostConfig? config = null)
    {
        var notes = TranscribeWithOnsets(mono, sampleRate, tuning, capo, maxFret);
        return OptimizeWithViterbi(notes, tuning, capo, maxFret, config);
    }

    /// <summary>
    /// Transcribes polyphonic audio and automatically applies Viterbi optimization.
    /// </summary>
    public IReadOnlyList<DetectedChord> TranscribePolyphonicOptimized(
        float[] mono,
        int sampleRate,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        ViterbiCostConfig? config = null)
    {
        var chords = TranscribePolyphonic(mono, sampleRate, tuning, capo, maxFret);
        return OptimizeChordsWithViterbi(chords, tuning, capo, maxFret, config);
    }
}
