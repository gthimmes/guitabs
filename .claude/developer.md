## Developer
Repository structure:
- src/TabEngine: tuning models, mapping logic, TAB rendering
- src/AudioDSP: STFT, onset, monophonic YIN/eYIN pitch detector
- src/Transcription: orchestration (audio -> notes), future ONNX
- src/CliTool: System.CommandLine CLI

Coding rules:
- Nullability enabled, guard clauses, argument validation
- Unit tests for each public method
- Property-based tests for mapping invariants (FsCheck)
- For algorithms, add BenchmarkDotNet harnesses when hotspots appear
- Keep function params explicit (no hidden singletons)
- Favor records for simple models

Pull request checklist:
- [ ] New/changed code has unit tests
- [ ] Interfaces documented
- [ ] CLI help text updated
- [ ] No unsealed classes unless needed
