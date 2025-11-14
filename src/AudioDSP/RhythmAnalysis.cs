#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace AudioDSP;

/// <summary>
/// Represents a detected tempo with confidence.
/// </summary>
public readonly record struct Tempo(double Bpm, float Confidence);

/// <summary>
/// Represents a musical time signature.
/// </summary>
public readonly record struct TimeSignature(int BeatsPerMeasure, int BeatUnit)
{
    /// <summary>Common 4/4 time signature</summary>
    public static readonly TimeSignature FourFour = new(4, 4);

    /// <summary>Common 3/4 time signature</summary>
    public static readonly TimeSignature ThreeFour = new(3, 4);

    /// <summary>Common 6/8 time signature</summary>
    public static readonly TimeSignature SixEight = new(6, 8);

    public override string ToString() => $"{BeatsPerMeasure}/{BeatUnit}";
}

/// <summary>
/// Represents a quantized note duration in musical terms.
/// </summary>
public enum NoteDuration
{
    Sixteenth,      // 1/16 note
    Eighth,         // 1/8 note
    Quarter,        // 1/4 note
    Half,           // 1/2 note
    Whole,          // Whole note
    DottedEighth,   // Dotted 1/8 note
    DottedQuarter,  // Dotted 1/4 note
    DottedHalf      // Dotted 1/2 note
}

/// <summary>
/// Tempo detector that estimates BPM from onset times.
/// </summary>
public interface ITempoDetector
{
    /// <summary>
    /// Estimates tempo (BPM) from a list of onset times.
    /// </summary>
    Tempo DetectTempo(IReadOnlyList<Onset> onsets);
}

/// <summary>
/// Tempo detector using onset interval analysis and auto-correlation.
/// </summary>
public sealed class OnsetIntervalTempoDetector : ITempoDetector
{
    private const double MinBpm = 60.0;
    private const double MaxBpm = 200.0;
    private const int NumBins = 280; // 2 BPM resolution: (200-60)/0.5 = 280

    public Tempo DetectTempo(IReadOnlyList<Onset> onsets)
    {
        if (onsets == null) throw new ArgumentNullException(nameof(onsets));

        if (onsets.Count < 2)
            return new Tempo(120.0, 0.0f); // Default to 120 BPM with zero confidence

        // Calculate all inter-onset intervals (IOIs)
        var intervals = new List<double>();
        for (int i = 1; i < onsets.Count; i++)
        {
            double interval = onsets[i].TimeSeconds - onsets[i - 1].TimeSeconds;
            if (interval > 0)
                intervals.Add(interval);
        }

        if (intervals.Count == 0)
            return new Tempo(120.0, 0.0f);

        // Build histogram of intervals mapped to BPM
        var histogram = new double[NumBins];
        var bpmValues = new double[NumBins];

        for (int i = 0; i < NumBins; i++)
        {
            bpmValues[i] = MinBpm + (i * (MaxBpm - MinBpm) / NumBins);
        }

        // For each interval, vote for corresponding BPM and its multiples/divisions
        foreach (var interval in intervals)
        {
            // BPM = 60 / interval_in_seconds
            double bpm = 60.0 / interval;

            // Vote for this BPM and its octaves (half/double)
            VoteForBpm(histogram, bpmValues, bpm, 1.0);
            VoteForBpm(histogram, bpmValues, bpm * 2.0, 0.5); // Double time
            VoteForBpm(histogram, bpmValues, bpm / 2.0, 0.5); // Half time
        }

        // Find peak in histogram
        int peakIndex = 0;
        double maxVotes = histogram[0];

        for (int i = 1; i < NumBins; i++)
        {
            if (histogram[i] > maxVotes)
            {
                maxVotes = histogram[i];
                peakIndex = i;
            }
        }

        double detectedBpm = bpmValues[peakIndex];

        // Calculate confidence based on peak prominence
        double totalVotes = histogram.Sum();
        float confidence = totalVotes > 0 ? (float)(maxVotes / totalVotes) : 0.0f;

        return new Tempo(detectedBpm, confidence);
    }

    /// <summary>
    /// Votes for a BPM value in the histogram with Gaussian weighting.
    /// </summary>
    private void VoteForBpm(double[] histogram, double[] bpmValues, double targetBpm, double weight)
    {
        if (targetBpm < MinBpm || targetBpm > MaxBpm)
            return;

        // Gaussian standard deviation (allows some spread around the exact BPM)
        const double sigma = 2.0;

        for (int i = 0; i < histogram.Length; i++)
        {
            double diff = bpmValues[i] - targetBpm;
            double gaussianWeight = Math.Exp(-(diff * diff) / (2.0 * sigma * sigma));
            histogram[i] += weight * gaussianWeight;
        }
    }
}

/// <summary>
/// Beat tracker that generates a grid of beat times.
/// </summary>
public sealed class BeatTracker
{
    private readonly Tempo _tempo;
    private readonly TimeSignature _timeSignature;

    public BeatTracker(Tempo tempo, TimeSignature timeSignature)
    {
        _tempo = tempo;
        _timeSignature = timeSignature;
    }

    /// <summary>
    /// Generates beat times starting from the first onset.
    /// </summary>
    public IReadOnlyList<double> GenerateBeatGrid(IReadOnlyList<Onset> onsets, double durationSeconds)
    {
        if (onsets == null) throw new ArgumentNullException(nameof(onsets));
        if (durationSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(durationSeconds));

        if (onsets.Count == 0 || _tempo.Bpm <= 0)
            return Array.Empty<double>();

        // Beat period in seconds
        double beatPeriod = 60.0 / _tempo.Bpm;

        // Start from first onset
        double startTime = onsets[0].TimeSeconds;

        var beats = new List<double>();
        double currentTime = startTime;

        while (currentTime <= durationSeconds)
        {
            beats.Add(currentTime);
            currentTime += beatPeriod;
        }

        return beats;
    }

    /// <summary>
    /// Aligns an onset to the nearest beat in the grid.
    /// </summary>
    public double SnapToGrid(double time, IReadOnlyList<double> beatGrid)
    {
        if (beatGrid == null) throw new ArgumentNullException(nameof(beatGrid));
        if (beatGrid.Count == 0) return time;

        // Find nearest beat
        double minDistance = double.MaxValue;
        double nearestBeat = beatGrid[0];

        foreach (var beat in beatGrid)
        {
            double distance = Math.Abs(time - beat);
            if (distance < minDistance)
            {
                minDistance = distance;
                nearestBeat = beat;
            }
        }

        return nearestBeat;
    }
}

/// <summary>
/// Quantizes note timings to musical subdivisions.
/// </summary>
public sealed class NoteQuantizer
{
    private readonly Tempo _tempo;
    private readonly TimeSignature _timeSignature;

    public NoteQuantizer(Tempo tempo, TimeSignature timeSignature)
    {
        _tempo = tempo;
        _timeSignature = timeSignature;
    }

    /// <summary>
    /// Quantizes a time value to the nearest musical subdivision.
    /// </summary>
    public double QuantizeTime(double timeSeconds, IReadOnlyList<double> beatGrid)
    {
        if (beatGrid == null) throw new ArgumentNullException(nameof(beatGrid));
        if (beatGrid.Count == 0) return timeSeconds;

        // Find the beat this time falls within
        double beatPeriod = 60.0 / _tempo.Bpm;

        // Define subdivision grid (16th notes)
        double subdivisionPeriod = beatPeriod / 4.0; // 16th note

        // Find nearest subdivision
        double quantizedTime = Math.Round(timeSeconds / subdivisionPeriod) * subdivisionPeriod;

        return quantizedTime;
    }

    /// <summary>
    /// Quantizes a duration to the nearest standard note duration.
    /// </summary>
    public (NoteDuration duration, double quantizedSeconds) QuantizeDuration(double durationSeconds)
    {
        if (durationSeconds <= 0)
            return (NoteDuration.Sixteenth, 0.0);

        double beatPeriod = 60.0 / _tempo.Bpm;

        // Map to standard note durations
        var durations = new[]
        {
            (NoteDuration.Sixteenth, beatPeriod / 4.0),
            (NoteDuration.Eighth, beatPeriod / 2.0),
            (NoteDuration.DottedEighth, beatPeriod * 0.75),
            (NoteDuration.Quarter, beatPeriod),
            (NoteDuration.DottedQuarter, beatPeriod * 1.5),
            (NoteDuration.Half, beatPeriod * 2.0),
            (NoteDuration.DottedHalf, beatPeriod * 3.0),
            (NoteDuration.Whole, beatPeriod * 4.0)
        };

        // Find closest match
        NoteDuration bestDuration = NoteDuration.Quarter;
        double bestSeconds = beatPeriod;
        double minDiff = Math.Abs(durationSeconds - beatPeriod);

        foreach (var (duration, seconds) in durations)
        {
            double diff = Math.Abs(durationSeconds - seconds);
            if (diff < minDiff)
            {
                minDiff = diff;
                bestDuration = duration;
                bestSeconds = seconds;
            }
        }

        return (bestDuration, bestSeconds);
    }

    /// <summary>
    /// Gets the position of a time within a measure (0.0 to 1.0).
    /// </summary>
    public double GetPositionInMeasure(double timeSeconds, IReadOnlyList<double> beatGrid)
    {
        if (beatGrid == null || beatGrid.Count == 0)
            return 0.0;

        double beatPeriod = 60.0 / _tempo.Bpm;
        double measureDuration = beatPeriod * _timeSignature.BeatsPerMeasure;

        // Find which measure we're in
        double timeFromStart = timeSeconds - beatGrid[0];
        double positionInMeasure = (timeFromStart % measureDuration) / measureDuration;

        return positionInMeasure;
    }
}
