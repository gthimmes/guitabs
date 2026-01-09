#nullable enable
using System;
using System.Collections.Generic;
using FluentAssertions;
using TabEngine;
using TabEngine.Rendering;
using Xunit;

namespace TabEngine.Tests;

public class TabRendererTests
{
    [Fact]
    public void ParseWireFormat_Simple_ReturnsParsedNotes()
    {
        // Arrange
        var wireFormat = "4:1 x 4:3";

        // Act
        var notes = TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        notes.Should().HaveCount(3);
        notes[0].Should().Be(TabNote.Note(4, 1));
        notes[1].Should().Be(TabNote.Unvoiced());
        notes[2].Should().Be(TabNote.Note(4, 3));
    }

    [Fact]
    public void ParseWireFormat_Empty_ReturnsEmpty()
    {
        // Act
        var notes = TabRenderer.ParseWireFormat("");

        // Assert
        notes.Should().BeEmpty();
    }

    [Fact]
    public void ParseWireFormat_OnlyUnvoiced_ReturnsUnvoiced()
    {
        // Act
        var notes = TabRenderer.ParseWireFormat("x x x");

        // Assert
        notes.Should().HaveCount(3);
        notes.Should().AllSatisfy(n => n.IsVoiced.Should().BeFalse());
    }

    [Fact]
    public void ParseWireFormat_Null_Throws()
    {
        // Act
        Action act = () => TabRenderer.ParseWireFormat(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ParseWireFormat_InvalidFormat_Throws()
    {
        // Act
        Action act = () => TabRenderer.ParseWireFormat("invalid");

        // Assert
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void Render_EmptyNotes_ReturnsEmpty()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);

        // Act
        var result = renderer.Render(Array.Empty<TabNote>());

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void Render_SingleNote_RendersCorrectly()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Note(4, 1) }; // B string, fret 1

        // Act
        var result = renderer.Render(notes);

        // Assert
        result.Should().NotBeEmpty();
        var lines = result.Split(Environment.NewLine);
        lines.Should().HaveCount(6, "Standard tuning has 6 strings");

        // B string (index 4) should have fret 1
        // Standard tuning high to low: e, B, G, D, A, E
        // B is second line from top
        lines[1].Should().Contain("-1-");
    }

    [Fact]
    public void Render_WireFormatExample_RendersAllStrings()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = TabRenderer.ParseWireFormat("4:1 x 4:3");

        // Act
        var result = renderer.Render(notes);

        // Assert
        result.Should().NotBeEmpty();
        var lines = result.Split(Environment.NewLine);
        lines.Should().HaveCount(6);

        // Each line should start with string name and |
        lines[0].Should().StartWith("e|");
        lines[1].Should().StartWith("B|");
        lines[2].Should().StartWith("G|");
        lines[3].Should().StartWith("D|");
        lines[4].Should().StartWith("A|");
        lines[5].Should().StartWith("E|");

        // Each line should end with |
        lines.Should().AllSatisfy(line => line.Should().EndWith("|"));

        // B string (line 1) should have the notes, others should be all dashes
        lines[1].Should().Contain("1");
        lines[1].Should().Contain("3");
    }

    [Fact]
    public void Render_MultipleStrings_RendersCorrectly()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[]
        {
            TabNote.Note(5, 0),  // High E, open
            TabNote.Note(4, 1),  // B, fret 1
            TabNote.Note(3, 2),  // G, fret 2
        };

        // Act
        var result = renderer.Render(notes);

        // Assert
        var lines = result.Split(Environment.NewLine);

        // High E (line 0) should have 0 in first position
        lines[0].Should().Match("e|*0*");

        // B string (line 1) should have 1 in second position
        lines[1].Should().Match("B|*1*");

        // G string (line 2) should have 2 in third position
        lines[2].Should().Match("G|*2*");
    }

    [Fact]
    public void TabNote_IsVoiced_ReturnsTrueForValidNote()
    {
        // Arrange
        var note = TabNote.Note(4, 1);

        // Assert
        note.IsVoiced.Should().BeTrue();
    }

    [Fact]
    public void TabNote_IsVoiced_ReturnsFalseForUnvoiced()
    {
        // Arrange
        var note = TabNote.Unvoiced();

        // Assert
        note.IsVoiced.Should().BeFalse();
    }

    // Edge case tests
    [Fact]
    public void Render_NullNotes_Throws()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);

        // Act
        Action act = () => renderer.Render(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("notes");
    }

    [Fact]
    public void Render_ZeroNotesPerMeasure_Throws()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Note(0, 1) };

        // Act
        Action act = () => renderer.Render(notes, notesPerMeasure: 0);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("notesPerMeasure");
    }

    [Fact]
    public void Render_NegativeNotesPerMeasure_Throws()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Note(0, 1) };

        // Act
        Action act = () => renderer.Render(notes, notesPerMeasure: -1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("notesPerMeasure");
    }

    [Fact]
    public void Render_MultiDigitFret_RendersCorrectly()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Note(4, 12) }; // B string, fret 12

        // Act
        var result = renderer.Render(notes);

        // Assert
        var lines = result.Split(Environment.NewLine);
        lines[1].Should().Contain("12", "Multi-digit fret should be rendered");
    }

    [Fact]
    public void Render_Fret20_RendersCorrectly()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Note(5, 20) }; // High E, fret 20

        // Act
        var result = renderer.Render(notes);

        // Assert
        var lines = result.Split(Environment.NewLine);
        lines[0].Should().Contain("20", "Fret 20 should be rendered");
    }

    [Fact]
    public void Render_VeryLongSequence_DoesNotCrash()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new TabNote[1000];
        for (int i = 0; i < notes.Length; i++)
        {
            notes[i] = TabNote.Note(i % 6, i % 21);
        }

        // Act
        var result = renderer.Render(notes);

        // Assert
        result.Should().NotBeEmpty();
        var lines = result.Split(Environment.NewLine);
        lines.Should().HaveCount(6);
    }

    [Fact]
    public void Render_AllUnvoiced_RendersOnlyDashes()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[] { TabNote.Unvoiced(), TabNote.Unvoiced(), TabNote.Unvoiced() };

        // Act
        var result = renderer.Render(notes);

        // Assert
        result.Should().NotBeEmpty();
        result.Should().NotContainAny("0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
            "Unvoiced frames should not contain fret numbers");
    }

    [Fact]
    public void ParseWireFormat_Whitespace_HandlesCorrectly()
    {
        // Arrange
        var wireFormat = "  4:1   x   4:3  ";

        // Act
        var notes = TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        notes.Should().HaveCount(3);
        notes[0].Should().Be(TabNote.Note(4, 1));
        notes[1].Should().Be(TabNote.Unvoiced());
        notes[2].Should().Be(TabNote.Note(4, 3));
    }

    [Fact]
    public void ParseWireFormat_InvalidColon_Throws()
    {
        // Arrange
        var wireFormat = "4:1:3"; // Too many colons

        // Act
        Action act = () => TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void ParseWireFormat_NonNumericString_Throws()
    {
        // Arrange
        var wireFormat = "abc:def";

        // Act
        Action act = () => TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void ParseWireFormat_NonNumericFret_Throws()
    {
        // Arrange
        var wireFormat = "4:abc";

        // Act
        Action act = () => TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void ParseWireFormat_UppercaseX_Recognized()
    {
        // Arrange
        var wireFormat = "4:1 X 4:3";

        // Act
        var notes = TabRenderer.ParseWireFormat(wireFormat);

        // Assert
        notes[1].Should().Be(TabNote.Unvoiced());
    }

    [Fact]
    public void Render_MixedSingleAndDoubleDigitFrets_FormatsCorrectly()
    {
        // Arrange
        var renderer = new TabRenderer(Tuning.Standard);
        var notes = new[]
        {
            TabNote.Note(5, 0),   // Single digit
            TabNote.Note(5, 5),   // Single digit
            TabNote.Note(5, 12),  // Double digit
            TabNote.Note(5, 15)   // Double digit
        };

        // Act
        var result = renderer.Render(notes);

        // Assert
        var lines = result.Split(Environment.NewLine);
        lines[0].Should().Contain("0");
        lines[0].Should().Contain("5");
        lines[0].Should().Contain("12");
        lines[0].Should().Contain("15");
    }
}

