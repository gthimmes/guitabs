#nullable enable
using System;
using System.Linq;
using FsCheck;
using FsCheck.Xunit;
using FluentAssertions;
using TabEngine;
using TabEngine.Mapping;
using Xunit;

namespace TabEngine.Tests;

public class NoteMapperPropertyTests
{
    /// <summary>
    /// Property: Mapping a MIDI note should always return a fret within the valid range [0, maxFret].
    /// </summary>
    [Property]
    public Property MappedFret_IsWithinMaxFretRange()
    {
        return Prop.ForAll<int, int, int>(
            (midi, capo, maxFret) =>
            {
                // Arrange - constrain inputs to valid ranges
                var validMidi = Math.Clamp(midi, 0, 127);
                var validCapo = Math.Clamp(capo, 0, 12);
                var validMaxFret = Math.Clamp(maxFret, 0, 24);
                var tuning = Tuning.Standard;

                // Act
                var result = NoteMapper.TryMapPitch(validMidi, validCapo, validMaxFret, tuning.OpenStringMidi);

                // Assert
                return result == null || (result.Value.fret >= 0 && result.Value.fret <= validMaxFret);
            });
    }

    /// <summary>
    /// Property: Mapping a MIDI note should return a valid string index within the tuning's range.
    /// </summary>
    [Property]
    public Property MappedString_IsWithinTuningRange()
    {
        return Prop.ForAll<int>(
            midi =>
            {
                // Arrange
                var validMidi = Math.Clamp(midi, 0, 127);
                var tuning = Tuning.Standard;

                // Act
                var result = NoteMapper.TryMapPitch(validMidi, 0, 20, tuning.OpenStringMidi);

                // Assert
                return result == null || (result.Value.stringIndex >= 0 && result.Value.stringIndex < tuning.OpenStringMidi.Length);
            });
    }

    /// <summary>
    /// Property: If a note is mapped, the reverse calculation (openString + capo + fret) should equal the original MIDI.
    /// </summary>
    [Property]
    public Property MappedNote_ReversesToOriginalMidi()
    {
        return Prop.ForAll<int>(
            midi =>
            {
                // Arrange
                var validMidi = Math.Clamp(midi, 0, 127);
                var tuning = Tuning.Standard;
                var capo = 0;
                var maxFret = 20;

                // Act
                var result = NoteMapper.TryMapPitch(validMidi, capo, maxFret, tuning.OpenStringMidi);

                // Assert - if mapped, verify reverse calculation
                if (result == null)
                    return true; // Can't map - that's valid

                var (stringIndex, fret) = result.Value;
                var reversedMidi = tuning.OpenStringMidi[stringIndex] + capo + fret;
                return reversedMidi == validMidi;
            });
    }

    /// <summary>
    /// Property: Higher capo values should result in higher fret positions or no mapping.
    /// </summary>
    [Property]
    public Property HigherCapo_ResultsInLowerFretOrNoMapping()
    {
        return Prop.ForAll<int, int>(
            (midi, capo) =>
            {
                // Arrange
                var validMidi = Math.Clamp(midi, 40, 100); // Guitar range
                var capo1 = Math.Clamp(capo, 0, 5);
                var capo2 = capo1 + 1;
                var tuning = Tuning.Standard;
                var maxFret = 20;

                // Act
                var result1 = NoteMapper.TryMapPitch(validMidi, capo1, maxFret, tuning.OpenStringMidi);
                var result2 = NoteMapper.TryMapPitch(validMidi, capo2, maxFret, tuning.OpenStringMidi);

                // Assert - higher capo means same note requires lower fret (or can't be played)
                if (result1 == null || result2 == null)
                    return true;

                // If same string, fret should be lower with higher capo
                if (result1.Value.stringIndex == result2.Value.stringIndex)
                    return result2.Value.fret < result1.Value.fret;

                return true; // Different strings, can't compare
            });
    }

    /// <summary>
    /// Property: Notes below the lowest open string cannot be mapped.
    /// </summary>
    [Property]
    public Property NotesBelowLowestOpenString_CannotBeMapped()
    {
        return Prop.ForAll<int>(
            midi =>
            {
                // Arrange
                var tuning = Tuning.Standard;
                var lowestNote = tuning.OpenStringMidi.Min();
                var validMidi = Math.Clamp(midi, 0, lowestNote - 1);

                // Act
                var result = NoteMapper.TryMapPitch(validMidi, 0, 20, tuning.OpenStringMidi);

                // Assert
                return result == null;
            });
    }
}
