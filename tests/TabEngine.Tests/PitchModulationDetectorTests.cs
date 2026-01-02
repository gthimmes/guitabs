#nullable enable
using System;
using Transcription.PitchModulation;
using Xunit;

namespace TabEngine.Tests;

public class PitchModulationDetectorTests
{
    private readonly PitchModulationDetector _detector;

    public PitchModulationDetectorTests()
    {
        _detector = new PitchModulationDetector(frameRate: 86.13f);
    }

    [Fact]
    public void Analyze_ShortContour_ReturnsNoModulation()
    {
        // A contour that's too short to analyze
        var contour = new float[] { 60.0f, 60.0f };
        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.None, result.Type);
    }

    [Fact]
    public void Analyze_FlatContour_ReturnsNoModulation()
    {
        // A flat contour with no pitch variation
        var contour = new float[50];
        for (int i = 0; i < contour.Length; i++)
        {
            contour[i] = 60.0f;
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.None, result.Type);
    }

    [Fact]
    public void Analyze_VibratoPattern_DetectsVibrato()
    {
        // Simulate a vibrato pattern: oscillation around pitch 60 at ~6Hz
        // At 86.13 fps, 6Hz vibrato = ~14 frames per cycle
        var contour = new float[100];
        for (int i = 0; i < contour.Length; i++)
        {
            // 6Hz oscillation, ~0.2 semitone depth (20 cents)
            contour[i] = 60.0f + 0.2f * MathF.Sin(2 * MathF.PI * 6 * i / 86.13f);
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.Vibrato, result.Type);
        Assert.True(result.VibratoRate >= 4.0f && result.VibratoRate <= 12.0f);
        Assert.True(result.VibratoDepth >= 10.0f); // At least 10 cents
    }

    [Fact]
    public void Analyze_BendUp_DetectsBendUp()
    {
        // Simulate a bend up: starts at pitch, gradually increases to +1 semitone and stays
        var contour = new float[50];
        for (int i = 0; i < contour.Length; i++)
        {
            float progress = (float)i / (contour.Length - 1);
            // Gradual bend from 60 to 61
            contour[i] = 60.0f + progress * 1.0f;
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.BendUp, result.Type);
        Assert.True(result.BendSemitones >= 0.3f);
    }

    [Fact]
    public void Analyze_BendAndRelease_DetectsBendAndRelease()
    {
        // Simulate a bend and release: goes up to +1 semitone then returns
        var contour = new float[60];
        for (int i = 0; i < contour.Length; i++)
        {
            float progress = (float)i / (contour.Length - 1);
            if (progress < 0.5f)
            {
                // First half: bend up
                contour[i] = 60.0f + (progress * 2) * 1.0f;
            }
            else
            {
                // Second half: release
                contour[i] = 60.0f + (1 - (progress - 0.5f) * 2) * 1.0f;
            }
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.BendAndRelease, result.Type);
        Assert.True(result.BendSemitones >= 0.3f);
    }

    [Fact]
    public void Analyze_SlightVariation_ReturnsNoModulation()
    {
        // Small random variations that shouldn't be detected as modulation
        var contour = new float[50];
        var rng = new Random(42);
        for (int i = 0; i < contour.Length; i++)
        {
            contour[i] = 60.0f + (float)(rng.NextDouble() - 0.5) * 0.1f;
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        Assert.Equal(ModulationType.None, result.Type);
    }

    [Fact]
    public void Analyze_FastOscillation_NotVibrato()
    {
        // Oscillation that's too fast to be vibrato (20Hz)
        var contour = new float[100];
        for (int i = 0; i < contour.Length; i++)
        {
            contour[i] = 60.0f + 0.2f * MathF.Sin(2 * MathF.PI * 20 * i / 86.13f);
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        // Should not be detected as vibrato (rate outside 4-12Hz range)
        Assert.NotEqual(ModulationType.Vibrato, result.Type);
    }

    [Fact]
    public void Analyze_SlowOscillation_NotVibrato()
    {
        // Oscillation that's too slow to be vibrato (2Hz)
        var contour = new float[200];
        for (int i = 0; i < contour.Length; i++)
        {
            contour[i] = 60.0f + 0.3f * MathF.Sin(2 * MathF.PI * 2 * i / 86.13f);
        }

        var result = _detector.Analyze(contour, basePitch: 60);

        // Should not be detected as vibrato (rate outside 4-12Hz range)
        Assert.NotEqual(ModulationType.Vibrato, result.Type);
    }

    [Fact]
    public void ExtractNoteContour_ValidInput_ReturnsContour()
    {
        // Create a simple 3D contour tensor [1, 100, 264]
        var tensor = new float[1, 100, 264];

        // Set some values for pitch E4 (MIDI 64)
        int pitchIndex = 64 - 21; // = 43
        int centerBin = pitchIndex * 3 + 1; // = 130

        for (int frame = 10; frame < 30; frame++)
        {
            tensor[0, frame, centerBin] = 0.9f;
        }

        var contour = PitchModulationDetector.ExtractNoteContour(tensor, 10, 30, 64);

        Assert.Equal(20, contour.Length);
    }

    [Fact]
    public void ExtractNoteContour_EmptyRange_ReturnsEmptyArray()
    {
        var tensor = new float[1, 100, 264];
        var contour = PitchModulationDetector.ExtractNoteContour(tensor, 10, 10, 60);

        Assert.Empty(contour);
    }

    [Fact]
    public void PitchModulationInfo_Properties_CorrectlyInitialized()
    {
        var info = new PitchModulationInfo(
            ModulationType.Vibrato,
            BendSemitones: 0,
            VibratoRate: 6.0f,
            VibratoDepth: 25.0f,
            PitchContour: new float[] { 60, 60.1f, 60, 59.9f, 60 });

        Assert.Equal(ModulationType.Vibrato, info.Type);
        Assert.Equal(0, info.BendSemitones);
        Assert.Equal(6.0f, info.VibratoRate);
        Assert.Equal(25.0f, info.VibratoDepth);
        Assert.Equal(5, info.PitchContour.Length);
    }
}
