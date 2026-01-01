#nullable enable
namespace Transcription.BasicPitch;

/// <summary>
/// Represents a note event parsed from a MIDI file.
/// </summary>
public readonly record struct MidiNoteEvent(
    double StartTimeSeconds,
    double DurationSeconds,
    int MidiNote,
    int Velocity
);

/// <summary>
/// Simple MIDI file parser for Standard MIDI Files (SMF).
/// Parses note events from Basic Pitch output.
/// </summary>
public static class MidiParser
{
    private const int NoteOnEvent = 0x90;
    private const int NoteOffEvent = 0x80;

    /// <summary>
    /// Parses a MIDI file and extracts note events.
    /// </summary>
    public static IReadOnlyList<MidiNoteEvent> Parse(string midiFilePath)
    {
        if (!File.Exists(midiFilePath))
            throw new FileNotFoundException($"MIDI file not found: {midiFilePath}");

        using var stream = File.OpenRead(midiFilePath);
        using var reader = new BinaryReader(stream);

        return ParseMidi(reader);
    }

    /// <summary>
    /// Parses a MIDI file from a byte array.
    /// </summary>
    public static IReadOnlyList<MidiNoteEvent> Parse(byte[] midiData)
    {
        using var stream = new MemoryStream(midiData);
        using var reader = new BinaryReader(stream);

        return ParseMidi(reader);
    }

    private static IReadOnlyList<MidiNoteEvent> ParseMidi(BinaryReader reader)
    {
        // Read header chunk
        var headerChunk = ReadChunkHeader(reader);
        if (headerChunk.type != "MThd")
            throw new InvalidDataException("Invalid MIDI file: missing MThd header");

        var format = ReadUInt16BE(reader);
        var numTracks = ReadUInt16BE(reader);
        var timeDivision = ReadUInt16BE(reader);

        // Calculate ticks per quarter note
        int ticksPerQuarterNote;
        if ((timeDivision & 0x8000) == 0)
        {
            // Ticks per quarter note
            ticksPerQuarterNote = timeDivision;
        }
        else
        {
            // SMPTE time format - less common, use default
            ticksPerQuarterNote = 480;
        }

        var allNotes = new List<MidiNoteEvent>();
        double microsecondsPerQuarterNote = 500000; // Default 120 BPM

        // Read all tracks
        for (int track = 0; track < numTracks; track++)
        {
            var trackChunk = ReadChunkHeader(reader);
            if (trackChunk.type != "MTrk")
            {
                // Skip unknown chunk
                reader.BaseStream.Seek(trackChunk.length, SeekOrigin.Current);
                continue;
            }

            var trackEnd = reader.BaseStream.Position + trackChunk.length;
            var pendingNotes = new Dictionary<int, (long tick, int velocity)>();
            long currentTick = 0;
            byte runningStatus = 0;

            while (reader.BaseStream.Position < trackEnd)
            {
                // Read delta time
                var deltaTime = ReadVariableLengthQuantity(reader);
                currentTick += deltaTime;

                // Read event
                byte eventByte = reader.ReadByte();

                // Check for running status
                if ((eventByte & 0x80) == 0)
                {
                    // Running status - reuse previous status
                    reader.BaseStream.Seek(-1, SeekOrigin.Current);
                    eventByte = runningStatus;
                }
                else
                {
                    runningStatus = eventByte;
                }

                int eventType = eventByte & 0xF0;
                int channel = eventByte & 0x0F;

                switch (eventType)
                {
                    case NoteOnEvent:
                        {
                            int note = reader.ReadByte();
                            int velocity = reader.ReadByte();

                            if (velocity == 0)
                            {
                                // Note-on with velocity 0 is a note-off
                                if (pendingNotes.TryGetValue(note, out var pending))
                                {
                                    var noteEvent = CreateNoteEvent(
                                        pending.tick, currentTick, note, pending.velocity,
                                        ticksPerQuarterNote, microsecondsPerQuarterNote);
                                    allNotes.Add(noteEvent);
                                    pendingNotes.Remove(note);
                                }
                            }
                            else
                            {
                                pendingNotes[note] = (currentTick, velocity);
                            }
                            break;
                        }

                    case NoteOffEvent:
                        {
                            int note = reader.ReadByte();
                            int velocity = reader.ReadByte();

                            if (pendingNotes.TryGetValue(note, out var pending))
                            {
                                var noteEvent = CreateNoteEvent(
                                    pending.tick, currentTick, note, pending.velocity,
                                    ticksPerQuarterNote, microsecondsPerQuarterNote);
                                allNotes.Add(noteEvent);
                                pendingNotes.Remove(note);
                            }
                            break;
                        }

                    case 0xA0: // Aftertouch
                    case 0xB0: // Control change
                    case 0xE0: // Pitch bend
                        reader.ReadByte();
                        reader.ReadByte();
                        break;

                    case 0xC0: // Program change
                    case 0xD0: // Channel pressure
                        reader.ReadByte();
                        break;

                    case 0xF0: // System / Meta events
                        if (eventByte == 0xFF)
                        {
                            // Meta event
                            int metaType = reader.ReadByte();
                            int metaLength = (int)ReadVariableLengthQuantity(reader);

                            if (metaType == 0x51 && metaLength == 3)
                            {
                                // Tempo change
                                int b1 = reader.ReadByte();
                                int b2 = reader.ReadByte();
                                int b3 = reader.ReadByte();
                                microsecondsPerQuarterNote = (b1 << 16) | (b2 << 8) | b3;
                            }
                            else
                            {
                                // Skip other meta events
                                reader.BaseStream.Seek(metaLength, SeekOrigin.Current);
                            }
                        }
                        else if (eventByte == 0xF0 || eventByte == 0xF7)
                        {
                            // SysEx
                            var length = ReadVariableLengthQuantity(reader);
                            reader.BaseStream.Seek(length, SeekOrigin.Current);
                        }
                        break;
                }
            }
        }

        return allNotes.OrderBy(n => n.StartTimeSeconds).ToList();
    }

    private static MidiNoteEvent CreateNoteEvent(
        long startTick, long endTick, int midiNote, int velocity,
        int ticksPerQuarterNote, double microsecondsPerQuarterNote)
    {
        double secondsPerTick = (microsecondsPerQuarterNote / 1_000_000.0) / ticksPerQuarterNote;
        double startTime = startTick * secondsPerTick;
        double endTime = endTick * secondsPerTick;

        return new MidiNoteEvent(
            StartTimeSeconds: startTime,
            DurationSeconds: endTime - startTime,
            MidiNote: midiNote,
            Velocity: velocity
        );
    }

    private static (string type, int length) ReadChunkHeader(BinaryReader reader)
    {
        var typeBytes = reader.ReadBytes(4);
        var type = System.Text.Encoding.ASCII.GetString(typeBytes);
        var length = (int)ReadUInt32BE(reader);
        return (type, length);
    }

    private static ushort ReadUInt16BE(BinaryReader reader)
    {
        var bytes = reader.ReadBytes(2);
        return (ushort)((bytes[0] << 8) | bytes[1]);
    }

    private static uint ReadUInt32BE(BinaryReader reader)
    {
        var bytes = reader.ReadBytes(4);
        return (uint)((bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3]);
    }

    private static long ReadVariableLengthQuantity(BinaryReader reader)
    {
        long value = 0;
        byte b;

        do
        {
            b = reader.ReadByte();
            value = (value << 7) | (b & 0x7F);
        }
        while ((b & 0x80) != 0);

        return value;
    }
}
