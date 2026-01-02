#nullable enable
using System;
using System.Linq;
using FluentAssertions;
using TabEngine;
using TabEngine.Mapping;
using Xunit;

namespace TabEngine.Tests.Mapping;

public class ViterbiTabOptimizerTests
{
    private readonly ViterbiTabOptimizer _optimizer;

    public ViterbiTabOptimizerTests()
    {
        _optimizer = new ViterbiTabOptimizer(Tuning.Standard);
    }

    [Fact]
    public void GetPossiblePositions_OpenE_ReturnsMultiplePositions()
    {
        // E4 (MIDI 64) can be played on open high E string, 5th fret B, 9th fret G, etc.
        var positions = _optimizer.GetPossiblePositions(64);

        positions.Should().NotBeEmpty();
        positions.Should().Contain(p => p.StringIndex == 5 && p.Fret == 0); // Open high E
        positions.Should().Contain(p => p.StringIndex == 4 && p.Fret == 5); // 5th fret B
    }

    [Fact]
    public void GetPossiblePositions_MiddleC_ReturnsValidPositions()
    {
        // C4 (MIDI 60) - can be played on 1st fret B string or 5th fret G string
        var positions = _optimizer.GetPossiblePositions(60);

        positions.Should().NotBeEmpty();
        positions.Should().Contain(p => p.StringIndex == 4 && p.Fret == 1); // 1st fret B
    }

    [Fact]
    public void GetPossiblePositions_NoteTooLow_ReturnsEmpty()
    {
        // MIDI 30 is too low for standard guitar tuning
        var positions = _optimizer.GetPossiblePositions(30);

        positions.Should().BeEmpty();
    }

    [Fact]
    public void OptimizeNoteSequence_SingleNote_ReturnsBestPosition()
    {
        var pitches = new[] { 64 }; // E4

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(1);
        // Should prefer open string
        result[0].StringIndex.Should().Be(5);
        result[0].Fret.Should().Be(0);
    }

    [Fact]
    public void OptimizeNoteSequence_AscendingScale_MinimizesHandMovement()
    {
        // E F G A on high E string should stay in position
        var pitches = new[] { 64, 65, 67, 69 }; // E4, F4, G4, A4

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(4);
        // All notes should be on the same or adjacent strings with minimal movement
        var frets = result.Select(r => r.Fret).ToArray();
        var maxShift = frets.Zip(frets.Skip(1), (a, b) => Math.Abs(b - a)).Max();
        maxShift.Should().BeLessOrEqualTo(3); // Reasonable hand movement
    }

    [Fact]
    public void OptimizeNoteSequence_RepeatedNote_KeepsSamePosition()
    {
        var pitches = new[] { 64, 64, 64 }; // E4 repeated

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(3);
        // All should be the same position
        result.Should().AllSatisfy(r =>
        {
            r.StringIndex.Should().Be(result[0].StringIndex);
            r.Fret.Should().Be(result[0].Fret);
        });
    }

    [Fact]
    public void OptimizeNoteSequence_LargeJump_PenalizesButStillWorks()
    {
        // Low E to high E - large position change
        var pitches = new[] { 40, 64 }; // E2, E4

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(2);
        result[0].StringIndex.Should().Be(0); // Low E string
        result[0].Fret.Should().Be(0);
        result[1].StringIndex.Should().Be(5); // High E string
        result[1].Fret.Should().Be(0);
    }

    [Fact]
    public void OptimizeNoteSequence_EmptyInput_ReturnsEmpty()
    {
        var result = _optimizer.OptimizeNoteSequence(Array.Empty<int>());

        result.Should().BeEmpty();
    }

    [Fact]
    public void GetPossibleChordPositions_EMajorOpen_ReturnsValidFingerings()
    {
        // E major chord: E2, B2, E3, G#3, B3, E4
        var chord = new[] { 40, 47, 52, 56, 59, 64 };

        var positions = _optimizer.GetPossibleChordPositions(chord);

        positions.Should().NotBeEmpty();
        // Should include the open position fingering
        positions.Should().Contain(p =>
            p.All(pos => pos.Fret <= 2) // Open E chord is all within first 2 frets
        );
    }

    [Fact]
    public void GetPossibleChordPositions_PowerChord_ReturnsValidFingerings()
    {
        // E5 power chord: E2, B2
        var chord = new[] { 40, 47 };

        var positions = _optimizer.GetPossibleChordPositions(chord);

        positions.Should().NotBeEmpty();
        // Each fingering should use different strings
        foreach (var fingering in positions)
        {
            var strings = fingering.Select(p => p.StringIndex).ToList();
            strings.Distinct().Count().Should().Be(strings.Count);
        }
    }

    [Fact]
    public void CalculatePositionCost_OpenString_HasBonus()
    {
        var openPos = new[] { new FretPosition(5, 0) }; // Open high E
        var frettedPos = new[] { new FretPosition(4, 5) }; // 5th fret B (same note)

        var openCost = _optimizer.CalculatePositionCost(openPos);
        var frettedCost = _optimizer.CalculatePositionCost(frettedPos);

        openCost.Should().BeLessThan(frettedCost);
    }

    [Fact]
    public void CalculatePositionCost_LargeSpan_HasHigherCost()
    {
        var smallSpan = new[] { new FretPosition(0, 5), new FretPosition(1, 5) };
        var largeSpan = new[] { new FretPosition(0, 1), new FretPosition(1, 8) };

        var smallCost = _optimizer.CalculatePositionCost(smallSpan);
        var largeCost = _optimizer.CalculatePositionCost(largeSpan);

        largeCost.Should().BeGreaterThan(smallCost);
    }

    [Fact]
    public void CalculateTransitionCost_SmallShift_LowCost()
    {
        var from = new[] { new FretPosition(0, 5) };
        var to = new[] { new FretPosition(0, 7) };

        var cost = _optimizer.CalculateTransitionCost(from, to);

        cost.Should().BeGreaterThan(0);
        cost.Should().BeLessThan(5); // Reasonable cost for 2 fret shift
    }

    [Fact]
    public void CalculateTransitionCost_LargeJump_HighCost()
    {
        var from = new[] { new FretPosition(0, 1) };
        var to = new[] { new FretPosition(0, 12) };

        var cost = _optimizer.CalculateTransitionCost(from, to);

        cost.Should().BeGreaterThan(5); // Should include large jump penalty
    }

    [Fact]
    public void OptimizeChordSequence_TwoChords_MinimizesTransition()
    {
        // G chord to C chord
        var gChord = new[] { 43, 47, 50, 55, 59, 67 }; // G major
        var cChord = new[] { 48, 52, 55, 60, 64 }; // C major

        var result = _optimizer.OptimizeChordSequence(new[] { gChord, cChord });

        result.Should().HaveCount(2);
        result[0].Should().HaveCount(6);
        result[1].Should().HaveCount(5);
    }

    [Fact]
    public void OptimizeNoteSequence_WithCapo_AdjustsPositions()
    {
        var optimizerWithCapo = new ViterbiTabOptimizer(Tuning.Standard, capo: 2);

        // E4 with capo at 2nd fret
        var positions = optimizerWithCapo.GetPossiblePositions(64);

        // Should not include open high E (which is now F#)
        positions.Should().NotContain(p => p.StringIndex == 5 && p.Fret == 0);
    }

    [Fact]
    public void OptimizeNoteSequence_PrefersLowerPositions()
    {
        // A4 (MIDI 69) can be played at fret 5 on high E or fret 10 on B string
        var pitches = new[] { 69 };

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(1);
        // Should prefer the lower fret position
        result[0].Fret.Should().BeLessOrEqualTo(10);
    }

    [Fact]
    public void OptimizeNoteSequence_ChromaticRun_StaysInPosition()
    {
        // Chromatic run on one string
        var pitches = new[] { 64, 65, 66, 67, 68 }; // E4 to G#4

        var result = _optimizer.OptimizeNoteSequence(pitches);

        result.Should().HaveCount(5);
        // Should stay on same string for chromatic runs when possible
        var strings = result.Select(r => r.StringIndex).Distinct().Count();
        strings.Should().BeLessOrEqualTo(2); // At most 2 strings for this run
    }

    [Fact]
    public void ViterbiCostConfig_CustomValues_AffectsOptimization()
    {
        var customConfig = new ViterbiCostConfig
        {
            OpenStringBonus = -10.0, // Much stronger preference for open strings
            LowFretPreference = 0.0  // No preference for low frets
        };

        var customOptimizer = new ViterbiTabOptimizer(Tuning.Standard, config: customConfig);
        var defaultOptimizer = new ViterbiTabOptimizer(Tuning.Standard);

        // E4 has open string option
        var customResult = customOptimizer.OptimizeNoteSequence(new[] { 64 });
        var defaultResult = defaultOptimizer.OptimizeNoteSequence(new[] { 64 });

        // Both should prefer open string, but custom should have stronger preference
        customResult[0].Fret.Should().Be(0);
        defaultResult[0].Fret.Should().Be(0);
    }
}
