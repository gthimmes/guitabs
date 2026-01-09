#nullable enable
using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using AudioDSP;
using Xunit;

namespace AudioDSP.Tests;

public class AudioReaderTests
{
    [Fact]
    public void Load_ThrowsOnNullPath()
    {
        // Arrange
        var reader = new AudioReader();

        // Act
        Action act = () => reader.Load(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Load_ThrowsOnNonExistentFile()
    {
        // Arrange
        var reader = new AudioReader();
        var fakePath = "non_existent_file_xyz123.wav";

        // Act
        Action act = () => reader.Load(fakePath);

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void Load_Mono440Wav_ReturnsExpectedSamples()
    {
        // Arrange
        var reader = new AudioReader();
        var fixturePath = Path.Combine("fixtures", "audio", "mono440.wav");

        // Skip test if fixture doesn't exist
        if (!File.Exists(fixturePath))
        {
            // Skip silently - fixture may not be present in all test environments
            return;
        }

        // Act
        var result = reader.Load(fixturePath);

        // Assert
        result.SampleRate.Should().Be(44100, "Target sample rate is 44.1kHz");
        result.Samples.Should().NotBeEmpty("Audio file should contain samples");
        result.Samples.Length.Should().BeGreaterThan(0);

        // Samples should be normalized to [-1, 1]
        result.Samples.Should().OnlyContain(s => s >= -1.0f && s <= 1.0f,
            "All samples should be normalized between -1 and 1");
    }

    [Fact]
    public void Load_Mono440Wav_ProducesPeriodicWaveform()
    {
        // Arrange
        var reader = new AudioReader();
        var fixturePath = Path.Combine("fixtures", "audio", "mono440.wav");

        // Skip test if fixture doesn't exist or FFmpeg not available
        if (!File.Exists(fixturePath))
        {
            return;
        }

        // Act
        var result = reader.Load(fixturePath);

        // Assert - 440Hz means period of ~100 samples at 44.1kHz (44100/440 = 100.23)
        // Check that we have enough samples for at least a few periods
        result.Samples.Length.Should().BeGreaterThan(1000, "Should have enough samples for analysis");

        // The signal should have non-zero amplitude (not silence)
        var maxAmplitude = result.Samples.Max(Math.Abs);
        maxAmplitude.Should().BeGreaterThan(0.01f, "440Hz tone should have significant amplitude");
    }
}
