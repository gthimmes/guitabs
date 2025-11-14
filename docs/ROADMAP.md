
# Roadmap

## ✅ Completed Features

### v0.1 Monophonic MVP (YIN)
**Status:** ✅ Complete
- YIN pitch detection algorithm for single-note transcription
- Standard tuning support
- Basic ASCII TAB output
- AudioReader with FFmpeg integration
- Full test coverage (83 tests)

### v0.2 Onset Detection & Note Segmentation
**Status:** ✅ Complete
- Spectral flux onset detector with adaptive thresholding
- Note segmentation logic pairing onsets with pitch data
- Discrete note output instead of continuous frames
- 11 onset detection tests
- CLI updated with `--onsets` flag

### v0.3 Rhythm Quantization & Musical Timing
**Status:** ✅ Complete
- Tempo detection via onset interval analysis (60-200 BPM range)
- Beat tracking and grid alignment
- Note quantization to musical subdivisions (16th, 8th, quarter, half, whole, dotted)
- Time signature support (4/4, 3/4, 6/8, custom)
- Beat and measure number calculation
- 29 rhythm analysis tests
- CLI updated with `--quantize` and `--time-signature` flags

### v0.4 Polyphonic Pitch Detection
**Status:** ✅ Complete
- SpectralPeakPolyphonicDetector for multi-pitch detection
- Harmonic filtering to identify fundamental frequencies
- Chord data structures (DetectedChord)
- Polyphonic transcription pipeline
- Chord rhythm quantization
- Vertically aligned chord rendering in tabs
- 12 polyphonic detection tests
- CLI updated with `--polyphonic` and `--format chords` flags
- Placeholder for ONNX-based detectors (future ML models)

**Total Test Coverage:** 144 passing tests across all modules

---

## 🎯 Current State

**The project is a fully functional guitar transcription tool** that can:
- ✅ Transcribe single-note melodies (solos, leads)
- ✅ Transcribe chords (strumming, fingerpicking)
- ✅ Detect note onsets automatically
- ✅ Detect tempo automatically
- ✅ Quantize timing to musical grid
- ✅ Output as ASCII tabs or timestamped note lists
- ✅ Handle any audio format via FFmpeg (WAV, MP3, etc.)

**Limitations:**
- Polyphonic detector is basic (spectral peak analysis); production use would benefit from ML models
- Tab formatting is simple; could be enhanced with measure lines, chord names, rhythm notation
- Standard tuning only (detection not implemented)
- No source separation (won't work well with full band recordings)

---

## 🚀 Future Enhancements

### v0.5 Improved Tab Formatting
**Goal:** Professional web-style guitar tab output
**Priority:** Medium

Tasks:
- Add measure lines (bar separators)
- Display chord names above measures
- Show beat/rhythm indicators
- Better spacing to show note duration visually
- Header with tempo, time signature, tuning
- Measure numbers

### v0.6 Source Separation (Optional)
**Goal:** Isolate guitar from full band recordings
**Priority:** Low (nice-to-have)

Tasks:
- Integrate audio source separation model (Demucs, Spleeter)
- Extract guitar/instrumental stems
- Add preprocessing step before pitch detection
- CLI option to enable/disable separation

### v0.7 Tuning Detection
**Goal:** Automatically detect guitar tuning
**Priority:** Medium

Tasks:
- Implement tuning detection across common tunings
  - Standard, Drop D, Drop C, Open G, DADGAD, etc.
- Detect capo position
- Add confidence scoring
- Update CLI to report detected tuning

### v0.8 ML-Based Polyphonic Detection (Optional)
**Goal:** Improve chord detection accuracy
**Priority:** Low (current works, but could be better)

Tasks:
- Integrate ONNX Runtime
- Add pre-trained model support (Basic Pitch, MT3, etc.)
- Model download and caching
- Fallback to spectral detector if model unavailable

### v0.9 Articulations & Advanced Features
**Goal:** Detect guitar-specific techniques
**Priority:** Low

Tasks:
- Hammer-ons and pull-offs
- Slides
- Bends
- Vibrato
- Palm muting

### v1.0 Polish & Distribution
**Goal:** Package for easy distribution and use
**Priority:** Medium

Tasks:
- Package as `dotnet tool` for easy installation
- Add GUI option (WinUI/MAUI)
- Improve error handling and user feedback
- Add progress indicators for long files
- Comprehensive documentation and examples
- Example audio files
