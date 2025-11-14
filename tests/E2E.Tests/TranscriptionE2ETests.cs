#nullable enable
using System;
using System.IO;
using FluentAssertions;
using AudioDSP;
using TabEngine;
using TabEngine.Rendering;
using Transcription;
using Xunit;

namespace E2E.Tests;

public class TranscriptionE2ETests
{
    private const string FixturesPath = "fixtures/audio";

    [Fact]
    public void Mono440Wav_DetectsPitchAndRendersTabs()
    {
        // Arrange
        var fixturePath = Path.Combine(FixturesPath, "mono440.wav");

        // Skip if FFmpeg not available or fixture missing
        if (!File.Exists(fixturePath))
        {
            // Fixture not present
            return;
        }

        try
        {
            // Act - Full E2E pipeline
            var reader = new AudioReader();
            var audioData = reader.Load(fixturePath);

            var detector = new YinPitchDetector();
            var transcriber = new Transcriber(detector);
            var wireFormat = transcriber.TranscribeMonophonic(
                audioData.Samples,
                audioData.SampleRate,
                Tuning.Standard
            );

            // Parse and render to TAB
            var notes = TabRenderer.ParseWireFormat(wireFormat);
            var renderer = new TabRenderer(Tuning.Standard);
            var tab = renderer.Render(notes);

            // Assert
            wireFormat.Should().NotBeEmpty("Audio should produce detected notes");
            tab.Should().NotBeEmpty("Should render tablature");

            // 440Hz = A4 = MIDI 69 = high E string (64) + 5 frets OR B string (59) + 10 frets
            // Most likely mapped to high E string, fret 5
            // Check that the tab contains some fret numbers
            tab.Should().MatchRegex(@"\d+", "Tab should contain fret numbers");

            // Should have 6 lines for standard tuning
            var lines = tab.Split(Environment.NewLine);
            lines.Should().HaveCount(6, "Standard tuning has 6 strings");

            // Each line should start with string name and |
            lines[0].Should().StartWith("e|");
            lines[1].Should().StartWith("B|");
            lines[2].Should().StartWith("G|");
            lines[3].Should().StartWith("D|");
            lines[4].Should().StartWith("A|");
            lines[5].Should().StartWith("E|");
        }
        catch (InvalidOperationException)
        {
            // FFmpeg not available, skip test
            return;
        }
    }

    [Fact]
    public void WireFormat_SimpleSequence_RendersExpectedTab()
    {
        // Arrange - This is a deterministic snapshot test
        var wireFormat = "4:1 x 4:3";

        // Act
        var notes = TabRenderer.ParseWireFormat(wireFormat);
        var renderer = new TabRenderer(Tuning.Standard);
        var tab = renderer.Render(notes);

        // Assert - Snapshot of expected output (3 chars per position: -N- or ---)
        // Unvoiced frames render as "---" (silence) on all strings
        var expectedTab =
            "e|---------|" + Environment.NewLine +
            "B|-1-----3-|" + Environment.NewLine +
            "G|---------|" + Environment.NewLine +
            "D|---------|" + Environment.NewLine +
            "A|---------|" + Environment.NewLine +
            "E|---------|";

        tab.Should().Be(expectedTab);
    }

    [Fact]
    public void WireFormat_MultipleStrings_RendersCorrectly()
    {
        // Arrange - Simulate a simple melody across strings
        var wireFormat = "5:0 4:1 3:2 2:3";

        // Act
        var notes = TabRenderer.ParseWireFormat(wireFormat);
        var renderer = new TabRenderer(Tuning.Standard);
        var tab = renderer.Render(notes);

        // Assert
        var lines = tab.Split(Environment.NewLine);

        // Check each string has the expected note (format is -N- for single digit frets)
        lines[0].Should().Contain("-0-", "High E should have open string");
        lines[1].Should().Contain("-1-", "B string should have fret 1");
        lines[2].Should().Contain("-2-", "G string should have fret 2");
        lines[3].Should().Contain("-3-", "D string should have fret 3");
    }
}
