#nullable enable
namespace TabEngine.Mapping;

/// <summary>
/// Represents a single fret position on the guitar.
/// </summary>
public readonly record struct FretPosition(int StringIndex, int Fret)
{
    /// <summary>Whether this is an open string (fret 0).</summary>
    public bool IsOpen => Fret == 0;
}

/// <summary>
/// Represents a note event with timing information.
/// </summary>
public readonly record struct TimedNote(int MidiPitch, double StartTime, double Duration)
{
    /// <summary>End time of the note.</summary>
    public double EndTime => StartTime + Duration;
}

/// <summary>
/// Represents a chord (multiple simultaneous notes).
/// </summary>
public readonly record struct TimedChord(TimedNote[] Notes, double StartTime)
{
    /// <summary>Whether this is a single note (not a chord).</summary>
    public bool IsSingleNote => Notes.Length == 1;
}

/// <summary>
/// Configuration for the Viterbi optimizer cost function.
/// </summary>
public sealed class ViterbiCostConfig
{
    /// <summary>Cost multiplier for hand span (distance between lowest and highest fret).</summary>
    public double SpanCostMultiplier { get; init; } = 2.0;

    /// <summary>Cost for each fret of hand position shift between notes.</summary>
    public double ShiftCostPerFret { get; init; } = 0.5;

    /// <summary>Bonus (negative cost) for using open strings.</summary>
    public double OpenStringBonus { get; init; } = -1.0;

    /// <summary>Maximum comfortable hand span in frets (beyond this, cost increases exponentially).</summary>
    public int MaxComfortableSpan { get; init; } = 4;

    /// <summary>Penalty for impossible stretches (span > 5 frets).</summary>
    public double ImpossibleStretchPenalty { get; init; } = 100.0;

    /// <summary>Preference for lower fret positions (closer to nut).</summary>
    public double LowFretPreference { get; init; } = 0.1;

    /// <summary>Cost for jumping to a very different fret region.</summary>
    public double LargeJumpPenalty { get; init; } = 5.0;

    /// <summary>Threshold for what constitutes a "large" position jump.</summary>
    public int LargeJumpThreshold { get; init; } = 7;

    /// <summary>Default configuration optimized for playability.</summary>
    public static ViterbiCostConfig Default => new();
}

/// <summary>
/// Uses the Viterbi algorithm to find optimal fret positions for a sequence of notes,
/// considering biomechanical constraints and playability.
/// </summary>
public sealed class ViterbiTabOptimizer
{
    private readonly int[] _openStrings;
    private readonly int _capo;
    private readonly int _maxFret;
    private readonly ViterbiCostConfig _config;

    /// <summary>
    /// Creates a new Viterbi optimizer for the given tuning.
    /// </summary>
    /// <param name="tuning">Guitar tuning (open string MIDI notes, low to high).</param>
    /// <param name="capo">Capo position (0 = no capo).</param>
    /// <param name="maxFret">Maximum fret to consider.</param>
    /// <param name="config">Cost configuration (null for defaults).</param>
    public ViterbiTabOptimizer(Tuning tuning, int capo = 0, int maxFret = 20, ViterbiCostConfig? config = null)
    {
        _openStrings = tuning.OpenStringMidi;
        _capo = capo;
        _maxFret = maxFret;
        _config = config ?? ViterbiCostConfig.Default;
    }

    /// <summary>
    /// Find all possible fret positions for a given MIDI pitch.
    /// </summary>
    public List<FretPosition> GetPossiblePositions(int midiPitch)
    {
        var positions = new List<FretPosition>();

        for (int s = 0; s < _openStrings.Length; s++)
        {
            int openNote = _openStrings[s] + _capo;
            int fret = midiPitch - openNote;

            if (fret >= 0 && fret <= _maxFret)
            {
                positions.Add(new FretPosition(s, fret));
            }
        }

        return positions;
    }

    /// <summary>
    /// Find all possible fingerings for a chord (multiple simultaneous notes).
    /// </summary>
    public List<FretPosition[]> GetPossibleChordPositions(int[] midiPitches)
    {
        if (midiPitches.Length == 0) return new List<FretPosition[]>();
        if (midiPitches.Length == 1)
        {
            return GetPossiblePositions(midiPitches[0])
                .Select(p => new[] { p })
                .ToList();
        }

        // Get positions for each note
        var positionsPerNote = midiPitches
            .Select(GetPossiblePositions)
            .ToArray();

        // If any note can't be played, return empty
        if (positionsPerNote.Any(p => p.Count == 0))
            return new List<FretPosition[]>();

        // Generate all combinations that don't use the same string twice
        return GenerateValidChordCombinations(positionsPerNote, 0, new FretPosition[midiPitches.Length], new HashSet<int>());
    }

    private List<FretPosition[]> GenerateValidChordCombinations(
        List<FretPosition>[] positionsPerNote,
        int noteIndex,
        FretPosition[] current,
        HashSet<int> usedStrings)
    {
        var results = new List<FretPosition[]>();

        if (noteIndex == positionsPerNote.Length)
        {
            // Check if this is a valid chord (reasonable span)
            var frets = current.Where(p => p.Fret > 0).Select(p => p.Fret).ToArray();
            if (frets.Length == 0 || (frets.Max() - frets.Min() <= 5))
            {
                results.Add(current.ToArray());
            }
            return results;
        }

        foreach (var pos in positionsPerNote[noteIndex])
        {
            if (usedStrings.Contains(pos.StringIndex)) continue;

            current[noteIndex] = pos;
            usedStrings.Add(pos.StringIndex);

            results.AddRange(GenerateValidChordCombinations(positionsPerNote, noteIndex + 1, current, usedStrings));

            usedStrings.Remove(pos.StringIndex);
        }

        return results;
    }

    /// <summary>
    /// Calculate the cost of a single position or chord.
    /// </summary>
    public double CalculatePositionCost(FretPosition[] positions)
    {
        if (positions.Length == 0) return 0;

        double cost = 0;

        // Get fretted notes only (exclude open strings for span calculation)
        var frettedPositions = positions.Where(p => p.Fret > 0).ToArray();

        if (frettedPositions.Length > 0)
        {
            int minFret = frettedPositions.Min(p => p.Fret);
            int maxFret = frettedPositions.Max(p => p.Fret);
            int span = maxFret - minFret;

            // Span cost
            if (span > _config.MaxComfortableSpan)
            {
                cost += (span - _config.MaxComfortableSpan) * _config.SpanCostMultiplier;
            }
            if (span > 5)
            {
                cost += _config.ImpossibleStretchPenalty;
            }

            // Low fret preference (lower positions are generally easier)
            cost += minFret * _config.LowFretPreference;
        }

        // Open string bonus
        cost += positions.Count(p => p.IsOpen) * _config.OpenStringBonus;

        return cost;
    }

    /// <summary>
    /// Calculate the transition cost between two positions/chords.
    /// </summary>
    public double CalculateTransitionCost(FretPosition[] from, FretPosition[] to)
    {
        if (from.Length == 0 || to.Length == 0) return 0;

        double cost = 0;

        // Calculate average fret position for each
        double fromAvg = from.Where(p => p.Fret > 0).Select(p => (double)p.Fret).DefaultIfEmpty(0).Average();
        double toAvg = to.Where(p => p.Fret > 0).Select(p => (double)p.Fret).DefaultIfEmpty(0).Average();

        double shift = Math.Abs(toAvg - fromAvg);
        cost += shift * _config.ShiftCostPerFret;

        // Large jump penalty
        if (shift > _config.LargeJumpThreshold)
        {
            cost += _config.LargeJumpPenalty;
        }

        return cost;
    }

    /// <summary>
    /// Optimize a sequence of single notes using Viterbi algorithm.
    /// Returns the optimal fret position for each note.
    /// </summary>
    public FretPosition[] OptimizeNoteSequence(int[] midiPitches)
    {
        if (midiPitches.Length == 0) return Array.Empty<FretPosition>();

        // Get all possible positions for each note
        var allPositions = midiPitches.Select(GetPossiblePositions).ToArray();

        // Check for unmappable notes
        for (int i = 0; i < allPositions.Length; i++)
        {
            if (allPositions[i].Count == 0)
            {
                // Note can't be played - return what we can with nulls handled later
                return OptimizeWithUnmappableNotes(midiPitches, allPositions);
            }
        }

        // Viterbi algorithm
        int n = midiPitches.Length;

        // dp[i] = dictionary mapping position to (minCost, backPointer)
        var dp = new Dictionary<FretPosition, (double cost, FretPosition? prev)>[n];

        // Initialize first step
        dp[0] = new Dictionary<FretPosition, (double, FretPosition?)>();
        foreach (var pos in allPositions[0])
        {
            double cost = CalculatePositionCost(new[] { pos });
            dp[0][pos] = (cost, null);
        }

        // Forward pass
        for (int i = 1; i < n; i++)
        {
            dp[i] = new Dictionary<FretPosition, (double, FretPosition?)>();

            foreach (var currPos in allPositions[i])
            {
                double currPosCost = CalculatePositionCost(new[] { currPos });
                double bestCost = double.MaxValue;
                FretPosition? bestPrev = null;

                foreach (var prevPos in allPositions[i - 1])
                {
                    double prevCost = dp[i - 1][prevPos].cost;
                    double transCost = CalculateTransitionCost(new[] { prevPos }, new[] { currPos });
                    double totalCost = prevCost + transCost + currPosCost;

                    if (totalCost < bestCost)
                    {
                        bestCost = totalCost;
                        bestPrev = prevPos;
                    }
                }

                dp[i][currPos] = (bestCost, bestPrev);
            }
        }

        // Backtrack to find optimal path
        var result = new FretPosition[n];

        // Find best final position
        var lastStep = dp[n - 1];
        var bestFinal = lastStep.MinBy(kvp => kvp.Value.cost);
        result[n - 1] = bestFinal.Key;

        // Backtrack
        for (int i = n - 2; i >= 0; i--)
        {
            result[i] = dp[i + 1][result[i + 1]].prev!.Value;
        }

        return result;
    }

    private FretPosition[] OptimizeWithUnmappableNotes(int[] midiPitches, List<FretPosition>[] allPositions)
    {
        // Handle case where some notes can't be mapped
        var result = new FretPosition[midiPitches.Length];
        FretPosition? lastValidPosition = null;

        for (int i = 0; i < midiPitches.Length; i++)
        {
            if (allPositions[i].Count == 0)
            {
                // Use a sentinel value for unmappable notes
                result[i] = new FretPosition(-1, -1);
            }
            else
            {
                // Pick best position considering transition from last valid
                double bestCost = double.MaxValue;
                FretPosition bestPos = allPositions[i][0];

                foreach (var pos in allPositions[i])
                {
                    double cost = CalculatePositionCost(new[] { pos });
                    if (lastValidPosition.HasValue)
                    {
                        cost += CalculateTransitionCost(new[] { lastValidPosition.Value }, new[] { pos });
                    }

                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestPos = pos;
                    }
                }

                result[i] = bestPos;
                lastValidPosition = bestPos;
            }
        }

        return result;
    }

    /// <summary>
    /// Optimize a sequence of chords using Viterbi algorithm.
    /// </summary>
    public FretPosition[][] OptimizeChordSequence(int[][] chords)
    {
        if (chords.Length == 0) return Array.Empty<FretPosition[]>();

        // Get all possible fingerings for each chord
        var allPositions = chords.Select(GetPossibleChordPositions).ToArray();

        // Check for unmappable chords
        for (int i = 0; i < allPositions.Length; i++)
        {
            if (allPositions[i].Count == 0)
            {
                // Try to map what we can
                allPositions[i] = new List<FretPosition[]> { MapChordBestEffort(chords[i]) };
            }
        }

        if (chords.Length == 1)
        {
            // Single chord, just pick the lowest cost
            return new[] { allPositions[0].MinBy(p => CalculatePositionCost(p))! };
        }

        // Viterbi for chord sequences
        int n = chords.Length;
        var dp = new Dictionary<int, (double cost, int? prev)>[n];

        // Initialize
        dp[0] = new Dictionary<int, (double, int?)>();
        for (int p = 0; p < allPositions[0].Count; p++)
        {
            dp[0][p] = (CalculatePositionCost(allPositions[0][p]), null);
        }

        // Forward pass
        for (int i = 1; i < n; i++)
        {
            dp[i] = new Dictionary<int, (double, int?)>();

            for (int currIdx = 0; currIdx < allPositions[i].Count; currIdx++)
            {
                var currPos = allPositions[i][currIdx];
                double currCost = CalculatePositionCost(currPos);
                double bestCost = double.MaxValue;
                int? bestPrev = null;

                for (int prevIdx = 0; prevIdx < allPositions[i - 1].Count; prevIdx++)
                {
                    var prevPos = allPositions[i - 1][prevIdx];
                    double prevCost = dp[i - 1][prevIdx].cost;
                    double transCost = CalculateTransitionCost(prevPos, currPos);
                    double totalCost = prevCost + transCost + currCost;

                    if (totalCost < bestCost)
                    {
                        bestCost = totalCost;
                        bestPrev = prevIdx;
                    }
                }

                dp[i][currIdx] = (bestCost, bestPrev);
            }
        }

        // Backtrack
        var result = new FretPosition[n][];
        int bestFinalIdx = dp[n - 1].MinBy(kvp => kvp.Value.cost).Key;
        result[n - 1] = allPositions[n - 1][bestFinalIdx];

        for (int i = n - 2; i >= 0; i--)
        {
            int nextIdx = Array.IndexOf(allPositions[i + 1].ToArray(), result[i + 1]);
            int prevIdx = dp[i + 1][nextIdx].prev!.Value;
            result[i] = allPositions[i][prevIdx];
        }

        return result;
    }

    private FretPosition[] MapChordBestEffort(int[] midiPitches)
    {
        var result = new FretPosition[midiPitches.Length];
        var usedStrings = new HashSet<int>();

        for (int i = 0; i < midiPitches.Length; i++)
        {
            var positions = GetPossiblePositions(midiPitches[i])
                .Where(p => !usedStrings.Contains(p.StringIndex))
                .ToList();

            if (positions.Count > 0)
            {
                // Pick lowest fret that's available
                var best = positions.MinBy(p => p.Fret);
                result[i] = best;
                usedStrings.Add(best.StringIndex);
            }
            else
            {
                // Can't play this note
                result[i] = new FretPosition(-1, -1);
            }
        }

        return result;
    }
}
