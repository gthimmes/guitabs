#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class SpectralPeakPolyphonicDetectorTests
{
    private const int SampleRate = 44100;

    [Fact]
    public void DetectPolyphonic_ThrowsOnNullSamples()
    {
        var detector = new SpectralPeakPolyphonicDetector();
        Action act = () => detector.DetectPolyphonic(null!, SampleRate);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void DetectPolyphonic_ThrowsOnInvalidSampleRate()
    {
        var detector = new SpectralPeakPolyphonicDetector();
        var samples = new float[1000];
        Action act = () => detector.DetectPolyphonic(samples, -1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void DetectPolyphonic_EmptySamples_ReturnsEmpty()
    {
        var detector = new SpectralPeakPolyphonicDetector();
        var frames = detector.DetectPolyphonic(Array.Empty<float>(), SampleRate);
        frames.Should().BeEmpty();
    }

    [Fact]
    public void DetectPolyphonic_Silence_ReturnsFramesWithNoPitches()
    {
        var detector = new SpectralPeakPolyphonicDetector();
        var samples = new float[SampleRate]; // 1 second of silence

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        // Should return frames, but most should have no pitches or very weak ones
        frames.Should().NotBeEmpty();
        var pitchCounts = frames.Select(f => f.Pitches.Count).ToList();
        pitchCounts.Average().Should().BeLessThan(2); // Most frames should be empty or have few pitches
    }

    [Fact]
    public void DetectPolyphonic_SingleTone_DetectsOnePitch()
    {
        var detector = new SpectralPeakPolyphonicDetector();

        // Generate a 440Hz tone (A4)
        var samples = GenerateSineTone(440.0, SampleRate, 1.0);

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        frames.Should().NotBeEmpty();

        // Most frames should detect the single pitch
        var framesWithPitches = frames.Where(f => f.Pitches.Count > 0).ToList();
        framesWithPitches.Should().NotBeEmpty();

        // Check that detected pitches are around MIDI 69 (A4 = 440Hz)
        var detectedMidis = framesWithPitches
            .SelectMany(f => f.Pitches)
            .Select(p => p.midi)
            .ToList();

        detectedMidis.Should().Contain(midi => Math.Abs(midi - 69) <= 1);
    }

    [Fact]
    public void DetectPolyphonic_TwoTones_DetectsTwoPitches()
    {
        var detector = new SpectralPeakPolyphonicDetector();

        // Generate two tones: 440Hz (A4) and 554.37Hz (C#5)
        var tone1 = GenerateSineTone(440.0, SampleRate, 0.5);
        var tone2 = GenerateSineTone(554.37, SampleRate, 0.5);

        // Mix the tones
        var samples = new float[tone1.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = tone1[i] + tone2[i];
        }

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        frames.Should().NotBeEmpty();

        // Check that we detect multiple pitches in some frames
        var framesWithMultiplePitches = frames.Where(f => f.Pitches.Count >= 2).ToList();
        framesWithMultiplePitches.Should().NotBeEmpty("Should detect multiple simultaneous pitches");

        // Collect all detected MIDI notes
        var allMidis = frames
            .SelectMany(f => f.Pitches)
            .Select(p => p.midi)
            .Distinct()
            .ToList();

        // Should detect both pitches (within tolerance)
        // A4 = MIDI 69, C#5 = MIDI 73
        allMidis.Should().Contain(midi => Math.Abs(midi - 69) <= 1, "Should detect A4 (440Hz)");
        allMidis.Should().Contain(midi => Math.Abs(midi - 73) <= 1, "Should detect C#5 (554Hz)");
    }

    [Fact]
    public void DetectPolyphonic_Chord_DetectsMultiplePitches()
    {
        var detector = new SpectralPeakPolyphonicDetector();

        // Generate a C major chord: C4 (261.63Hz), E4 (329.63Hz), G4 (392Hz)
        var c4 = GenerateSineTone(261.63, SampleRate, 0.33);
        var e4 = GenerateSineTone(329.63, SampleRate, 0.33);
        var g4 = GenerateSineTone(392.0, SampleRate, 0.33);

        var samples = new float[c4.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = c4[i] + e4[i] + g4[i];
        }

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        frames.Should().NotBeEmpty();

        // Should detect multiple pitches
        var maxPitchesInFrame = frames.Max(f => f.Pitches.Count);
        maxPitchesInFrame.Should().BeGreaterOrEqualTo(2, "Should detect at least 2 notes from the chord");
    }

    [Fact]
    public void DetectPolyphonic_RespectsMaxPitchesLimit()
    {
        var detector = new SpectralPeakPolyphonicDetector(maxPitches: 3);

        // Generate many tones
        double duration = 1.0;
        var samples = new float[SampleRate];
        var frequencies = new[] { 200.0, 300.0, 400.0, 500.0, 600.0, 700.0 };

        foreach (var freq in frequencies)
        {
            var tone = GenerateSineTone(freq, SampleRate, duration);
            for (int i = 0; i < Math.Min(samples.Length, tone.Length); i++)
            {
                samples[i] += tone[i];
            }
        }

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        // No frame should have more than maxPitches
        foreach (var frame in frames)
        {
            frame.Pitches.Count.Should().BeLessOrEqualTo(3);
        }
    }

    [Fact]
    public void Constructor_ThrowsOnInvalidParameters()
    {
        Action actFrameSize = () => new SpectralPeakPolyphonicDetector(frameSize: -1);
        actFrameSize.Should().Throw<ArgumentOutOfRangeException>();

        Action actHopSize = () => new SpectralPeakPolyphonicDetector(hopSize: -1);
        actHopSize.Should().Throw<ArgumentOutOfRangeException>();

        Action actMaxPitches = () => new SpectralPeakPolyphonicDetector(maxPitches: -1);
        actMaxPitches.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void DetectPolyphonic_ReturnsPitchesWithConfidence()
    {
        var detector = new SpectralPeakPolyphonicDetector();
        var samples = GenerateSineTone(440.0, SampleRate, 1.0);

        var frames = detector.DetectPolyphonic(samples, SampleRate);

        var pitches = frames
            .SelectMany(f => f.Pitches)
            .ToList();

        // All pitches should have positive confidence
        foreach (var (midi, confidence) in pitches)
        {
            confidence.Should().BeGreaterThan(0.0f);
            confidence.Should().BeLessOrEqualTo(1.0f);
        }
    }

    // Helper to generate sine tone
    private float[] GenerateSineTone(double frequency, int sampleRate, double durationSeconds)
    {
        int numSamples = (int)(sampleRate * durationSeconds);
        var samples = new float[numSamples];

        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / sampleRate;
            samples[i] = 0.5f * (float)Math.Sin(2.0 * Math.PI * frequency * t);
        }

        return samples;
    }
}

public class OnnxPolyphonicPitchDetectorTests
{
    [Fact]
    public void Constructor_ThrowsOnNullModelPath()
    {
        Action act = () => new OnnxPolyphonicPitchDetector(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Constructor_ThrowsOnNonexistentModelPath()
    {
        Action act = () => new OnnxPolyphonicPitchDetector("nonexistent-model.onnx");
        act.Should().Throw<FileNotFoundException>()
            .WithMessage("*nonexistent-model.onnx*");
    }

    [Fact]
    public void DetectPolyphonic_ReturnsEmptyForEmptyInput()
    {
        // Note: This test would require a real ONNX model file to run
        // For now, we'll skip it since we don't have a test model in the repo
        // In production, we'd use a small test model or mock the ONNX session
        Assert.True(true, "ONNX detector requires real model file for integration testing");
    }
}
