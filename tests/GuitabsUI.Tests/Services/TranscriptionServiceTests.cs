#nullable enable
using System.IO;
using FluentAssertions;
using GuitabsUI.Services;
using Xunit;

namespace GuitabsUI.Tests.Services;

public class TranscriptionServiceTests
{
    private readonly TranscriptionService _service;

    public TranscriptionServiceTests()
    {
        _service = new TranscriptionService();
    }

    [Fact]
    public async Task TranscribeAsync_WithNonexistentFile_ReturnsFailure()
    {
        var options = new TranscriptionOptions { UseBasicPitch = false };

        var result = await _service.TranscribeAsync("nonexistent_file.wav", options);

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task TranscribeAsync_ReportsProgress()
    {
        var options = new TranscriptionOptions { UseBasicPitch = false };
        var progressMessages = new List<string>();
        var progress = new Progress<string>(msg => progressMessages.Add(msg));

        // Will fail due to nonexistent file, but should report progress first
        await _service.TranscribeAsync("test.wav", options, progress);

        // Even on failure, should report at least the loading message
        progressMessages.Should().Contain(m => m.Contains("Loading"));
    }

    [Fact]
    public async Task TranscribeAsync_WithCancellation_CanBeCancelled()
    {
        var options = new TranscriptionOptions { UseBasicPitch = false };
        var cts = new CancellationTokenSource();
        cts.Cancel();

        // Should handle cancellation gracefully
        var act = async () => await _service.TranscribeAsync("test.wav", options, cancellationToken: cts.Token);

        // May throw or return error - either is acceptable
        await act.Should().NotThrowAsync<Exception>();
    }

    [Fact]
    public void TranscriptionOptions_HasCorrectDefaults()
    {
        var options = new TranscriptionOptions();

        options.UseBasicPitch.Should().BeTrue();
        options.Polyphonic.Should().BeTrue();
        options.Quantize.Should().BeTrue();
        options.TimeSignature.Should().Be("4/4");
        options.OutputFormat.Should().Be("tab");
        options.PythonPath.Should().BeNull();
    }

    [SkippableFact]
    public async Task TranscribeAsync_WithRealAudioFile_ReturnsSuccess()
    {
        var testFile = Path.Combine(
            Directory.GetCurrentDirectory(),
            "..", "..", "..", "..", "..", "tests", "Sample", "Guitar.m4a");

        Skip.IfNot(File.Exists(testFile), "Test audio file not found");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false, // Use built-in for faster test
            Polyphonic = true,
            Quantize = true
        };

        var result = await _service.TranscribeAsync(testFile, options);

        result.Success.Should().BeTrue();
        result.TabOutput.Should().NotBeNullOrEmpty();
        result.NoteCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task IsBasicPitchAvailableAsync_WithInvalidPath_ReturnsFalse()
    {
        var result = await _service.IsBasicPitchAvailableAsync("nonexistent_python_12345");

        result.Should().BeFalse();
    }

    [Fact]
    public void TranscriptionResult_CanBeCreated()
    {
        var result = new TranscriptionResult(
            Success: true,
            TabOutput: "e|--0--|",
            AlphaTexOutput: "0.1.4",
            ErrorMessage: null,
            NoteCount: 5,
            ChordCount: 2,
            DurationSeconds: 10.5,
            DetectedTuning: TabEngine.Tuning.Standard,
            TempoDetected: 120.0,
            Notes: Array.Empty<Transcription.DetectedNote>(),
            Chords: Array.Empty<Transcription.DetectedChord>()
        );

        result.Success.Should().BeTrue();
        result.TabOutput.Should().Be("e|--0--|");
        result.NoteCount.Should().Be(5);
        result.ChordCount.Should().Be(2);
        result.DurationSeconds.Should().Be(10.5);
        result.TempoDetected.Should().Be(120.0);
    }
}
