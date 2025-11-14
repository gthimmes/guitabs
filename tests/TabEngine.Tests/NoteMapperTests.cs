
#nullable enable
using System;
using FluentAssertions;
using TabEngine;
using TabEngine.Mapping;
using Xunit;

public class NoteMapperTests
{
    [Fact]
    public void Maps_middle_c_to_B_string_fret_1_in_standard()
    {
        // Open string MIDI (low->high): E2 A2 D3 G3 B3 E4
        var std = Tuning.Standard.OpenStringMidi;
        // Middle C = C4 = MIDI 60; B3=59 => fret 1 on the B string (index 4).
        var mapped = NoteMapper.TryMapPitch(60, capo: 0, maxFret: 20, openStringsLowToHigh: std);
        mapped.Should().NotBeNull();
        mapped!.Value.stringIndex.Should().Be(4);
        mapped!.Value.fret.Should().Be(1);
    }

    [Fact]
    public void Maps_OpenString_ToFretZero()
    {
        // Arrange - MIDI 64 is high E string (open)
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(64, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().NotBeNull();
        result!.Value.stringIndex.Should().Be(5, "High E is the last string (index 5)");
        result.Value.fret.Should().Be(0, "Open string should be fret 0");
    }

    [Fact]
    public void Maps_WithCapo_AdjustsFretPosition()
    {
        // Arrange - MIDI 60 with capo at fret 2
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(60, capo: 2, maxFret: 20, tuning.OpenStringMidi);

        // Assert
        result.Should().NotBeNull();
        // Verify the math: openString[stringIndex] + capo + fret == midi
        var (stringIndex, fret) = result!.Value;
        var calculatedMidi = tuning.OpenStringMidi[stringIndex] + 2 + fret;
        calculatedMidi.Should().Be(60);
    }

    [Fact]
    public void NoteMapped_PreferHigherString()
    {
        // Arrange - MIDI 64 can be played on high E (64+0) or B string (59+5)
        // Should prefer the higher string (higher index in array)
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(64, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().NotBeNull();
        result!.Value.stringIndex.Should().Be(5, "Should prefer high E string (index 5)");
        result.Value.fret.Should().Be(0);
    }

    [Fact]
    public void NoteMapped_ExceedingMaxFret_ReturnsNull()
    {
        // Arrange - MIDI 100 is very high, would require > 20 frets
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(100, 0, maxFret: 20, tuning.OpenStringMidi);

        // Assert
        result.Should().BeNull("MIDI 100 cannot be played within 20 frets on standard tuning");
    }

    [Fact]
    public void NoteMapped_BelowLowestString_ReturnsNull()
    {
        // Arrange - MIDI 30 is below low E (40)
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(30, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().BeNull("MIDI 30 is below the lowest string");
    }

    [Fact]
    public void NoteMapped_NegativeMidi_ReturnsNull()
    {
        // Arrange
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(-1, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().BeNull("Negative MIDI numbers are invalid");
    }

    [Fact]
    public void NoteMapped_Midi128OrHigher_ReturnsNull()
    {
        // Arrange - MIDI only goes 0-127
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(128, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().BeNull("MIDI 128 is out of valid range (0-127)");
    }

    [Fact]
    public void NoteMapped_NegativeCapo_StillWorks()
    {
        // Arrange - negative capo shouldn't crash
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(60, capo: -5, maxFret: 20, tuning.OpenStringMidi);

        // Assert - should either work or return null, but not crash
        result.Should().NotBeNull();
    }

    [Fact]
    public void NoteMapped_NegativeFret_NeverReturned()
    {
        // Arrange - try various scenarios
        var tuning = Tuning.Standard;

        // Act & Assert - ensure fret is never negative
        for (int midi = 40; midi < 90; midi++)
        {
            for (int capo = 0; capo <= 12; capo++)
            {
                var result = NoteMapper.TryMapPitch(midi, capo, 20, tuning.OpenStringMidi);
                if (result.HasValue)
                {
                    result.Value.fret.Should().BeGreaterThanOrEqualTo(0,
                        $"Fret should never be negative for MIDI {midi}, capo {capo}");
                }
            }
        }
    }

    [Fact]
    public void NoteMapped_EmptyTuning_ReturnsNull()
    {
        // Arrange
        var emptyTuning = Array.Empty<int>();

        // Act
        var result = NoteMapper.TryMapPitch(60, 0, 20, emptyTuning);

        // Assert
        result.Should().BeNull("Empty tuning has no strings to map to");
    }

    [Fact]
    public void NoteMapped_AllStringsInRange_SelectsOptimal()
    {
        // Arrange - MIDI 67 (G4) can be played on multiple strings
        // High E (64) + 3 frets <- should choose this (highest string)
        var tuning = Tuning.Standard;

        // Act
        var result = NoteMapper.TryMapPitch(67, 0, 20, tuning.OpenStringMidi);

        // Assert
        result.Should().NotBeNull();
        result!.Value.stringIndex.Should().Be(5, "Should prefer high E string");
        result.Value.fret.Should().Be(3);
    }

    [Fact]
    public void NoteMapped_MaxFretZero_OnlyOpenStrings()
    {
        // Arrange - maxFret=0 means only open strings allowed
        var tuning = Tuning.Standard;

        // Act - try to map MIDI 65 (one fret above high E)
        var result = NoteMapper.TryMapPitch(65, 0, maxFret: 0, tuning.OpenStringMidi);

        // Assert
        result.Should().BeNull("With maxFret=0, only open string notes can be mapped");

        // But open string should work
        var openResult = NoteMapper.TryMapPitch(64, 0, maxFret: 0, tuning.OpenStringMidi);
        openResult.Should().NotBeNull();
    }
}
