
#nullable enable
namespace TabEngine.Mapping;

/// <summary>Maps MIDI pitch to guitar string/fret given a tuning and optional capo.</summary>
public static class NoteMapper
{
    /// <param name="midi">MIDI note number (0-127)</param>
    /// <param name="capo">Capo offset in semitones (>=0)</param>
    /// <param name="maxFret">Maximum fret allowed (e.g., 20)</param>
    /// <param name="openStringsLowToHigh">Open string MIDI notes from low (6th) to high (1st)</param>
    public static (int stringIndex, int fret)? TryMapPitch(int midi, int capo, int maxFret, int[] openStringsLowToHigh)
    {
        for (int s = openStringsLowToHigh.Length - 1; s >= 0; s--)
        {
            int open = openStringsLowToHigh[s] + capo;
            int fret = midi - open;
            if (fret >= 0 && fret <= maxFret) return (s, fret);
        }
        return null;
    }
}
