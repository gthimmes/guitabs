#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Transcription.PitchModulation;

/// <summary>
/// Types of pitch modulation effects.
/// </summary>
public enum ModulationType
{
    None = 0,
    Vibrato,        // Rapid oscillation around a pitch
    BendUp,         // Pitch bend upward
    BendDown,       // Pitch bend downward (pre-bend release)
    BendAndRelease, // Bend up then return to original pitch
    Slide           // Gradual pitch change between notes
}

/// <summary>
/// Represents detected pitch modulation for a note.
/// </summary>
public readonly record struct PitchModulationInfo(
    ModulationType Type,
    float BendSemitones,     // Amount of bend in semitones (0 for vibrato)
    float VibratoRate,       // Vibrato frequency in Hz (0 if not vibrato)
    float VibratoDepth,      // Vibrato depth in cents (0 if not vibrato)
    float[] PitchContour     // Raw pitch values over the note duration
);

/// <summary>
/// Detects pitch modulation (bends, vibrato, slides) from pitch contour data.
/// </summary>
public class PitchModulationDetector
{
    private readonly float _vibratoMinRate;    // Hz
    private readonly float _vibratoMaxRate;    // Hz
    private readonly float _vibratoMinDepth;   // Cents
    private readonly float _bendThreshold;     // Semitones
    private readonly float _frameRate;         // Frames per second

    /// <summary>
    /// Creates a pitch modulation detector with default settings.
    /// </summary>
    /// <param name="frameRate">The frame rate of the pitch contour data.</param>
    public PitchModulationDetector(float frameRate = 86.13f)
    {
        _frameRate = frameRate;
        _vibratoMinRate = 4.0f;   // Typical vibrato range: 4-8 Hz
        _vibratoMaxRate = 12.0f;
        _vibratoMinDepth = 10.0f; // At least 10 cents variation
        _bendThreshold = 0.3f;    // At least 0.3 semitones for a bend
    }

    /// <summary>
    /// Analyzes a pitch contour to detect modulation effects.
    /// </summary>
    /// <param name="pitchContour">Array of MIDI pitch values (can be fractional).</param>
    /// <param name="basePitch">The nominal MIDI pitch of the note.</param>
    /// <returns>Detected pitch modulation info.</returns>
    public PitchModulationInfo Analyze(float[] pitchContour, int basePitch)
    {
        if (pitchContour.Length < 3)
        {
            return new PitchModulationInfo(ModulationType.None, 0, 0, 0, pitchContour);
        }

        // Calculate deviations from base pitch (in semitones)
        var deviations = pitchContour.Select(p => p - basePitch).ToArray();

        // Check for vibrato (oscillating pattern)
        var vibratoResult = DetectVibrato(deviations);
        if (vibratoResult.IsVibrato)
        {
            return new PitchModulationInfo(
                ModulationType.Vibrato,
                0,
                vibratoResult.Rate,
                vibratoResult.Depth,
                pitchContour);
        }

        // Check for bends
        var bendResult = DetectBend(deviations);
        if (bendResult.Type != ModulationType.None)
        {
            return new PitchModulationInfo(
                bendResult.Type,
                bendResult.BendAmount,
                0,
                0,
                pitchContour);
        }

        return new PitchModulationInfo(ModulationType.None, 0, 0, 0, pitchContour);
    }

    /// <summary>
    /// Detects vibrato in a pitch deviation sequence.
    /// </summary>
    private (bool IsVibrato, float Rate, float Depth) DetectVibrato(float[] deviations)
    {
        if (deviations.Length < 10) // Need enough samples for vibrato detection
            return (false, 0, 0);

        // Find zero crossings to estimate vibrato rate
        var zeroCrossings = new List<int>();
        for (int i = 1; i < deviations.Length; i++)
        {
            if ((deviations[i - 1] <= 0 && deviations[i] > 0) ||
                (deviations[i - 1] >= 0 && deviations[i] < 0))
            {
                zeroCrossings.Add(i);
            }
        }

        if (zeroCrossings.Count < 4) // Need at least 2 full cycles
            return (false, 0, 0);

        // Calculate average period between zero crossings
        var periods = new List<float>();
        for (int i = 1; i < zeroCrossings.Count; i++)
        {
            periods.Add((zeroCrossings[i] - zeroCrossings[i - 1]) / _frameRate);
        }

        float avgHalfPeriod = periods.Average();
        float estimatedRate = 1.0f / (2 * avgHalfPeriod);

        // Check if rate is in vibrato range
        if (estimatedRate < _vibratoMinRate || estimatedRate > _vibratoMaxRate)
            return (false, 0, 0);

        // Calculate vibrato depth (peak-to-peak amplitude in cents)
        float maxDev = deviations.Max();
        float minDev = deviations.Min();
        float depthSemitones = maxDev - minDev;
        float depthCents = depthSemitones * 100;

        // Check if depth is significant enough
        if (depthCents < _vibratoMinDepth)
            return (false, 0, 0);

        // Verify regularity - check that periods are consistent
        float periodVariance = periods.Select(p => MathF.Pow(p - avgHalfPeriod, 2)).Average();
        if (periodVariance > avgHalfPeriod * 0.5f) // Too irregular for vibrato
            return (false, 0, 0);

        return (true, estimatedRate, depthCents);
    }

    /// <summary>
    /// Detects pitch bend patterns.
    /// </summary>
    private (ModulationType Type, float BendAmount) DetectBend(float[] deviations)
    {
        if (deviations.Length < 5)
            return (ModulationType.None, 0);

        float maxDev = deviations.Max();
        float minDev = deviations.Min();
        int maxIdx = Array.IndexOf(deviations, maxDev);
        int minIdx = Array.IndexOf(deviations, minDev);

        // Check for bend up and release (peak in the middle)
        if (maxDev >= _bendThreshold)
        {
            float relativeMaxPos = (float)maxIdx / deviations.Length;

            // Bend and release: peak in the middle third, returns close to 0
            if (relativeMaxPos > 0.2f && relativeMaxPos < 0.8f)
            {
                float endDeviation = Math.Abs(deviations[^1]);
                if (endDeviation < _bendThreshold / 2)
                {
                    return (ModulationType.BendAndRelease, maxDev);
                }
            }

            // Pure bend up: sustained at higher pitch
            if (relativeMaxPos > 0.3f && deviations[^1] >= _bendThreshold)
            {
                return (ModulationType.BendUp, maxDev);
            }
        }

        // Check for bend down (pre-bend release)
        if (minDev <= -_bendThreshold)
        {
            float relativeMinPos = (float)minIdx / deviations.Length;

            // Started high and came down
            if (relativeMinPos > 0.3f && deviations[0] >= 0)
            {
                return (ModulationType.BendDown, Math.Abs(minDev));
            }
        }

        return (ModulationType.None, 0);
    }

    /// <summary>
    /// Extracts pitch contour for a specific note from the full contour tensor.
    /// </summary>
    /// <param name="contourTensor">The full contour tensor from the model.</param>
    /// <param name="startFrame">Starting frame of the note.</param>
    /// <param name="endFrame">Ending frame of the note.</param>
    /// <param name="basePitch">The MIDI pitch of the note (for selecting the right frequency band).</param>
    /// <returns>Array of pitch values for the note duration.</returns>
    public static float[] ExtractNoteContour(
        float[,,] contourTensor,
        int startFrame,
        int endFrame,
        int basePitch)
    {
        int numFrames = endFrame - startFrame;
        if (numFrames <= 0) return Array.Empty<float>();

        var contour = new float[numFrames];
        int pitchIndex = basePitch - 21; // MIDI offset (A0 = 21)

        // The contour tensor typically has shape [1, frames, 264] where 264 = 88 * 3
        // Each pitch has 3 frequency bins (for sub-semitone resolution)
        // Find the weighted centroid of the active bins around the expected pitch

        for (int i = 0; i < numFrames; i++)
        {
            int frame = startFrame + i;

            if (frame >= contourTensor.GetLength(1))
                break;

            // Look at the bins around the expected pitch
            float sumWeightedPitch = 0;
            float sumWeights = 0;

            for (int offset = -2; offset <= 2; offset++)
            {
                int bin = (pitchIndex + offset) * 3 + 1; // Center bin
                if (bin >= 0 && bin < contourTensor.GetLength(2))
                {
                    float weight = contourTensor[0, frame, bin];
                    if (weight > 0.1f) // Only consider significant activations
                    {
                        // Convert bin to semitones (3 bins per semitone)
                        float semitones = bin / 3.0f + 21; // Convert back to MIDI
                        sumWeightedPitch += semitones * weight;
                        sumWeights += weight;
                    }
                }
            }

            contour[i] = sumWeights > 0 ? sumWeightedPitch / sumWeights : basePitch;
        }

        return contour;
    }
}
