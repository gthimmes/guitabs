
#nullable enable
using System.Text;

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
