#nullable enable
using System.IO;
using FluentAssertions;
using GuitabsUI.Services;
using Xunit;

namespace GuitabsUI.Tests.Integration;

/// <summary>
/// Integration tests that test the full transcription pipeline.
/// These tests may be slow and require external dependencies.
/// </summary>
[Collection("Integration")]
public class TranscriptionIntegrationTests
{
    private readonly TranscriptionService _service;
    private readonly string _testAudioFile;

    public TranscriptionIntegrationTests()
    {
        _service = new TranscriptionService();

        // Find test audio file relative to test project
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        _testAudioFile = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "tests", "Sample", "Guitar.m4a"));
    }

    [SkippableFact]
    public async Task FullPipeline_BuiltInDetector_ProducesTabOutput()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = true,
            Quantize = true,
            TimeSignature = "4/4",
            OutputFormat = "tab"
        };

        var progressMessages = new List<string>();
        var progress = new Progress<string>(msg => progressMessages.Add(msg));

        var result = await _service.TranscribeAsync(_testAudioFile, options, progress);

        result.Success.Should().BeTrue(because: result.ErrorMessage ?? "unknown error");
        result.TabOutput.Should().NotBeNullOrEmpty();
        result.TabOutput.Should().Contain("|"); // Tab format should have bars
        result.NoteCount.Should().BeGreaterThan(0);
        progressMessages.Should().NotBeEmpty();
    }

    [SkippableFact]
    public async Task FullPipeline_MonophonicMode_ProducesTabOutput()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = false,
            Quantize = true,
            TimeSignature = "4/4",
            OutputFormat = "tab"
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue(because: result.ErrorMessage ?? "unknown error");
        result.TabOutput.Should().NotBeNullOrEmpty();
    }

    [SkippableFact]
    public async Task FullPipeline_NotesFormat_ProducesNotesOutput()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = true,
            Quantize = false,
            OutputFormat = "notes"
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue(because: result.ErrorMessage ?? "unknown error");
        result.TabOutput.Should().Contain("Time");
        result.TabOutput.Should().Contain("MIDI");
    }

    [SkippableFact]
    public async Task FullPipeline_ChordsFormat_ProducesChordsOutput()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = true,
            Quantize = false,
            OutputFormat = "chords"
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue(because: result.ErrorMessage ?? "unknown error");
        result.TabOutput.Should().Contain("Time");
        result.TabOutput.Should().Contain("Notes");
    }

    [SkippableFact]
    public async Task FullPipeline_DetectsTuning()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = true,
            Quantize = true
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue();
        result.DetectedTuning.Should().NotBeNull();
        result.DetectedTuning.Name.Should().NotBeNullOrEmpty();
    }

    [SkippableFact]
    public async Task FullPipeline_DetectsTempo()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = false,
            Polyphonic = true,
            Quantize = true
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue();
        result.TempoDetected.Should().NotBeNull();
        result.TempoDetected.Should().BeGreaterThan(0);
    }

    [SkippableFact]
    public async Task FullPipeline_WithBasicPitch_ProducesTabOutput()
    {
        Skip.IfNot(File.Exists(_testAudioFile), $"Test audio file not found: {_testAudioFile}");

        // Check if Basic Pitch is available
        var isAvailable = await _service.IsBasicPitchAvailableAsync();
        Skip.IfNot(isAvailable, "Basic Pitch is not installed");

        var options = new TranscriptionOptions
        {
            UseBasicPitch = true,
            Polyphonic = true,
            Quantize = true,
            TimeSignature = "4/4",
            OutputFormat = "tab"
        };

        var result = await _service.TranscribeAsync(_testAudioFile, options);

        result.Success.Should().BeTrue(because: result.ErrorMessage ?? "unknown error");
        result.TabOutput.Should().NotBeNullOrEmpty();
        result.NoteCount.Should().BeGreaterThan(0);
    }
}
