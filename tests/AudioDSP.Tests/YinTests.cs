#nullable enable
using System;
using System.Linq;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class PitchUtilsTests
{
    [Fact]
    public void HzToMidi_A440_Returns69()
    {
        var midi = PitchUtils.HzToMidi(440.0);
        midi.Should().Be(69);
    }

    [Fact]
    public void HzToMidi_MiddleC_Returns60()
    {
        var midi = PitchUtils.HzToMidi(261.63);
        midi.Should().Be(60);
    }

    [Fact]
    public void MidiToHz_69_Returns440()
    {
        var hz = PitchUtils.MidiToHz(69);
        hz.Should().BeApproximately(440.0, 0.01);
    }

    [Fact]
    public void MidiToHz_60_ReturnsMiddleC()
    {
        var hz = PitchUtils.MidiToHz(60);
        hz.Should().BeApproximately(261.63, 0.01);
    }

    [Fact]
    public void HzToMidi_ThrowsOnNegative()
    {
        Action act = () => PitchUtils.HzToMidi(-1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

public class YinPitchDetectorTests
{
    /// <summary>
    /// Generate a pure sine wave at a given frequency.
    /// </summary>
    private static float[] GenerateSineWave(double frequencyHz, int sampleRate, int numSamples)
    {
        var samples = new float[numSamples];
        for (int i = 0; i < numSamples; i++)
        {
            samples[i] = (float)Math.Sin(2.0 * Math.PI * frequencyHz * i / sampleRate);
        }
        return samples;
    }

    /// <summary>
    /// Generate white noise.
    /// </summary>
    private static float[] GenerateWhiteNoise(int numSamples, int seed = 42)
    {
        var random = new Random(seed);
        var samples = new float[numSamples];
        for (int i = 0; i < numSamples; i++)
        {
            samples[i] = (float)(random.NextDouble() * 2.0 - 1.0);
        }
        return samples;
    }

    [Fact]
    public void Detect_440Hz_ReturnsApproximatelyMidi69()
    {
        // Arrange
        var sampleRate = 44100;
        var duration = 1.0; // 1 second
        var numSamples = (int)(sampleRate * duration);
        var samples = GenerateSineWave(440.0, sampleRate, numSamples);
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        result.Should().NotBeEmpty();

        // Most frames should detect MIDI 69 (A440)
        var detectedNotes = result.Where(r => r.midi.HasValue).Select(r => r.midi!.Value).ToList();
        detectedNotes.Should().NotBeEmpty("A clear 440Hz tone should be detected");

        // The median detected note should be 69
        var median = detectedNotes.OrderBy(n => n).ElementAt(detectedNotes.Count / 2);
        median.Should().BeInRange(68, 70, "440Hz should map to MIDI 69 ± 1 semitone tolerance");
    }

    [Fact]
    public void Detect_WhiteNoise_ReturnsNullOrLowConfidence()
    {
        // Arrange
        var sampleRate = 44100;
        var numSamples = sampleRate; // 1 second
        var samples = GenerateWhiteNoise(numSamples);
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        result.Should().NotBeEmpty();

        // Most frames should be unvoiced (null) or have very low confidence
        var voicedFrames = result.Where(r => r.midi.HasValue && r.confidence > 0.5).ToList();
        var unvoicedFrames = result.Where(r => !r.midi.HasValue).ToList();

        // At least 80% should be unvoiced for white noise
        var unvoicedRatio = (double)unvoicedFrames.Count / result.Count;
        unvoicedRatio.Should().BeGreaterThan(0.8, "White noise should be mostly unvoiced");
    }

    [Fact]
    public void Detect_EmptyArray_ReturnsEmpty()
    {
        // Arrange
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(Array.Empty<float>(), 44100);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void Detect_220Hz_ReturnsApproximatelyMidi57()
    {
        // Arrange - A3 (220Hz) should be MIDI 57
        var sampleRate = 44100;
        var duration = 1.0;
        var numSamples = (int)(sampleRate * duration);
        var samples = GenerateSineWave(220.0, sampleRate, numSamples);
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        var detectedNotes = result.Where(r => r.midi.HasValue).Select(r => r.midi!.Value).ToList();
        detectedNotes.Should().NotBeEmpty();

        var median = detectedNotes.OrderBy(n => n).ElementAt(detectedNotes.Count / 2);
        median.Should().BeInRange(56, 58, "220Hz should map to MIDI 57 ± 1 semitone tolerance");
    }

    // Edge case tests
    [Fact]
    public void Constructor_NegativeFrameSize_Throws()
    {
        // Act
        Action act = () => new YinPitchDetector(frameSize: -1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("frameSize");
    }

    [Fact]
    public void Constructor_ZeroFrameSize_Throws()
    {
        // Act
        Action act = () => new YinPitchDetector(frameSize: 0);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("frameSize");
    }

    [Fact]
    public void Constructor_NegativeHopSize_Throws()
    {
        // Act
        Action act = () => new YinPitchDetector(hopSize: -1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("hopSize");
    }

    [Fact]
    public void Constructor_InvalidThreshold_Throws()
    {
        // Act
        Action act1 = () => new YinPitchDetector(threshold: -0.1);
        Action act2 = () => new YinPitchDetector(threshold: 1.5);

        // Assert
        act1.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("threshold");
        act2.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("threshold");
    }

    [Fact]
    public void Detect_NullSamples_Throws()
    {
        // Arrange
        var detector = new YinPitchDetector();

        // Act
        Action act = () => detector.Detect(null!, 44100);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("monoSamples");
    }

    [Fact]
    public void Detect_ZeroSampleRate_Throws()
    {
        // Arrange
        var detector = new YinPitchDetector();
        var samples = new float[1000];

        // Act
        Action act = () => detector.Detect(samples, 0);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("sampleRate");
    }

    [Fact]
    public void Detect_NegativeSampleRate_Throws()
    {
        // Arrange
        var detector = new YinPitchDetector();
        var samples = new float[1000];

        // Act
        Action act = () => detector.Detect(samples, -44100);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("sampleRate");
    }

    [Fact]
    public void Detect_VeryShortAudio_ReturnsEmpty()
    {
        // Arrange - audio shorter than frame size
        var detector = new YinPitchDetector(frameSize: 2048);
        var samples = new float[1000]; // Less than frameSize

        // Act
        var result = detector.Detect(samples, 44100);

        // Assert
        result.Should().BeEmpty("Audio shorter than frame size cannot be analyzed");
    }

    [Fact]
    public void Detect_FrequencyBelowMinRange_ReturnsNull()
    {
        // Arrange - 50Hz is below min frequency of 80Hz
        var sampleRate = 44100;
        var duration = 1.0;
        var numSamples = (int)(sampleRate * duration);
        var samples = GenerateSineWave(50.0, sampleRate, numSamples);
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        var voicedFrames = result.Where(r => r.midi.HasValue).ToList();
        voicedFrames.Should().BeEmpty("50Hz is below the 80Hz minimum range");
    }

    [Fact]
    public void Detect_FrequencyAboveMaxRange_ReturnsNull()
    {
        // Arrange - 1500Hz is above max frequency of 1300Hz
        var sampleRate = 44100;
        var duration = 1.0;
        var numSamples = (int)(sampleRate * duration);
        var samples = GenerateSineWave(1500.0, sampleRate, numSamples);
        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        var voicedFrames = result.Where(r => r.midi.HasValue).ToList();
        voicedFrames.Should().BeEmpty("1500Hz is above the 1300Hz maximum range");
    }

    [Fact]
    public void Detect_Silence_ReturnsUnvoiced()
    {
        // Arrange - all zeros (silence)
        var sampleRate = 44100;
        var samples = new float[sampleRate]; // 1 second of silence

        var detector = new YinPitchDetector();

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        result.Should().NotBeEmpty();
        var voicedFrames = result.Where(r => r.midi.HasValue).ToList();
        voicedFrames.Should().BeEmpty("Silence should not detect any pitch");
    }

    [Fact]
    public void Detect_CustomFrameAndHopSize_ProducesCorrectNumberOfFrames()
    {
        // Arrange
        var frameSize = 1024;
        var hopSize = 512;
        var sampleRate = 44100;
        var duration = 1.0;
        var numSamples = (int)(sampleRate * duration);
        var samples = GenerateSineWave(440.0, sampleRate, numSamples);
        var detector = new YinPitchDetector(frameSize: frameSize, hopSize: hopSize);

        // Act
        var result = detector.Detect(samples, sampleRate);

        // Assert
        var expectedFrames = (numSamples - frameSize) / hopSize + 1;
        result.Count.Should().BeGreaterThanOrEqualTo(expectedFrames - 1)
            .And.BeLessThanOrEqualTo(expectedFrames + 1,
            "Number of frames should match the hop size calculation");
    }
}

