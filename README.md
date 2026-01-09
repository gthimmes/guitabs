
# guitabs

A .NET 9 guitar transcription tool that converts audio recordings to tablature.

## Features

✅ **Monophonic Transcription** - Transcribe guitar solos, melodies, and lead lines
✅ **Polyphonic Transcription** - Detect and transcribe chords and fingerpicking
✅ **Automatic Onset Detection** - Knows when notes start and stop
✅ **Tempo Detection** - Automatically detects BPM (60-200 range)
✅ **Rhythm Quantization** - Converts timing to musical notation (quarter notes, eighths, etc.)
✅ **Multiple Output Formats** - ASCII tabs, timestamped notes, or chord lists
✅ **Time Signature Support** - Works with 4/4, 3/4, 6/8, and custom signatures
✅ **Comprehensive Testing** - 144 passing tests across all modules

## Prerequisites

- **.NET 9 SDK** - [Download here](https://dotnet.microsoft.com/download/dotnet/9.0)
- **FFmpeg** - Required for audio file loading
  - Windows: `winget install Gyan.FFmpeg` (then restart terminal)
  - macOS: `brew install ffmpeg`
  - Linux: `apt install ffmpeg` or `yum install ffmpeg`
- **Git + Git LFS** - For audio test fixtures (optional, only needed for development)

## Quick Start

```bash
# Clone the repository
git clone <repo-url>
cd guitabs

# Build the project
dotnet build

# Run tests to verify setup
dotnet test

# Transcribe an audio file (monophonic)
dotnet run --project src/CliTool -- path/to/your-audio.wav

# Transcribe with chord detection (polyphonic)
dotnet run --project src/CliTool -- path/to/your-audio.wav --polyphonic
```

## Usage

### Basic Commands

**Transcribe single notes (solos, melodies):**
```bash
dotnet run --project src/CliTool -- my-solo.wav
```

**Transcribe chords (strumming, fingerpicking):**
```bash
dotnet run --project src/CliTool -- my-chords.wav --polyphonic
```

### Command Line Options

```
dotnet run --project src/CliTool -- <audio-file> [OPTIONS]

Arguments:
  <audio-file>              Path to audio file (WAV, MP3, etc.)

Options:
  --polyphonic              Enable chord detection (default: false)
  --format <format>         Output format: 'tab', 'notes', or 'chords' (default: tab)
  --quantize <bool>         Apply rhythm quantization (default: true)
  --time-signature <sig>    Time signature like 4/4, 3/4, 6/8 (default: 4/4)
  --onsets <bool>           Use onset detection (default: true)
  --tuning <tuning>         Guitar tuning (default: EADGBE)
```

### Examples

**View timestamped notes with rhythm information:**
```bash
dotnet run --project src/CliTool -- my-solo.wav --format notes
```

**Transcribe chords with timing details:**
```bash
dotnet run --project src/CliTool -- my-song.wav --polyphonic --format chords
```

**Transcribe in 3/4 time:**
```bash
dotnet run --project src/CliTool -- waltz.wav --time-signature 3/4
```

**See raw timing without quantization:**
```bash
dotnet run --project src/CliTool -- test.wav --quantize false --format notes
```

## Output Formats

### Tab Format (default)
```
e|0-3-5-|
B|1-0-1-|
G|0-0-2-|
D|2-0-2-|
A|3-2-0-|
E|--3---|
```

### Notes Format
Shows detailed timing and rhythm information:
```
Detected tempo: 120.0 BPM (confidence: 0.85)
Time signature: 4/4

Measure  Beat  Time (s)  QTime (s)  Duration  MIDI  String  Fret  Conf
1        1     0.000     0.000      qtr       64    0       0     0.95
1        3     1.002     1.000      8th       65    0       1     0.92
```

### Chords Format
Shows chord information:
```
Detected tempo: 120.0 BPM
Time signature: 4/4

Measure  Beat  Time (s)  Duration  Notes
1        1     0.000     qtr       0:0, 1:1, 2:0, 3:2, 4:3
1        3     1.000     qtr       0:3, 1:0, 2:0, 3:0, 4:2, 5:3
```

## Project Structure

```
guitabs/
├── src/
│   ├── AudioDSP/          - Audio processing and pitch detection
│   │   ├── Yin.cs                  - YIN monophonic pitch detector
│   │   ├── OnsetDetector.cs        - Onset/attack detection
│   │   ├── RhythmAnalysis.cs       - Tempo and rhythm quantization
│   │   ├── PolyphonicPitchDetection.cs - Multi-pitch detection
│   │   └── AudioReader.cs          - FFmpeg audio file loading
│   ├── TabEngine/         - Guitar tablature domain logic
│   │   ├── Tunings.cs              - Guitar tuning definitions
│   │   ├── Mapping/NoteMapper.cs   - MIDI to fret mapping
│   │   └── Rendering/TabRenderer.cs - ASCII tab rendering
│   ├── Transcription/     - Orchestration and note detection
│   │   └── Transcriber.cs          - Main transcription pipeline
│   └── CliTool/           - Command-line interface
│       └── Program.cs              - CLI entry point
└── tests/
    ├── AudioDSP.Tests/    - 82 tests (pitch, onset, rhythm, polyphonic)
    ├── TabEngine.Tests/   - 42 tests (rendering, mapping)
    ├── Transcription.Tests/ - 17 tests (transcription pipeline)
    └── E2E.Tests/         - 3 end-to-end integration tests
```

## Development

### Running Tests
```bash
# Run all tests
dotnet test

# Run specific test suite
dotnet test --filter "FullyQualifiedName~YinTests"

# Run with verbose output
dotnet test --logger "console;verbosity=detailed"
```

### Building
```bash
# Debug build
dotnet build

# Release build
dotnet build -c Release
```

## Architecture

See `docs/ARCHITECTURE.md` for detailed architecture documentation.

**Key Design Principles:**
- Pure domain logic in TabEngine (no I/O)
- Deterministic algorithms where possible
- Dependency injection at edges
- Comprehensive test coverage

## Roadmap

See `docs/ROADMAP.md` for the complete roadmap.

**Current Status:** v0.4 complete (polyphonic detection)

**Completed:**
- ✅ v0.1 - Monophonic MVP (YIN pitch detection)
- ✅ v0.2 - Onset detection & note segmentation
- ✅ v0.3 - Rhythm quantization & musical timing
- ✅ v0.4 - Polyphonic pitch detection (chords)

**Future Enhancements:**
- v0.5 - Improved tab formatting (measure lines, chord names)
- v0.6 - Source separation (isolate guitar from full mixes)
- v0.7 - Tuning detection (auto-detect alternate tunings)
- v0.8 - ML-based polyphonic detection (ONNX models)
- v0.9 - Articulations (bends, slides, hammer-ons)
- v1.0 - Polish & distribution (dotnet tool, GUI)

## Known Limitations

- **Polyphonic detector** uses basic spectral analysis; ML models would improve accuracy
- **Tab formatting** is simple; lacks measure lines and chord name display
- **Standard tuning only** - tuning detection not yet implemented
- **No source separation** - works best with isolated guitar recordings
- **Requires FFmpeg** - must be installed separately

## Contributing

This project was developed as a learning exercise in AI-assisted development. Contributions are welcome!

## License

See LICENSE file for details.

## Documentation

- [Architecture](docs/ARCHITECTURE.md) - System design and structure
- [Roadmap](docs/ROADMAP.md) - Feature roadmap and status
- [Testing](docs/TESTING.md) - Testing strategy and guidelines
