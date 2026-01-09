#nullable enable
using System;
using FsCheck;
using FsCheck.Xunit;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class PitchUtilsPropertyTests
{
    /// <summary>
    /// Property: Converting MIDI to Hz and back should return the original MIDI value.
    /// </summary>
    [Property]
    public Property MidiToHzToMidi_RoundTrips()
    {
        return Prop.ForAll<int>(
            midi =>
            {
                // Arrange - constrain to valid MIDI range
                var validMidi = Math.Clamp(midi, 0, 127);

                // Act
                var hz = PitchUtils.MidiToHz(validMidi);
                var backToMidi = PitchUtils.HzToMidi(hz);

                // Assert - should round-trip exactly
                return backToMidi == validMidi;
            });
    }

    /// <summary>
    /// Property: Converting Hz to MIDI and back should return approximately the same Hz.
    /// </summary>
    [Property]
    public Property HzToMidiToHz_RoundTripsApproximately()
    {
        return Prop.ForAll<double>(
            hz =>
            {
                // Skip invalid values (NaN, Infinity)
                if (double.IsNaN(hz) || double.IsInfinity(hz))
                    return true;

                // Arrange - constrain to reasonable frequency range
                var validHz = Math.Clamp(hz, 20.0, 20000.0);

                // Act
                var midi = PitchUtils.HzToMidi(validHz);
                var backToHz = PitchUtils.MidiToHz(midi);

                // Assert - should be within one semitone (due to rounding)
                var ratio = backToHz / validHz;
                return ratio >= Math.Pow(2, -1.0 / 12.0) && ratio <= Math.Pow(2, 1.0 / 12.0);
            });
    }

    /// <summary>
    /// Property: Higher MIDI numbers should always produce higher frequencies.
    /// </summary>
    [Property]
    public Property HigherMidi_ProducesHigherFrequency()
    {
        return Prop.ForAll<int, int>(
            (midi1, midi2) =>
            {
                // Arrange
                var m1 = Math.Clamp(midi1, 0, 126);
                var m2 = Math.Clamp(midi2, 0, 126);

                if (m1 == m2) return true;

                var lower = Math.Min(m1, m2);
                var higher = Math.Max(m1, m2);

                // Act
                var hz1 = PitchUtils.MidiToHz(lower);
                var hz2 = PitchUtils.MidiToHz(higher);

                // Assert
                return hz2 > hz1;
            });
    }

    /// <summary>
    /// Property: One octave up should double the frequency.
    /// </summary>
    [Property]
    public Property OctaveUp_DoublesFrequency()
    {
        return Prop.ForAll<int>(
            midi =>
            {
                // Arrange - ensure we can go up an octave
                var validMidi = Math.Clamp(midi, 0, 115); // 127 - 12 = 115

                // Act
                var hz1 = PitchUtils.MidiToHz(validMidi);
                var hz2 = PitchUtils.MidiToHz(validMidi + 12);

                // Assert - octave should be 2:1 ratio
                var ratio = hz2 / hz1;
                return Math.Abs(ratio - 2.0) < 0.001;
            });
    }

    /// <summary>
    /// Property: A440 (MIDI 69) should always map to 440Hz.
    /// </summary>
    [Fact]
    public void A440_IsAlwaysMidi69()
    {
        // Act
        var hz = PitchUtils.MidiToHz(69);
        var midi = PitchUtils.HzToMidi(440.0);

        // Assert
        hz.Should().BeApproximately(440.0, 0.001);
        midi.Should().Be(69);
    }
}
