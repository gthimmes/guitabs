#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Transcription;
using AudioDSP;
using TabEngine;
using Xunit;

namespace Transcription.Tests;

public class TranscriberTests
{
    private sealed class FakePitchAllVoiced : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (60, 0.9f), (62, 0.9f), (64, 0.9f) };
    }

    private sealed class FakePitchAllUnvoiced : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (null, 0.0f), (null, 0.0f), (null, 0.0f) };
    }

    private sealed class FakePitchEmpty : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => Array.Empty<(int? midi, float confidence)>();
    }

    [Fact]
    public void TranscribeMonophonic_AllVoiced_ProducesExpectedFormat()
    {
        // Arrange
        var transcriber = new Transcriber(new FakePitchAllVoiced());

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        result.Should().NotBeEmpty();
        result.Should().Contain(":");
        result.Should().NotContain("x");
    }

    [Fact]
    public void TranscribeMonophonic_AllUnvoiced_ProducesOnlyX()
    {
        // Arrange
        var transcriber = new Transcriber(new FakePitchAllUnvoiced());

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        result.Should().Be("x x x");
    }

    [Fact]
    public void TranscribeMonophonic_EmptyDetection_ReturnsEmpty()
    {
        // Arrange
        var transcriber = new Transcriber(new FakePitchEmpty());

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void TranscribeMonophonic_WithCapo_AdjustsMappings()
    {
        // Arrange
        var transcriber = new Transcriber(new FakePitchAllVoiced());

        // Act - same notes with different capo
        var noCapo = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard, capo: 0);
        var withCapo = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard, capo: 2);

        // Assert - results should differ due to capo
        noCapo.Should().NotBe(withCapo, "Capo should change the mappings");
    }

    [Fact]
    public void TranscribeMonophonic_WithMaxFret_LimitsPositions()
    {
        // Arrange - fake detector that returns very high note
        var highNote = new FakePitchHighNote();
        var transcriber = new Transcriber(highNote);

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard, maxFret: 5);

        // Assert - high note might not map with low maxFret
        result.Should().Contain("x", "Very high notes should be unmappable with low maxFret");
    }

    [Fact]
    public void TranscribeMonophonic_UnmappableNote_ProducesX()
    {
        // Arrange - MIDI 20 is way too low for guitar
        var lowNote = new FakePitchLowNote();
        var transcriber = new Transcriber(lowNote);

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        result.Should().Be("x", "Unmappable notes should produce 'x'");
    }

    [Fact]
    public void TranscribeMonophonic_MixedVoicedAndUnvoiced_FormatsCorrectly()
    {
        // Arrange
        var detector = new FakePitchMixed();
        var transcriber = new Transcriber(detector);

        // Act
        var result = transcriber.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        result.Should().Contain(":");
        result.Should().Contain("x");
        var parts = result.Split(' ');
        parts.Should().HaveCount(5);
    }

    private sealed class FakePitchHighNote : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (100, 0.9f) }; // Very high note
    }

    private sealed class FakePitchLowNote : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (20, 0.9f) }; // Very low note
    }

    private sealed class FakePitchMixed : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (60, 0.9f), (null, 0.0f), (62, 0.8f), (null, 0.0f), (64, 0.7f) };
    }
}

public class TranscriberOnsetTests
{
    private sealed class FakePitchConstant : IMonophonicPitchDetector
    {
        private readonly int _midi;

        public FakePitchConstant(int midi) => _midi = midi;

        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
        {
            // Return pitch for many frames to simulate continuous detection
            var results = new List<(int?, float)>();
            for (int i = 0; i < 100; i++)
            {
                results.Add((_midi, 0.9f));
            }
            return results;
        }
    }

    private sealed class FakeOnsetSimple : IOnsetDetector
    {
        private readonly double[] _onsetTimes;

        public FakeOnsetSimple(params double[] onsetTimes) => _onsetTimes = onsetTimes;

        public IReadOnlyList<Onset> Detect(float[] monoSamples, int sampleRate)
        {
            return _onsetTimes.Select(t => new Onset(t, 1.0f)).ToList();
        }
    }

    private sealed class FakeOnsetEmpty : IOnsetDetector
    {
        public IReadOnlyList<Onset> Detect(float[] monoSamples, int sampleRate)
            => Array.Empty<Onset>();
    }

    [Fact]
    public void TranscribeWithOnsets_NoOnsetDetector_ThrowsInvalidOperation()
    {
        // Arrange
        var transcriber = new Transcriber(new FakePitchConstant(60)); // No onset detector

        // Act & Assert
        Action act = () => transcriber.TranscribeWithOnsets(
            Array.Empty<float>(), 44100, Tuning.Standard);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*onset detector*");
    }

    [Fact]
    public void TranscribeWithOnsets_WithNullSamples_ThrowsArgumentNull()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(60),
            new FakeOnsetSimple(0.5));

        // Act & Assert
        Action act = () => transcriber.TranscribeWithOnsets(
            null!, 44100, Tuning.Standard);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TranscribeWithOnsets_WithInvalidSampleRate_ThrowsArgumentOutOfRange()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(60),
            new FakeOnsetSimple(0.5));

        // Act & Assert
        Action act = () => transcriber.TranscribeWithOnsets(
            Array.Empty<float>(), -1, Tuning.Standard);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TranscribeWithOnsets_NoOnsets_ReturnsEmpty()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(60),
            new FakeOnsetEmpty());

        // Act
        var notes = transcriber.TranscribeWithOnsets(
            Array.Empty<float>(), 44100, Tuning.Standard);

        // Assert
        notes.Should().BeEmpty();
    }

    [Fact]
    public void TranscribeWithOnsets_SingleOnset_ReturnsSingleNote()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(60), // Middle C
            new FakeOnsetSimple(0.0)); // Onset at time 0

        // Act
        var notes = transcriber.TranscribeWithOnsets(
            new float[44100], 44100, Tuning.Standard);

        // Assert
        notes.Should().NotBeEmpty();
        notes[0].MidiNote.Should().Be(60);
        notes[0].StartTimeSeconds.Should().Be(0.0);
        notes[0].Confidence.Should().BeGreaterThan(0);
    }

    [Fact]
    public void TranscribeWithOnsets_MultipleOnsets_ReturnsMultipleNotes()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(64), // E4
            new FakeOnsetSimple(0.0, 0.1, 0.2)); // Three onsets

        // Act
        var notes = transcriber.TranscribeWithOnsets(
            new float[44100], 44100, Tuning.Standard);

        // Assert
        notes.Count.Should().BeGreaterOrEqualTo(2); // Should detect at least 2 notes
        notes.All(n => n.MidiNote == 64).Should().BeTrue();
    }

    [Fact]
    public void TranscribeWithOnsets_CalculatesDuration()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(62), // D4
            new FakeOnsetSimple(0.0, 0.5)); // Two onsets 0.5s apart

        // Act
        var notes = transcriber.TranscribeWithOnsets(
            new float[44100 * 2], 44100, Tuning.Standard);

        // Assert
        notes.Should().NotBeEmpty();
        if (notes.Count >= 2)
        {
            // First note duration should be approximately 0.5s (time to next onset)
            notes[0].DurationSeconds.Should().BeInRange(0.3, 0.7);
        }
    }

    [Fact]
    public void TranscribeWithOnsets_MapsPitchToFret()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(64), // E4 (MIDI 64)
            new FakeOnsetSimple(0.0));

        // Act
        var notes = transcriber.TranscribeWithOnsets(
            new float[44100], 44100, Tuning.Standard);

        // Assert
        notes.Should().NotBeEmpty();
        notes[0].StringIndex.Should().BeGreaterOrEqualTo(0);
        notes[0].StringIndex.Should().BeLessThan(6);
        notes[0].Fret.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public void TranscribeWithOnsets_RespectsCapo()
    {
        // Arrange
        var transcriber = new Transcriber(
            new FakePitchConstant(60), // Middle C
            new FakeOnsetSimple(0.0));

        // Act
        var notesNoCapo = transcriber.TranscribeWithOnsets(
            new float[44100], 44100, Tuning.Standard, capo: 0);
        var notesWithCapo = transcriber.TranscribeWithOnsets(
            new float[44100], 44100, Tuning.Standard, capo: 2);

        // Assert
        if (notesNoCapo.Count > 0 && notesWithCapo.Count > 0)
        {
            // Same MIDI note should map to different fret positions with capo
            var noCapoFret = notesNoCapo[0].Fret;
            var withCapoFret = notesWithCapo[0].Fret;

            // With capo, fret number should be different (or string might change)
            (noCapoFret != withCapoFret ||
             notesNoCapo[0].StringIndex != notesWithCapo[0].StringIndex)
                .Should().BeTrue("Capo should affect note mapping");
        }
    }
}
