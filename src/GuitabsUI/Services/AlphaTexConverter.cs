#nullable enable
using System.Text;
using AudioDSP;
using TabEngine;
using Transcription;

namespace GuitabsUI.Services;

/// <summary>
/// Converts detected notes and chords to AlphaTex format for AlphaTab rendering.
/// </summary>
public static class AlphaTexConverter
{
    /// <summary>
    /// Converts transcription data to AlphaTex format.
    /// </summary>
    /// <param name="notes">Individual notes (used if no chords).</param>
    /// <param name="chords">Chord groupings.</param>
    /// <param name="tuning">Guitar tuning.</param>
    /// <param name="tempo">Tempo in BPM (optional).</param>
    /// <param name="timeSignature">Time signature.</param>
    /// <returns>AlphaTex formatted string.</returns>
    public static string Convert(
        IReadOnlyList<DetectedNote> notes,
        IReadOnlyList<DetectedChord> chords,
        Tuning tuning,
        double? tempo,
        TimeSignature timeSignature)
    {
        var sb = new StringBuilder();

        // Track metadata
        sb.AppendLine("\\title \"Transcribed Tab\"");
        sb.AppendLine("\\artist \"Guitabs\"");
        sb.AppendLine("\\instrument 25");  // 25 = Acoustic Guitar (steel)
        sb.AppendLine(".");

        // Track definition with tuning
        sb.AppendLine("\\track \"Guitar\"");
        sb.AppendLine($"\\tuning {FormatTuning(tuning)}");

        if (tempo.HasValue)
        {
            sb.AppendLine($"\\tempo {(int)tempo.Value}");
        }

        sb.AppendLine($"\\ts {timeSignature.BeatsPerMeasure} {timeSignature.BeatUnit}");
        sb.AppendLine($"\\clef G2");
        sb.AppendLine("|");

        if (chords.Count > 0)
        {
            ConvertChords(sb, chords, timeSignature);
        }
        else if (notes.Count > 0)
        {
            ConvertNotes(sb, notes, timeSignature);
        }
        else
        {
            // Empty tab with a rest
            sb.AppendLine("r.1 |");
        }

        return sb.ToString();
    }

    private static void ConvertNotes(StringBuilder sb, IReadOnlyList<DetectedNote> notes, TimeSignature timeSignature)
    {
        int currentMeasure = 1;
        int notesInMeasure = 0;
        int beatsInMeasure = 0;

        foreach (var note in notes)
        {
            // Check for measure break
            if (note.Measure.HasValue && note.Measure.Value > currentMeasure)
            {
                sb.AppendLine(" |");
                currentMeasure = note.Measure.Value;
                notesInMeasure = 0;
                beatsInMeasure = 0;
            }

            // AlphaTex uses 1-indexed strings from high e (string 1 = high e, string 6 = low E)
            int alphaTabString = note.StringIndex + 1;
            string duration = GetAlphaTexDuration(note.QuantizedDuration);

            sb.Append($"{note.Fret}.{alphaTabString}{duration} ");
            notesInMeasure++;

            // Add measure break periodically
            if (notesInMeasure >= timeSignature.BeatsPerMeasure * 2)
            {
                sb.AppendLine(" |");
                notesInMeasure = 0;
                currentMeasure++;
            }
        }

        // Close final measure
        if (notesInMeasure > 0)
        {
            sb.AppendLine(" |");
        }
    }

    private static void ConvertChords(StringBuilder sb, IReadOnlyList<DetectedChord> chords, TimeSignature timeSignature)
    {
        int currentMeasure = 1;
        int chordsInMeasure = 0;

        foreach (var chord in chords)
        {
            // Check for measure break
            if (chord.Measure.HasValue && chord.Measure.Value > currentMeasure)
            {
                sb.AppendLine(" |");
                currentMeasure = chord.Measure.Value;
                chordsInMeasure = 0;
            }

            string duration = GetAlphaTexDuration(chord.QuantizedDuration);

            if (chord.Notes.Count == 1)
            {
                var note = chord.Notes[0];
                int alphaTabString = note.StringIndex + 1;
                sb.Append($"{note.Fret}.{alphaTabString}{duration} ");
            }
            else if (chord.Notes.Count > 1)
            {
                // Multiple notes = chord in parentheses
                sb.Append("(");
                bool first = true;
                foreach (var note in chord.Notes.OrderBy(n => n.StringIndex))
                {
                    if (!first) sb.Append(" ");
                    int alphaTabString = note.StringIndex + 1;
                    sb.Append($"{note.Fret}.{alphaTabString}");
                    first = false;
                }
                sb.Append($"){duration} ");
            }

            chordsInMeasure++;

            // Add measure break periodically
            if (chordsInMeasure >= timeSignature.BeatsPerMeasure)
            {
                sb.AppendLine(" |");
                chordsInMeasure = 0;
                currentMeasure++;
            }
        }

        // Close final measure
        if (chordsInMeasure > 0)
        {
            sb.AppendLine(" |");
        }
    }

    private static string GetAlphaTexDuration(NoteDuration? duration)
    {
        if (!duration.HasValue)
            return ".4"; // Default to quarter note

        return duration.Value switch
        {
            NoteDuration.Whole => ".1",
            NoteDuration.DottedHalf => ".2{d}",
            NoteDuration.Half => ".2",
            NoteDuration.DottedQuarter => ".4{d}",
            NoteDuration.Quarter => ".4",
            NoteDuration.DottedEighth => ".8{d}",
            NoteDuration.Eighth => ".8",
            NoteDuration.Sixteenth => ".16",
            _ => ".4"
        };
    }

    private static string FormatTuning(Tuning tuning)
    {
        // AlphaTex expects tuning from low to high (string 6 to 1)
        // Format: "E2 A2 D3 G3 B3 E4" for standard tuning
        var tuningNotes = tuning.OpenStringMidi
            .Reverse()  // AlphaTex wants low to high
            .Select(midi => MidiToNoteName(midi));

        return string.Join(" ", tuningNotes);
    }

    private static string MidiToNoteName(int midi)
    {
        string[] noteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        int octave = (midi / 12) - 1;
        int noteIndex = midi % 12;
        return $"{noteNames[noteIndex]}{octave}";
    }
}
