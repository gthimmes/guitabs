
#nullable enable
using System.Text;
using AudioDSP;
using Transcription;

namespace TabEngine.Rendering;

/// <summary>
/// Represents a note event in a tab sequence.
/// </summary>
public readonly record struct TabNote(int? StringIndex, int? Fret)
{
    /// <summary>Creates a voiced note.</summary>
    public static TabNote Note(int stringIndex, int fret) => new(stringIndex, fret);

    /// <summary>Creates an unvoiced/silent frame.</summary>
    public static TabNote Unvoiced() => new(null, null);

    /// <summary>Returns true if this note is voiced (has a pitch).</summary>
    public bool IsVoiced => StringIndex.HasValue && Fret.HasValue;
}

/// <summary>
/// Renders guitar tablature in ASCII format.
/// </summary>
public sealed class TabRenderer
{
    private readonly Tuning _tuning;

    /// <summary>
    /// Creates a TAB renderer for the specified tuning.
    /// </summary>
    /// <param name="tuning">Guitar tuning to use for rendering</param>
    public TabRenderer(Tuning tuning)
    {
        _tuning = tuning;
    }

    /// <summary>
    /// Renders a sequence of notes as ASCII tablature.
    /// </summary>
    /// <param name="notes">Sequence of notes/events to render</param>
    /// <param name="notesPerMeasure">Number of note positions per measure (default 16)</param>
    /// <returns>ASCII tablature string</returns>
    public string Render(IReadOnlyList<TabNote> notes, int notesPerMeasure = 16)
    {
        if (notes == null)
            throw new ArgumentNullException(nameof(notes));
        if (notesPerMeasure <= 0)
            throw new ArgumentOutOfRangeException(nameof(notesPerMeasure));

        if (notes.Count == 0)
            return string.Empty;

        var numStrings = _tuning.OpenStringMidi.Length;
        var stringNames = GetStringNames(_tuning.Name);

        // Build each string line
        var lines = new List<string>();

        // Render from high string (last index) to low string (first index)
        for (int s = numStrings - 1; s >= 0; s--)
        {
            var line = new StringBuilder();
            // Map string index to display name (stringNames is high-to-low, s is also high-to-low)
            var nameIndex = numStrings - 1 - s;
            line.Append(stringNames[nameIndex]);
            line.Append('|');

            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];

                if (note.IsVoiced && note.StringIndex == s)
                {
                    // This string is played at this position (3 chars: -N-)
                    var fretStr = note.Fret!.Value.ToString();
                    line.Append('-');
                    line.Append(fretStr);
                    line.Append('-');
                }
                else
                {
                    // This string is not played (or frame is unvoiced) (3 chars: ---)
                    line.Append("---");
                }
            }

            line.Append('|');
            lines.Add(line.ToString());
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Gets standard string names for display (high to low).
    /// </summary>
    private static string[] GetStringNames(string tuningName)
    {
        // For standard tuning "EADGBE", reverse it to get high->low: e, B, G, D, A, E
        // Use lowercase for high E to distinguish from low E
        var names = tuningName.ToCharArray();
        Array.Reverse(names);

        var result = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            // First string (highest pitch) is lowercase
            result[i] = i == 0 ? char.ToLower(names[i]).ToString() : names[i].ToString();
        }

        return result;
    }

    /// <summary>
    /// Renders a sequence of detected notes with enhanced formatting including measure lines,
    /// beat indicators, measure numbers, and a header with tempo/time signature.
    /// </summary>
    public string RenderEnhanced(
        IReadOnlyList<DetectedNote> notes,
        Tempo? tempo = null,
        TimeSignature? timeSignature = null)
    {
        if (notes == null)
            throw new ArgumentNullException(nameof(notes));

        if (notes.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        var ts = timeSignature ?? TimeSignature.FourFour;

        // Add header
        if (tempo.HasValue || timeSignature.HasValue)
        {
            sb.AppendLine(RenderHeader(tempo, timeSignature, _tuning.Name));
            sb.AppendLine();
        }

        // Group notes by measure
        var measureGroups = GroupNotesByMeasure(notes);

        // Render each measure
        var numStrings = _tuning.OpenStringMidi.Length;
        var stringNames = GetStringNames(_tuning.Name);

        foreach (var (measureNum, measureNotes) in measureGroups)
        {
            // Measure number line
            sb.AppendLine($"Measure {measureNum}:");

            // Initialize lines for each string
            var lines = new List<StringBuilder>();
            for (int s = numStrings - 1; s >= 0; s--)
            {
                var nameIndex = numStrings - 1 - s;
                var line = new StringBuilder();
                line.Append(stringNames[nameIndex]);
                line.Append('|');
                lines.Add(line);
            }

            // Add beat markers line
            var beatLine = new StringBuilder("  ");

            // Render notes in this measure
            int currentBeat = 1;
            foreach (var note in measureNotes)
            {
                // Add beat marker if we're starting a new beat
                if (note.Beat.HasValue && note.Beat.Value != currentBeat)
                {
                    currentBeat = note.Beat.Value;
                }

                // Calculate spacing based on note duration
                int spacing = GetSpacingForDuration(note.QuantizedDuration);

                // Add beat number
                string beatMarker = currentBeat.ToString();
                beatLine.Append(beatMarker.PadRight(spacing));

                // Add note to appropriate string
                for (int s = numStrings - 1; s >= 0; s--)
                {
                    var line = lines[numStrings - 1 - s];

                    if (note.StringIndex == s)
                    {
                        var fretStr = note.Fret.ToString();
                        line.Append(fretStr);
                        line.Append(new string('-', spacing - fretStr.Length));
                    }
                    else
                    {
                        line.Append(new string('-', spacing));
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

        return sb.ToString();
    }

    /// <summary>
    /// Renders a sequence of detected chords with enhanced formatting including measure lines,
    /// chord names, beat indicators, measure numbers, and a header.
    /// </summary>
    public string RenderChordsEnhanced(
        IReadOnlyList<DetectedChord> chords,
        Tempo? tempo = null,
        TimeSignature? timeSignature = null)
    {
        if (chords == null)
            throw new ArgumentNullException(nameof(chords));

        if (chords.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        var ts = timeSignature ?? TimeSignature.FourFour;

        // Add header
        if (tempo.HasValue || timeSignature.HasValue)
        {
            sb.AppendLine(RenderHeader(tempo, timeSignature, _tuning.Name));
            sb.AppendLine();
        }

        // Group chords by measure
        var measureGroups = GroupChordsByMeasure(chords);

        // Render each measure
        var numStrings = _tuning.OpenStringMidi.Length;
        var stringNames = GetStringNames(_tuning.Name);

        foreach (var (measureNum, measureChords) in measureGroups)
        {
            // Measure number line
            sb.AppendLine($"Measure {measureNum}:");

            // Initialize lines for each string
            var lines = new List<StringBuilder>();
            for (int s = numStrings - 1; s >= 0; s--)
            {
                var nameIndex = numStrings - 1 - s;
                var line = new StringBuilder();
                line.Append(stringNames[nameIndex]);
                line.Append('|');
                lines.Add(line);
            }

            // Add chord names line
            var chordNameLine = new StringBuilder("  ");

            // Add beat markers line
            var beatLine = new StringBuilder("  ");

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
                string beatMarker = currentBeat.ToString();
                beatLine.Append(beatMarker.PadRight(spacing));

                // Add chord to appropriate strings (vertically aligned)
                for (int stringIdx = 0; stringIdx < numStrings; stringIdx++)
                {
                    var line = lines[numStrings - 1 - stringIdx];

                    // Find if this string has a note in the chord
                    var noteOnString = chord.Notes.FirstOrDefault(n => n.StringIndex == stringIdx);

                    if (noteOnString.StringIndex == stringIdx && noteOnString.Fret >= 0)
                    {
                        // This string has a note
                        string fretStr = noteOnString.Fret.ToString();
                        line.Append(fretStr);
                        line.Append(new string('-', spacing - fretStr.Length));
                    }
                    else
                    {
                        // No note on this string
                        line.Append(new string('-', spacing));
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

        return sb.ToString();
    }

    /// <summary>
    /// Renders a header with tempo, time signature, and tuning information.
    /// </summary>
    private string RenderHeader(Tempo? tempo, TimeSignature? timeSignature, string tuning)
    {
        var parts = new List<string>();

        if (timeSignature.HasValue)
        {
            parts.Add($"Time Signature: {timeSignature.Value}");
        }

        if (tempo.HasValue)
        {
            parts.Add($"Tempo: {tempo.Value.Bpm:F0} BPM");
        }

        parts.Add($"Tuning: {tuning}");

        return string.Join(" | ", parts);
    }

    /// <summary>
    /// Groups notes by measure number.
    /// </summary>
    private List<(int measureNum, List<DetectedNote> notes)> GroupNotesByMeasure(IReadOnlyList<DetectedNote> notes)
    {
        var groups = new Dictionary<int, List<DetectedNote>>();

        foreach (var note in notes)
        {
            int measureNum = note.Measure ?? 1;

            if (!groups.ContainsKey(measureNum))
            {
                groups[measureNum] = new List<DetectedNote>();
            }

            groups[measureNum].Add(note);
        }

        // Sort by measure number
        return groups.OrderBy(kvp => kvp.Key)
                    .Select(kvp => (kvp.Key, kvp.Value))
                    .ToList();
    }

    /// <summary>
    /// Groups chords by measure number.
    /// </summary>
    private List<(int measureNum, List<DetectedChord> chords)> GroupChordsByMeasure(IReadOnlyList<DetectedChord> chords)
    {
        var groups = new Dictionary<int, List<DetectedChord>>();

        foreach (var chord in chords)
        {
            int measureNum = chord.Measure ?? 1;

            if (!groups.ContainsKey(measureNum))
            {
                groups[measureNum] = new List<DetectedChord>();
            }

            groups[measureNum].Add(chord);
        }

        // Sort by measure number
        return groups.OrderBy(kvp => kvp.Key)
                    .Select(kvp => (kvp.Key, kvp.Value))
                    .ToList();
    }

    /// <summary>
    /// Gets appropriate spacing for a note duration.
    /// </summary>
    private int GetSpacingForDuration(NoteDuration? duration)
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

    /// <summary>
    /// Parses wire format string (e.g., "4:1 x 4:3") into TabNote sequence.
    /// </summary>
    public static IReadOnlyList<TabNote> ParseWireFormat(string wireFormat)
    {
        if (wireFormat == null)
            throw new ArgumentNullException(nameof(wireFormat));

        if (string.IsNullOrWhiteSpace(wireFormat))
            return Array.Empty<TabNote>();

        var parts = wireFormat.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var notes = new List<TabNote>();

        foreach (var part in parts)
        {
            if (part == "x" || part == "X")
            {
                notes.Add(TabNote.Unvoiced());
            }
            else if (part.Contains(':'))
            {
                var colonIndex = part.IndexOf(':');
                var stringIndexStr = part.Substring(0, colonIndex);
                var fretStr = part.Substring(colonIndex + 1);

                if (int.TryParse(stringIndexStr, out var stringIndex) &&
                    int.TryParse(fretStr, out var fret))
                {
                    notes.Add(TabNote.Note(stringIndex, fret));
                }
                else
                {
                    throw new FormatException($"Invalid wire format part: {part}");
                }
            }
            else
            {
                throw new FormatException($"Invalid wire format part: {part}");
            }
        }

        return notes;
    }
}
