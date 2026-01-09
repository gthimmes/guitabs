#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Transcription.BasicPitch;
using TabEngine;
using FluentAssertions;
using Xunit;

namespace Transcription.Tests.BasicPitch;

public class BasicPitchTranscriberTests
{
    [Fact]
    public async Task IsAvailableAsync_WithNoPython_ReturnsFalse()
    {
        var transcriber = new BasicPitchTranscriber("nonexistent_python_path_12345");

        var isAvailable = await transcriber.IsAvailableAsync();

        isAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task TranscribeAsync_FileNotFound_ThrowsException()
    {
        var transcriber = new BasicPitchTranscriber();

        var act = async () => await transcriber.TranscribeAsync(
            "nonexistent_file.wav",
            Tuning.Standard);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    public void BasicPitchOptions_HasReasonableDefaults()
    {
        var options = new BasicPitchOptions();

        options.OnsetThreshold.Should().BeInRange(0f, 1f);
        options.FrameThreshold.Should().BeInRange(0f, 1f);
        options.MinimumNoteLengthMs.Should().BePositive();
        options.MinimumFrequencyHz.Should().BePositive();
        options.MaximumFrequencyHz.Should().BeGreaterThan(options.MinimumFrequencyHz);
        options.ChordTimeWindowSeconds.Should().BePositive();
    }

    [Fact]
    public void BasicPitchResult_EmptyResult_HasCorrectDefaults()
    {
        var result = new BasicPitchResult
        {
            Notes = Array.Empty<DetectedNote>(),
            Chords = Array.Empty<DetectedChord>(),
            MidiFilePath = "",
            DurationSeconds = 0,
            Success = false,
            ErrorMessage = "Test error"
        };

        result.Notes.Should().BeEmpty();
        result.Chords.Should().BeEmpty();
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Be("Test error");
    }

    [Theory]
    [InlineData(0.3f, 0.5f)]
    [InlineData(0.5f, 0.3f)]
    [InlineData(0.8f, 0.8f)]
    public void BasicPitchOptions_AcceptsCustomThresholds(float onsetThreshold, float frameThreshold)
    {
        var options = new BasicPitchOptions
        {
            OnsetThreshold = onsetThreshold,
            FrameThreshold = frameThreshold
        };

        options.OnsetThreshold.Should().Be(onsetThreshold);
        options.FrameThreshold.Should().Be(frameThreshold);
    }

    [Fact]
    public void BasicPitchTranscriber_AcceptsCustomPythonPath()
    {
        var customPath = @"C:\Python310\python.exe";
        var transcriber = new BasicPitchTranscriber(customPath);

        // Just verify construction doesn't throw
        transcriber.Should().NotBeNull();
    }

    [Fact]
    public void BasicPitchTranscriber_AcceptsNullPythonPath()
    {
        var transcriber = new BasicPitchTranscriber(null);

        // Should default to "python"
        transcriber.Should().NotBeNull();
    }
}
