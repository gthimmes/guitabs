
# Architecture

## Modules
- **TabEngine** (pure domain): tunings, mapping, TAB/MIDI export (later).
- **AudioDSP**: STFT, onset, YIN monophonic pitch.
- **Transcription**: orchestration from audio → notes → mapping.
- **CliTool**: System.CommandLine for CLI UX.

## Principles
- Pure domain logic (no IO) in TabEngine.
- Deterministic algorithms where possible.
- All dependencies via interfaces; DI only at the edges.
