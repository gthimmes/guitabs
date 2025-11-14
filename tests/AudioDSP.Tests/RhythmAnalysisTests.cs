#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class TempoDetectorTests
{
    [Fact]
    public void DetectTempo_ThrowsOnNullOnsets()
    {
        var detector = new OnsetIntervalTempoDetector();
        Action act = () => detector.DetectTempo(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void DetectTempo_EmptyOnsets_ReturnsDefaultTempo()
    {
        var detector = new OnsetIntervalTempoDetector();
        var tempo = detector.DetectTempo(Array.Empty<Onset>());

        tempo.Bpm.Should().Be(120.0);
        tempo.Confidence.Should().Be(0.0f);
    }

    [Fact]
    public void DetectTempo_SingleOnset_ReturnsDefaultTempo()
    {
        var detector = new OnsetIntervalTempoDetector();
        var onsets = new[] { new Onset(0.0, 1.0f) };
        var tempo = detector.DetectTempo(onsets);

        tempo.Bpm.Should().Be(120.0);
        tempo.Confidence.Should().Be(0.0f);
    }

    [Fact]
    public void DetectTempo_RegularOnsets120Bpm_Detects120()
    {
        var detector = new OnsetIntervalTempoDetector();

        // 120 BPM = 0.5 seconds per beat
        var onsets = new List<Onset>();
        for (int i = 0; i < 10; i++)
        {
            onsets.Add(new Onset(i * 0.5, 1.0f));
        }

        var tempo = detector.DetectTempo(onsets);

        // Should detect around 120 BPM (allow some tolerance)
        tempo.Bpm.Should().BeInRange(115.0, 125.0);
        tempo.Confidence.Should().BeGreaterThan(0.0f);
    }

    [Fact]
    public void DetectTempo_RegularOnsets90Bpm_Detects90()
    {
        var detector = new OnsetIntervalTempoDetector();

        // 90 BPM = 0.6667 seconds per beat
        var onsets = new List<Onset>();
        for (int i = 0; i < 10; i++)
        {
            onsets.Add(new Onset(i * (60.0 / 90.0), 1.0f));
        }

        var tempo = detector.DetectTempo(onsets);

        // Should detect around 90 BPM
        tempo.Bpm.Should().BeInRange(85.0, 95.0);
        tempo.Confidence.Should().BeGreaterThan(0.0f);
    }

    [Fact]
    public void DetectTempo_RegularOnsets150Bpm_Detects150()
    {
        var detector = new OnsetIntervalTempoDetector();

        // 150 BPM = 0.4 seconds per beat
        var onsets = new List<Onset>();
        for (int i = 0; i < 10; i++)
        {
            onsets.Add(new Onset(i * 0.4, 1.0f));
        }

        var tempo = detector.DetectTempo(onsets);

        // Should detect around 150 BPM
        tempo.Bpm.Should().BeInRange(145.0, 155.0);
        tempo.Confidence.Should().BeGreaterThan(0.0f);
    }

    [Fact]
    public void DetectTempo_IrregularOnsets_StillReturnsValidTempo()
    {
        var detector = new OnsetIntervalTempoDetector();

        // Mix of intervals
        var onsets = new[]
        {
            new Onset(0.0, 1.0f),
            new Onset(0.5, 1.0f),
            new Onset(1.1, 1.0f),
            new Onset(1.6, 1.0f),
            new Onset(2.0, 1.0f)
        };

        var tempo = detector.DetectTempo(onsets);

        // Should return a reasonable tempo
        tempo.Bpm.Should().BeInRange(60.0, 200.0);
    }
}

public class BeatTrackerTests
{
    [Fact]
    public void GenerateBeatGrid_ThrowsOnNullOnsets()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        Action act = () => tracker.GenerateBeatGrid(null!, 10.0);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void GenerateBeatGrid_ThrowsOnInvalidDuration()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var onsets = new[] { new Onset(0.0, 1.0f) };
        Action act = () => tracker.GenerateBeatGrid(onsets, -1.0);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void GenerateBeatGrid_EmptyOnsets_ReturnsEmpty()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var beats = tracker.GenerateBeatGrid(Array.Empty<Onset>(), 10.0);
        beats.Should().BeEmpty();
    }

    [Fact]
    public void GenerateBeatGrid_120Bpm_GeneratesCorrectIntervals()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var onsets = new[] { new Onset(0.0, 1.0f) };

        var beats = tracker.GenerateBeatGrid(onsets, 3.0);

        // 120 BPM = 0.5s per beat
        beats.Should().NotBeEmpty();
        beats.Count.Should().BeGreaterOrEqualTo(5); // At least 0, 0.5, 1.0, 1.5, 2.0, 2.5

        // Check intervals
        for (int i = 1; i < beats.Count; i++)
        {
            double interval = beats[i] - beats[i - 1];
            interval.Should().BeApproximately(0.5, 0.01);
        }
    }

    [Fact]
    public void GenerateBeatGrid_90Bpm_GeneratesCorrectIntervals()
    {
        var tracker = new BeatTracker(new Tempo(90.0, 1.0f), TimeSignature.FourFour);
        var onsets = new[] { new Onset(0.0, 1.0f) };

        var beats = tracker.GenerateBeatGrid(onsets, 3.0);

        // 90 BPM = 0.6667s per beat
        beats.Should().NotBeEmpty();

        for (int i = 1; i < beats.Count; i++)
        {
            double interval = beats[i] - beats[i - 1];
            interval.Should().BeApproximately(60.0 / 90.0, 0.01);
        }
    }

    [Fact]
    public void SnapToGrid_ThrowsOnNullGrid()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        Action act = () => tracker.SnapToGrid(1.0, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SnapToGrid_EmptyGrid_ReturnsOriginalTime()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var snapped = tracker.SnapToGrid(1.234, Array.Empty<double>());
        snapped.Should().Be(1.234);
    }

    [Fact]
    public void SnapToGrid_SnapsToNearestBeat()
    {
        var tracker = new BeatTracker(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var grid = new[] { 0.0, 0.5, 1.0, 1.5, 2.0 };

        tracker.SnapToGrid(0.23, grid).Should().BeApproximately(0.0, 0.01);
        tracker.SnapToGrid(0.48, grid).Should().BeApproximately(0.5, 0.01);
        tracker.SnapToGrid(0.76, grid).Should().BeApproximately(1.0, 0.01);
        tracker.SnapToGrid(1.24, grid).Should().BeApproximately(1.0, 0.01);
        tracker.SnapToGrid(1.26, grid).Should().BeApproximately(1.5, 0.01);
    }
}

public class NoteQuantizerTests
{
    [Fact]
    public void QuantizeTime_ThrowsOnNullGrid()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        Action act = () => quantizer.QuantizeTime(1.0, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void QuantizeTime_EmptyGrid_ReturnsOriginalTime()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var quantized = quantizer.QuantizeTime(1.234, Array.Empty<double>());
        quantized.Should().Be(1.234);
    }

    [Fact]
    public void QuantizeTime_QuantizesToNearestSixteenthNote()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var grid = new[] { 0.0, 0.5, 1.0, 1.5, 2.0 };

        // 120 BPM, 16th note = 0.125s
        // Time 0.13 should quantize to 0.125
        var quantized = quantizer.QuantizeTime(0.13, grid);
        quantized.Should().BeApproximately(0.125, 0.01);
    }

    [Fact]
    public void QuantizeDuration_ZeroDuration_ReturnsSixteenth()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var (duration, seconds) = quantizer.QuantizeDuration(0.0);

        duration.Should().Be(NoteDuration.Sixteenth);
        seconds.Should().Be(0.0);
    }

    [Fact]
    public void QuantizeDuration_ShortDuration_QuantizesToSixteenth()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);

        // 120 BPM, 16th note = 0.125s
        var (duration, seconds) = quantizer.QuantizeDuration(0.13);

        duration.Should().Be(NoteDuration.Sixteenth);
        seconds.Should().BeApproximately(0.125, 0.01);
    }

    [Fact]
    public void QuantizeDuration_MediumDuration_QuantizesToEighth()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);

        // 120 BPM, 8th note = 0.25s
        var (duration, seconds) = quantizer.QuantizeDuration(0.26);

        duration.Should().Be(NoteDuration.Eighth);
        seconds.Should().BeApproximately(0.25, 0.01);
    }

    [Fact]
    public void QuantizeDuration_QuarterNoteDuration_QuantizesToQuarter()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);

        // 120 BPM, quarter note = 0.5s
        var (duration, seconds) = quantizer.QuantizeDuration(0.51);

        duration.Should().Be(NoteDuration.Quarter);
        seconds.Should().BeApproximately(0.5, 0.01);
    }

    [Fact]
    public void QuantizeDuration_LongDuration_QuantizesToHalf()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);

        // 120 BPM, half note = 1.0s
        var (duration, seconds) = quantizer.QuantizeDuration(1.05);

        duration.Should().Be(NoteDuration.Half);
        seconds.Should().BeApproximately(1.0, 0.01);
    }

    [Fact]
    public void QuantizeDuration_DottedDuration_QuantizesToDotted()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);

        // 120 BPM, dotted quarter = 0.75s
        var (duration, seconds) = quantizer.QuantizeDuration(0.76);

        duration.Should().Be(NoteDuration.DottedQuarter);
        seconds.Should().BeApproximately(0.75, 0.01);
    }

    [Fact]
    public void GetPositionInMeasure_ReturnsCorrectPosition()
    {
        var quantizer = new NoteQuantizer(new Tempo(120.0, 1.0f), TimeSignature.FourFour);
        var grid = new[] { 0.0, 0.5, 1.0, 1.5, 2.0 };

        // 4/4 at 120 BPM: measure = 2.0s
        // Time 0.5 = 1/4 through measure
        var pos = quantizer.GetPositionInMeasure(0.5, grid);
        pos.Should().BeApproximately(0.25, 0.01);

        // Time 1.0 = 1/2 through measure
        pos = quantizer.GetPositionInMeasure(1.0, grid);
        pos.Should().BeApproximately(0.5, 0.01);
    }
}

public class TimeSignatureTests
{
    [Fact]
    public void TimeSignature_FourFour_HasCorrectValues()
    {
        var ts = TimeSignature.FourFour;
        ts.BeatsPerMeasure.Should().Be(4);
        ts.BeatUnit.Should().Be(4);
        ts.ToString().Should().Be("4/4");
    }

    [Fact]
    public void TimeSignature_ThreeFour_HasCorrectValues()
    {
        var ts = TimeSignature.ThreeFour;
        ts.BeatsPerMeasure.Should().Be(3);
        ts.BeatUnit.Should().Be(4);
        ts.ToString().Should().Be("3/4");
    }

    [Fact]
    public void TimeSignature_SixEight_HasCorrectValues()
    {
        var ts = TimeSignature.SixEight;
        ts.BeatsPerMeasure.Should().Be(6);
        ts.BeatUnit.Should().Be(8);
        ts.ToString().Should().Be("6/8");
    }

    [Fact]
    public void TimeSignature_Custom_WorksCorrectly()
    {
        var ts = new TimeSignature(5, 4);
        ts.BeatsPerMeasure.Should().Be(5);
        ts.BeatUnit.Should().Be(4);
        ts.ToString().Should().Be("5/4");
    }
}
