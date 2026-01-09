#nullable enable
using System;
using System.Linq;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class OnsetDetectorTests
{
    private const int SampleRate = 44100;

    [Fact]
    public void Detect_ThrowsOnNullSamples()
    {
        var detector = new SpectralFluxOnsetDetector();
        Action act = () => detector.Detect(null!, SampleRate);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Detect_ThrowsOnInvalidSampleRate()
    {
        var detector = new SpectralFluxOnsetDetector();
        var samples = new float[1000];
        Action act = () => detector.Detect(samples, -1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Detect_EmptySamples_ReturnsEmpty()
    {
        var detector = new SpectralFluxOnsetDetector();
        var onsets = detector.Detect(Array.Empty<float>(), SampleRate);
        onsets.Should().BeEmpty();
    }

    [Fact]
    public void Detect_Silence_ReturnsNoOnsets()
    {
        var detector = new SpectralFluxOnsetDetector();
        var samples = new float[SampleRate]; // 1 second of silence
        var onsets = detector.Detect(samples, SampleRate);

        // Should detect very few or no onsets in silence
        onsets.Count.Should().BeLessThan(3);
    }

    [Fact]
    public void Detect_SingleImpulse_DetectsOneOnset()
    {
        var detector = new SpectralFluxOnsetDetector(
            frameSize: 2048,
            hopSize: 256,
            threshold: 0.2,
            waitSeconds: 0.05
        );

        // Create a signal with a single impulse at 0.5 seconds
        var samples = new float[SampleRate * 2]; // 2 seconds
        int impulsePosition = SampleRate / 2; // 0.5 seconds

        // Add impulse with some energy
        for (int i = 0; i < 100; i++)
        {
            samples[impulsePosition + i] = 0.8f * (float)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should detect at least one onset near 0.5 seconds
        onsets.Should().NotBeEmpty();
        var firstOnset = onsets.First();
        firstOnset.TimeSeconds.Should().BeInRange(0.3, 0.7); // Within reasonable range
    }

    [Fact]
    public void Detect_MultipleImpulses_DetectsMultipleOnsets()
    {
        var detector = new SpectralFluxOnsetDetector(
            frameSize: 2048,
            hopSize: 256,
            threshold: 0.2,
            waitSeconds: 0.05
        );

        var samples = new float[SampleRate * 3]; // 3 seconds

        // Add impulses at 0.5s, 1.5s, and 2.5s
        var impulsePositions = new[] { SampleRate / 2, SampleRate * 3 / 2, SampleRate * 5 / 2 };

        foreach (var pos in impulsePositions)
        {
            for (int i = 0; i < 200; i++)
            {
                if (pos + i < samples.Length)
                {
                    samples[pos + i] = 0.8f * (float)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
                }
            }
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should detect multiple onsets (at least 2, likely 3)
        onsets.Count.Should().BeGreaterOrEqualTo(2);
    }

    [Fact]
    public void Detect_WhiteNoise_DetectsFewOnsets()
    {
        var detector = new SpectralFluxOnsetDetector(
            threshold: 0.5 // Higher threshold for noise
        );

        var samples = new float[SampleRate]; // 1 second
        var random = new Random(42); // Seed for reproducibility

        // Generate low-level white noise
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(random.NextDouble() * 2 - 1) * 0.1f;
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should detect very few onsets in noise (spectral flux should be low)
        onsets.Count.Should().BeLessThan(10);
    }

    [Fact]
    public void Detect_ToneBurst_DetectsOnset()
    {
        var detector = new SpectralFluxOnsetDetector(
            threshold: 0.2
        );

        var samples = new float[SampleRate * 2]; // 2 seconds

        // Silence for 0.5s, then 440Hz tone for 0.5s
        int startPos = SampleRate / 2;
        int duration = SampleRate / 2;

        for (int i = 0; i < duration; i++)
        {
            samples[startPos + i] = 0.7f * (float)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should detect onset at the beginning of the tone
        onsets.Should().NotBeEmpty();
        var firstOnset = onsets.First();
        firstOnset.TimeSeconds.Should().BeInRange(0.3, 0.7);
        firstOnset.Strength.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Constructor_ThrowsOnInvalidParameters()
    {
        Action actFrameSize = () => new SpectralFluxOnsetDetector(frameSize: -1);
        actFrameSize.Should().Throw<ArgumentOutOfRangeException>();

        Action actHopSize = () => new SpectralFluxOnsetDetector(hopSize: -1);
        actHopSize.Should().Throw<ArgumentOutOfRangeException>();

        Action actThreshold = () => new SpectralFluxOnsetDetector(threshold: -1);
        actThreshold.Should().Throw<ArgumentOutOfRangeException>();

        Action actPreAvg = () => new SpectralFluxOnsetDetector(preAvgSeconds: -1);
        actPreAvg.Should().Throw<ArgumentOutOfRangeException>();

        Action actPostAvg = () => new SpectralFluxOnsetDetector(postAvgSeconds: -1);
        actPostAvg.Should().Throw<ArgumentOutOfRangeException>();

        Action actWait = () => new SpectralFluxOnsetDetector(waitSeconds: -1);
        actWait.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Detect_RespectsMininumWaitTime()
    {
        var detector = new SpectralFluxOnsetDetector(
            threshold: 0.2,
            waitSeconds: 0.2 // 200ms minimum between onsets
        );

        var samples = new float[SampleRate * 2]; // 2 seconds

        // Add two impulses very close together (100ms apart)
        var impulsePositions = new[] { SampleRate / 2, SampleRate / 2 + SampleRate / 10 };

        foreach (var pos in impulsePositions)
        {
            for (int i = 0; i < 200; i++)
            {
                samples[pos + i] = 0.8f * (float)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
            }
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should only detect one onset because they're too close together
        // (second onset is within the 200ms wait period)
        onsets.Count.Should().BeLessOrEqualTo(1);
    }

    [Fact]
    public void Detect_ShortAudio_HandlesGracefully()
    {
        var detector = new SpectralFluxOnsetDetector();

        // Audio shorter than one frame
        var samples = new float[1000];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = 0.5f * (float)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
        }

        var onsets = detector.Detect(samples, SampleRate);

        // Should handle gracefully (empty or very few onsets)
        onsets.Count.Should().BeLessThan(5);
    }
}
