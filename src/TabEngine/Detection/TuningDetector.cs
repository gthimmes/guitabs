
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace TabEngine.Detection;

/// <summary>
/// Result of tuning detection.
/// </summary>
public readonly record struct DetectedTuning(
    Tuning Tuning,
    int CapoFret,
    float Confidence)
{
    public override string ToString()
    {
        if (CapoFret > 0)
            return $"{Tuning.Name} (Capo {CapoFret})";
        return Tuning.Name;
    }
}

/// <summary>
/// Detects guitar tuning from detected MIDI notes.
/// </summary>
public sealed class TuningDetector
{
    private const int MaxCapo = 7; // Most common capo range

    /// <summary>
    /// Detects the most likely tuning from a collection of MIDI note numbers.
    /// </summary>
    /// <param name="detectedMidiNotes">MIDI note numbers detected in the audio</param>
    /// <returns>The most likely tuning with confidence score</returns>
    public DetectedTuning Detect(IEnumerable<int> detectedMidiNotes)
    {
        if (detectedMidiNotes == null)
            throw new ArgumentNullException(nameof(detectedMidiNotes));

        var midiNotes = detectedMidiNotes.Distinct().OrderBy(n => n).ToList();

        if (midiNotes.Count == 0)
            return new DetectedTuning(Tuning.Standard, 0, 0.0f);

        // Try each tuning with each capo position
        var bestMatch = new DetectedTuning(Tuning.Standard, 0, 0.0f);

        foreach (var tuning in Tuning.AllTunings)
        {
            for (int capo = 0; capo <= MaxCapo; capo++)
            {
                var confidence = CalculateConfidence(midiNotes, tuning, capo);

                if (confidence > bestMatch.Confidence)
                {
                    bestMatch = new DetectedTuning(tuning, capo, confidence);
                }
            }
        }

        return bestMatch;
    }

    /// <summary>
    /// Calculates confidence that the detected notes match a given tuning + capo.
    /// </summary>
    private float CalculateConfidence(List<int> detectedMidiNotes, Tuning tuning, int capo)
    {
        // Get the effective open strings with capo
        var openStrings = tuning.OpenStringMidi.Select(midi => midi + capo).ToHashSet();

        // Count how many detected notes match open strings or their octaves
        int matchCount = 0;
        int totalRelevantNotes = 0;

        // Focus on lower notes (more likely to be open strings)
        var lowerNotes = detectedMidiNotes.Where(n => n < 72).ToList(); // Below C5

        foreach (var note in lowerNotes)
        {
            totalRelevantNotes++;

            // Check if this note matches an open string (considering octaves)
            int noteClass = note % 12;
            bool matchesOpenString = openStrings.Any(os => (os % 12) == noteClass);

            if (matchesOpenString)
            {
                matchCount++;
            }
        }

        if (totalRelevantNotes == 0)
            return 0.0f;

        // Also bonus for matching exact open string pitches
        int exactMatches = detectedMidiNotes.Count(n => openStrings.Contains(n));
        float exactBonus = (float)exactMatches / 6.0f; // 6 strings

        float baseConfidence = (float)matchCount / totalRelevantNotes;
        return Math.Min(1.0f, baseConfidence + (exactBonus * 0.3f));
    }
}
