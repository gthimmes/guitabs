#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Transcription.BasicPitch;
using FluentAssertions;
using Xunit;

namespace Transcription.Tests.BasicPitch;

public class MidiParserTests
{
    [Fact]
    public void Parse_ValidMidiFile_ReturnsNotes()
    {
        // Create a minimal valid MIDI file in memory
        var midiData = CreateMinimalMidiFile();

        var notes = MidiParser.Parse(midiData);

        notes.Should().NotBeEmpty();
    }

    [Fact]
    public void Parse_EmptyMidiFile_ReturnsEmptyList()
    {
        // Create a valid MIDI file with no notes
        var midiData = CreateEmptyMidiFile();

        var notes = MidiParser.Parse(midiData);

        notes.Should().BeEmpty();
    }

    [Fact]
    public void Parse_InvalidHeader_ThrowsException()
    {
        var invalidData = new byte[] { 0x00, 0x00, 0x00, 0x00 };

        var act = () => MidiParser.Parse(invalidData);

        // Parser may throw InvalidDataException or IndexOutOfRangeException for truncated data
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void Parse_NoteWithDuration_CalculatesCorrectTiming()
    {
        // Create MIDI with a single note (C4, MIDI 60) lasting 1 beat at 120 BPM
        var midiData = CreateMidiWithSingleNote(60, 480); // 480 ticks = 1 beat at default PPQ

        var notes = MidiParser.Parse(midiData);

        notes.Should().HaveCount(1);
        notes[0].MidiNote.Should().Be(60);
        notes[0].StartTimeSeconds.Should().BeApproximately(0.0, 0.01);
        notes[0].DurationSeconds.Should().BeApproximately(0.5, 0.01); // 1 beat at 120 BPM = 0.5s
    }

    [Fact]
    public void Parse_MultipleNotes_ReturnsAllNotes()
    {
        var midiData = CreateMidiWithMultipleNotes();

        var notes = MidiParser.Parse(midiData);

        notes.Should().HaveCountGreaterThan(1);
    }

    [Fact]
    public void Parse_NotesAreSortedByTime()
    {
        var midiData = CreateMidiWithMultipleNotes();

        var notes = MidiParser.Parse(midiData);

        for (int i = 1; i < notes.Count; i++)
        {
            notes[i].StartTimeSeconds.Should().BeGreaterThanOrEqualTo(notes[i - 1].StartTimeSeconds);
        }
    }

    #region MIDI File Creation Helpers

    private static byte[] CreateMinimalMidiFile()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // MThd header
        bw.Write(new byte[] { 0x4D, 0x54, 0x68, 0x64 }); // "MThd"
        WriteBE32(bw, 6);   // Header length
        WriteBE16(bw, 0);   // Format 0
        WriteBE16(bw, 1);   // 1 track
        WriteBE16(bw, 480); // 480 ticks per quarter note

        // MTrk header
        bw.Write(new byte[] { 0x4D, 0x54, 0x72, 0x6B }); // "MTrk"
        var trackStart = ms.Position;
        WriteBE32(bw, 0);   // Track length (placeholder)

        // Tempo event (120 BPM = 500000 microseconds per quarter note)
        WriteVariableLength(bw, 0); // Delta time
        bw.Write((byte)0xFF);       // Meta event
        bw.Write((byte)0x51);       // Tempo
        bw.Write((byte)0x03);       // Length
        bw.Write((byte)0x07);       // 500000 = 0x07A120
        bw.Write((byte)0xA1);
        bw.Write((byte)0x20);

        // Note on (C4)
        WriteVariableLength(bw, 0); // Delta time
        bw.Write((byte)0x90);       // Note on, channel 0
        bw.Write((byte)60);         // C4
        bw.Write((byte)100);        // Velocity

        // Note off (after 480 ticks)
        WriteVariableLength(bw, 480); // Delta time
        bw.Write((byte)0x80);         // Note off, channel 0
        bw.Write((byte)60);           // C4
        bw.Write((byte)0);            // Velocity

        // End of track
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x2F);
        bw.Write((byte)0x00);

        // Patch track length
        var trackEnd = ms.Position;
        var trackLength = (int)(trackEnd - trackStart - 4);
        ms.Position = trackStart;
        WriteBE32(bw, trackLength);
        ms.Position = trackEnd;

        return ms.ToArray();
    }

    private static byte[] CreateEmptyMidiFile()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // MThd header
        bw.Write(new byte[] { 0x4D, 0x54, 0x68, 0x64 }); // "MThd"
        WriteBE32(bw, 6);
        WriteBE16(bw, 0);
        WriteBE16(bw, 1);
        WriteBE16(bw, 480);

        // MTrk header
        bw.Write(new byte[] { 0x4D, 0x54, 0x72, 0x6B }); // "MTrk"
        WriteBE32(bw, 4); // Track length

        // End of track only
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x2F);
        bw.Write((byte)0x00);

        return ms.ToArray();
    }

    private static byte[] CreateMidiWithSingleNote(int midiNote, int durationTicks)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // MThd header
        bw.Write(new byte[] { 0x4D, 0x54, 0x68, 0x64 });
        WriteBE32(bw, 6);
        WriteBE16(bw, 0);
        WriteBE16(bw, 1);
        WriteBE16(bw, 480);

        // MTrk header
        bw.Write(new byte[] { 0x4D, 0x54, 0x72, 0x6B });
        var trackStart = ms.Position;
        WriteBE32(bw, 0); // Placeholder

        // Tempo (120 BPM)
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x51);
        bw.Write((byte)0x03);
        bw.Write((byte)0x07);
        bw.Write((byte)0xA1);
        bw.Write((byte)0x20);

        // Note on
        WriteVariableLength(bw, 0);
        bw.Write((byte)0x90);
        bw.Write((byte)midiNote);
        bw.Write((byte)100);

        // Note off
        WriteVariableLength(bw, durationTicks);
        bw.Write((byte)0x80);
        bw.Write((byte)midiNote);
        bw.Write((byte)0);

        // End of track
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x2F);
        bw.Write((byte)0x00);

        // Patch track length
        var trackEnd = ms.Position;
        var trackLength = (int)(trackEnd - trackStart - 4);
        ms.Position = trackStart;
        WriteBE32(bw, trackLength);
        ms.Position = trackEnd;

        return ms.ToArray();
    }

    private static byte[] CreateMidiWithMultipleNotes()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // MThd header
        bw.Write(new byte[] { 0x4D, 0x54, 0x68, 0x64 });
        WriteBE32(bw, 6);
        WriteBE16(bw, 0);
        WriteBE16(bw, 1);
        WriteBE16(bw, 480);

        // MTrk header
        bw.Write(new byte[] { 0x4D, 0x54, 0x72, 0x6B });
        var trackStart = ms.Position;
        WriteBE32(bw, 0); // Placeholder

        // Tempo (120 BPM)
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x51);
        bw.Write((byte)0x03);
        bw.Write((byte)0x07);
        bw.Write((byte)0xA1);
        bw.Write((byte)0x20);

        // Note 1: C4
        WriteVariableLength(bw, 0);
        bw.Write((byte)0x90);
        bw.Write((byte)60);
        bw.Write((byte)100);

        WriteVariableLength(bw, 240);
        bw.Write((byte)0x80);
        bw.Write((byte)60);
        bw.Write((byte)0);

        // Note 2: E4
        WriteVariableLength(bw, 0);
        bw.Write((byte)0x90);
        bw.Write((byte)64);
        bw.Write((byte)100);

        WriteVariableLength(bw, 240);
        bw.Write((byte)0x80);
        bw.Write((byte)64);
        bw.Write((byte)0);

        // Note 3: G4
        WriteVariableLength(bw, 0);
        bw.Write((byte)0x90);
        bw.Write((byte)67);
        bw.Write((byte)100);

        WriteVariableLength(bw, 240);
        bw.Write((byte)0x80);
        bw.Write((byte)67);
        bw.Write((byte)0);

        // End of track
        WriteVariableLength(bw, 0);
        bw.Write((byte)0xFF);
        bw.Write((byte)0x2F);
        bw.Write((byte)0x00);

        // Patch track length
        var trackEnd = ms.Position;
        var trackLength = (int)(trackEnd - trackStart - 4);
        ms.Position = trackStart;
        WriteBE32(bw, trackLength);
        ms.Position = trackEnd;

        return ms.ToArray();
    }

    private static void WriteBE16(BinaryWriter bw, int value)
    {
        bw.Write((byte)((value >> 8) & 0xFF));
        bw.Write((byte)(value & 0xFF));
    }

    private static void WriteBE32(BinaryWriter bw, int value)
    {
        bw.Write((byte)((value >> 24) & 0xFF));
        bw.Write((byte)((value >> 16) & 0xFF));
        bw.Write((byte)((value >> 8) & 0xFF));
        bw.Write((byte)(value & 0xFF));
    }

    private static void WriteVariableLength(BinaryWriter bw, int value)
    {
        var bytes = new List<byte>();
        bytes.Add((byte)(value & 0x7F));
        value >>= 7;

        while (value > 0)
        {
            bytes.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        bytes.Reverse();
        foreach (var b in bytes)
        {
            bw.Write(b);
        }
    }

    #endregion
}
