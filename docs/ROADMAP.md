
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

### v0.5 Improved Tab Formatting
**Status:** ✅ Complete
- Professional web-style guitar tab output
- Measure lines (bar separators) with automatic grouping
- Chord names displayed above tab lines
- Duration-based spacing for visual rhythm representation
- Compact header with tempo, time signature, and tuning
- Clean horizontal layout with auto line wrapping

### v0.7 Tuning Detection
**Status:** ✅ Complete
- Automatic tuning detection from audio
- Support for 8 common tunings (Standard, Drop D, Drop C, Open G, DADGAD, Half/Whole step down, Drop B)
- Capo position detection (0-7 frets)
- Confidence scoring for tuning matches
- CLI integration with automatic detection and reporting
- Tab headers show detected tuning

### v0.8 ML-Based Polyphonic Detection
**Status:** ⚠️ Blocked - Requires CQT Preprocessing
- ✅ Integrated ONNX Runtime for .NET
- ✅ Added model download and caching infrastructure to ~/.guitabs/models/
- ✅ Implemented OnnxPolyphonicPitchDetector with proper error handling
- ❌ **Blocker:** Basic Pitch ONNX model requires Constant-Q Transform (CQT) preprocessing
  - The model expects preprocessed frequency features, not raw audio samples
  - Expected input: 43,844 CQT bins (about 2 seconds of processed features)
  - Need to implement: CQT + harmonic stacking preprocessing pipeline
- Currently falls back to SpectralPeakPolyphonicDetector

**Next Steps for v0.8:**
1. Implement CQT preprocessing (requires signal processing library like MathNet or custom implementation)
2. OR find an end-to-end ONNX model that accepts raw audio
3. OR use a different ML model (CREPE, MT3, etc.)

**Total Test Coverage:** 149 passing tests across all modules

---

## 🎯 Current State

**The project is a fully functional guitar transcription tool** that can:
- ✅ Transcribe single-note melodies (solos, leads)
- ⚠️ Transcribe chords (strumming, fingerpicking) - using spectral peak analysis
- ✅ Detect note onsets automatically
- ✅ Detect tempo automatically
- ✅ Quantize timing to musical grid
- ✅ Output professional web-style guitar tabs with measure lines and rhythm spacing
- ✅ Auto-detect guitar tuning including capo position
- ✅ Support 8 common tunings (Standard, Drop D, Drop C, Open G, DADGAD, etc.)
- ✅ Handle any audio format via FFmpeg (WAV, MP3, etc.)

**Limitations:**
- Polyphonic (chord) detection uses basic spectral peak analysis - many false positives from harmonics
- No ML models yet (Basic Pitch integration blocked on CQT preprocessing implementation)
- No source separation (won't work well with full band recordings - works best on isolated guitar)

---

## 🚀 Future Enhancements

### v0.6 Source Separation (Optional)
**Goal:** Isolate guitar from full band recordings
**Priority:** Low (nice-to-have)
**Status:** Not started

Tasks:
- Integrate audio source separation model (Demucs, Spleeter)
- Extract guitar/instrumental stems
- Add preprocessing step before pitch detection
- CLI option to enable/disable separation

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
