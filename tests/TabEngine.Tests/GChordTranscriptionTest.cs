#nullable enable
using System;
using System.IO;
using System.Linq;
using AudioDSP;
using TabEngine;
using TabEngine.Detection;
using Transcription;
using Xunit;
using Xunit.Abstractions;

namespace TabEngine.Tests;

/// <summary>
/// Tests transcription of a G chord sample.
/// Expected notes for G chord played one at a time (low to high):
/// - E string fret 3 → G2 (MIDI 43)
/// - A string fret 2 → B2 (MIDI 47)
/// - D string fret 0 → D3 (MIDI 50)
/// - G string fret 0 → G3 (MIDI 55)
/// - B string fret 0 → B3 (MIDI 59)
/// - e string fret 3 → G4 (MIDI 67)
/// Then all strummed together.
/// </summary>
public class GChordTranscriptionTest
{
    private readonly ITestOutputHelper _output;
    private const string SamplePath = @"C:\xdev\guitabs-starter\guitabs\samples\G Chord.m4a";

    // Expected MIDI notes for G chord
    private static readonly int[] ExpectedMidiNotes = { 43, 47, 50, 55, 59, 67 };

    // Expected fret positions (string index 0 = high e, 5 = low E)
    private static readonly (int stringIndex, int fret)[] ExpectedFrets =
    {
        (5, 3),  // Low E, fret 3
        (4, 2),  // A, fret 2
        (3, 0),  // D, fret 0
        (2, 0),  // G, fret 0
        (1, 0),  // B, fret 0
        (0, 3),  // High e, fret 3
    };

    public GChordTranscriptionTest(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void AnalyzeGChordSample()
    {
        if (!File.Exists(SamplePath))
        {
            _output.WriteLine($"Sample file not found: {SamplePath}");
            return;
        }

        // Load audio
        var reader = new AudioReader();
        var audioData = reader.Load(SamplePath);

        _output.WriteLine($"Loaded audio: {audioData.Samples.Length} samples at {audioData.SampleRate} Hz");
        _output.WriteLine($"Duration: {audioData.Samples.Length / (float)audioData.SampleRate:F2} seconds");
        _output.WriteLine(" ");

        // Test with different detectors
        TestWithYinDetector(audioData);
        TestWithPolyphonicDetector(audioData);
    }

    private void TestWithYinDetector(AudioData audioData)
    {
        _output.WriteLine("=== YIN Pitch Detector (Monophonic) ===");

        var onsetDetector = new SpectralFluxOnsetDetector(threshold: 0.3, waitSeconds: 0.1);
        var pitchDetector = new YinPitchDetector();
        var transcriber = new Transcriber(pitchDetector, onsetDetector);

        var notes = transcriber.TranscribeWithOnsets(
            audioData.Samples,
            audioData.SampleRate,
            Tuning.Standard);

        _output.WriteLine($"Detected {notes.Count} notes:");
        _output.WriteLine(" ");

        foreach (var note in notes.OrderBy(n => n.StartTimeSeconds))
        {
            string noteName = MidiToNoteName(note.MidiNote);
            _output.WriteLine($"  Time: {note.StartTimeSeconds:F3}s | MIDI: {note.MidiNote} ({noteName}) | " +
                            $"String: {note.StringIndex} Fret: {note.Fret} | Conf: {note.Confidence:F2}");
        }

        _output.WriteLine(" ");
        AnalyzeAccuracy(notes.Select(n => n.MidiNote).ToArray(), "YIN");
    }

    private void TestWithPolyphonicDetector(AudioData audioData)
    {
        _output.WriteLine("=== Polyphonic Detector ===");

        var onsetDetector = new SpectralFluxOnsetDetector(threshold: 0.3, waitSeconds: 0.1);
        var polyphonicDetector = new SpectralPeakPolyphonicDetector();
        var transcriber = new Transcriber(new YinPitchDetector(), onsetDetector, polyphonicDetector);

        var chords = transcriber.TranscribePolyphonic(
            audioData.Samples,
            audioData.SampleRate,
            Tuning.Standard);

        _output.WriteLine($"Detected {chords.Count} chords:");
        _output.WriteLine(" ");

        foreach (var chord in chords.OrderBy(c => c.StartTimeSeconds))
        {
            _output.WriteLine($"  Time: {chord.StartTimeSeconds:F3}s | Duration: {chord.DurationSeconds:F3}s");
            foreach (var note in chord.Notes)
            {
                string noteName = MidiToNoteName(note.MidiNote);
                _output.WriteLine($"    MIDI: {note.MidiNote} ({noteName}) | String: {note.StringIndex} Fret: {note.Fret}");
            }
        }

        _output.WriteLine(" ");

        var allMidiNotes = chords.SelectMany(c => c.Notes.Select(n => n.MidiNote)).ToArray();
        AnalyzeAccuracy(allMidiNotes, "Polyphonic");
    }

    private void AnalyzeAccuracy(int[] detectedMidi, string detectorName)
    {
        _output.WriteLine($"--- {detectorName} Accuracy Analysis ---");
        _output.WriteLine($"Expected MIDI notes: {string.Join(", ", ExpectedMidiNotes)}");
        _output.WriteLine($"Detected MIDI notes: {string.Join(", ", detectedMidi.Distinct().OrderBy(n => n))}");

        var matchedNotes = detectedMidi.Distinct().Intersect(ExpectedMidiNotes).ToArray();
        var missedNotes = ExpectedMidiNotes.Except(detectedMidi.Distinct()).ToArray();
        var extraNotes = detectedMidi.Distinct().Except(ExpectedMidiNotes).ToArray();

        _output.WriteLine($"Matched: {matchedNotes.Length}/{ExpectedMidiNotes.Length} ({string.Join(", ", matchedNotes.Select(MidiToNoteName))})");
        if (missedNotes.Any())
            _output.WriteLine($"Missed: {string.Join(", ", missedNotes.Select(MidiToNoteName))}");
        if (extraNotes.Any())
            _output.WriteLine($"Extra (false positives): {string.Join(", ", extraNotes.Select(MidiToNoteName))}");
        _output.WriteLine(" ");
    }

    private static string MidiToNoteName(int midi)
    {
        string[] noteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        int octave = (midi / 12) - 1;
        int noteIndex = midi % 12;
        return $"{noteNames[noteIndex]}{octave}";
    }
}
