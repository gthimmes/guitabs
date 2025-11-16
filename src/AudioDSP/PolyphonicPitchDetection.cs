#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace AudioDSP;

/// <summary>
/// Represents multiple simultaneous pitches detected in a single frame.
/// </summary>
public readonly record struct PolyphonicFrame(
    IReadOnlyList<(int midi, float confidence)> Pitches
);

/// <summary>
/// Interface for polyphonic pitch detection algorithms.
/// </summary>
public interface IPolyphonicPitchDetector
{
    /// <summary>
    /// Detects multiple simultaneous pitches per frame.
    /// </summary>
    /// <param name="monoSamples">Mono audio samples</param>
    /// <param name="sampleRate">Sample rate in Hz</param>
    /// <returns>List of frames, each containing multiple detected pitches</returns>
    IReadOnlyList<PolyphonicFrame> DetectPolyphonic(float[] monoSamples, int sampleRate);
}

/// <summary>
/// Multi-peak spectral analysis polyphonic pitch detector.
/// Detects multiple pitches by finding peaks in the frequency spectrum.
/// Note: This is a basic approach. For production use, consider deep learning models like Basic Pitch.
/// </summary>
public sealed class SpectralPeakPolyphonicDetector : IPolyphonicPitchDetector
{
    private const int DefaultFrameSize = 4096; // Larger frame for better frequency resolution
    private const int DefaultHopSize = 512;
    private const int MaxSimultaneousPitches = 6; // Guitar has 6 strings
    private const double MinFrequency = 80.0; // Low E string (~82 Hz)
    private const double MaxFrequency = 700.0; // Reduced further - most guitar playing under 700 Hz
    private const double MinPeakConfidence = 0.65; // Much stricter threshold
    private const double HarmonicTolerance = 0.04; // Slightly looser for better matching
    private const double MinHarmonicRatio = 0.25; // Harmonics typically weaker
    private const int MaxMidi = 88; // E6 - reject high notes (above fret 12 on high e)
    private const double MinAbsoluteMagnitude = 50.0; // Absolute minimum magnitude threshold

    private readonly int _frameSize;
    private readonly int _hopSize;
    private readonly int _maxPitches;

    public SpectralPeakPolyphonicDetector(
        int frameSize = DefaultFrameSize,
        int hopSize = DefaultHopSize,
        int maxPitches = MaxSimultaneousPitches)
    {
        if (frameSize <= 0) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (maxPitches <= 0) throw new ArgumentOutOfRangeException(nameof(maxPitches));

        _frameSize = frameSize;
        _hopSize = hopSize;
        _maxPitches = maxPitches;
    }

    public IReadOnlyList<PolyphonicFrame> DetectPolyphonic(float[] monoSamples, int sampleRate)
    {
        if (monoSamples == null) throw new ArgumentNullException(nameof(monoSamples));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (monoSamples.Length == 0)
            return Array.Empty<PolyphonicFrame>();

        var frames = new List<PolyphonicFrame>();

        for (int frameStart = 0; frameStart + _frameSize <= monoSamples.Length; frameStart += _hopSize)
        {
            var frame = new float[_frameSize];
            Array.Copy(monoSamples, frameStart, frame, 0, _frameSize);

            var pitches = DetectPitchesInFrame(frame, sampleRate);

            // Only add frames that have at least one detected pitch
            // This dramatically reduces false positives from quiet sections
            if (pitches.Count > 0)
            {
                frames.Add(new PolyphonicFrame(pitches));
            }
            else
            {
                // Add empty frame to maintain timing alignment
                frames.Add(new PolyphonicFrame(Array.Empty<(int, float)>()));
            }
        }

        return frames;
    }

    /// <summary>
    /// Detects multiple pitches in a single frame using spectral peak analysis.
    /// </summary>
    private IReadOnlyList<(int midi, float confidence)> DetectPitchesInFrame(float[] frame, int sampleRate)
    {
        // Apply window
        ApplyHannWindow(frame);

        // Compute magnitude spectrum
        var spectrum = ComputeMagnitudeSpectrum(frame, sampleRate);

        if (spectrum.Count == 0)
            return Array.Empty<(int, float)>();

        // Find spectral peaks
        var peaks = FindSpectralPeaks(spectrum, sampleRate);

        if (peaks.Count == 0)
            return Array.Empty<(int, float)>();

        // Filter harmonics (keep only fundamental frequencies)
        var fundamentals = FilterHarmonics(peaks);

        if (fundamentals.Count == 0)
            return Array.Empty<(int, float)>();

        // Normalize magnitudes to [0, 1] based on max magnitude
        double maxMagnitude = fundamentals.Max(p => p.magnitude);
        if (maxMagnitude <= 0)
            return Array.Empty<(int, float)>();

        // Convert to MIDI and sort by confidence
        var pitches = fundamentals
            .Where(p => p.frequency >= MinFrequency && p.frequency <= MaxFrequency)
            .Select(p => (frequency: p.frequency, magnitude: p.magnitude / maxMagnitude, midi: PitchUtils.HzToMidi(p.frequency)))
            .Where(p => p.magnitude > MinPeakConfidence)
            .Where(p => p.midi <= MaxMidi) // Filter out unrealistically high notes
            .OrderByDescending(p => p.magnitude)
            .Take(_maxPitches)
            .Select(p => (midi: p.midi, confidence: (float)p.magnitude))
            .ToList();

        return pitches;
    }

    private void ApplyHannWindow(float[] frame)
    {
        int n = frame.Length;
        for (int i = 0; i < n; i++)
        {
            double window = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
            frame[i] *= (float)window;
        }
    }

    /// <summary>
    /// Computes magnitude spectrum with frequency bins.
    /// </summary>
    private List<(double frequency, double magnitude)> ComputeMagnitudeSpectrum(float[] frame, int sampleRate)
    {
        int numBins = frame.Length / 2;
        var spectrum = new List<(double, double)>();

        // Simple DFT for demonstration
        // In production, use FFT (FFTSharp, MathNet.Numerics, etc.)
        for (int k = 0; k < numBins; k++)
        {
            double real = 0.0;
            double imag = 0.0;

            // Only compute for frequencies in valid range
            double frequency = (double)k * sampleRate / frame.Length;
            if (frequency < MinFrequency || frequency > MaxFrequency)
                continue;

            for (int n = 0; n < frame.Length; n++)
            {
                double angle = -2.0 * Math.PI * k * n / frame.Length;
                real += frame[n] * Math.Cos(angle);
                imag += frame[n] * Math.Sin(angle);
            }

            double magnitude = Math.Sqrt(real * real + imag * imag);
            spectrum.Add((frequency, magnitude));
        }

        return spectrum;
    }

    /// <summary>
    /// Finds local maxima (peaks) in the spectrum.
    /// Uses stricter criteria to reduce false positives.
    /// </summary>
    private List<(double frequency, double magnitude)> FindSpectralPeaks(
        List<(double frequency, double magnitude)> spectrum,
        int sampleRate)
    {
        var peaks = new List<(double, double)>();

        if (spectrum.Count < 5)
            return peaks;

        // Find local maxima with very strict criteria
        for (int i = 2; i < spectrum.Count - 2; i++)
        {
            var (freq, mag) = spectrum[i];
            var (_, prevMag1) = spectrum[i - 1];
            var (_, prevMag2) = spectrum[i - 2];
            var (_, nextMag1) = spectrum[i + 1];
            var (_, nextMag2) = spectrum[i + 2];

            // Require being higher than 2 neighbors on each side
            // and exceeding BOTH relative and absolute minimum thresholds
            if (mag > prevMag1 && mag > prevMag2 &&
                mag > nextMag1 && mag > nextMag2 &&
                mag > MinAbsoluteMagnitude) // Absolute threshold to filter quiet frames
            {
                // Also require peak to be significantly higher than neighbors
                double avgNeighbor = (prevMag1 + prevMag2 + nextMag1 + nextMag2) / 4.0;
                if (mag > avgNeighbor * 1.5) // Peak must be at least 50% higher
                {
                    peaks.Add((freq, mag));
                }
            }
        }

        return peaks;
    }

    /// <summary>
    /// Filters out harmonics, keeping only fundamental frequencies.
    /// Uses multiple strategies: harmonic series detection, magnitude ratios, and subharmonic checking.
    /// </summary>
    private List<(double frequency, double magnitude)> FilterHarmonics(
        List<(double frequency, double magnitude)> peaks)
    {
        if (peaks.Count <= 1)
            return peaks;

        var fundamentals = new List<(double frequency, double magnitude)>();
        var sortedPeaks = peaks.OrderByDescending(p => p.magnitude).ToList();

        foreach (var peak in sortedPeaks)
        {
            bool isHarmonic = false;

            // Strategy 1: Check if this peak is a harmonic of any existing fundamental
            foreach (var fundamental in fundamentals)
            {
                // Check harmonic series (2x, 3x, 4x, 5x, 6x of fundamental)
                for (int harmonic = 2; harmonic <= 6; harmonic++)
                {
                    double expectedFreq = fundamental.frequency * harmonic;
                    double tolerance = expectedFreq * HarmonicTolerance;

                    if (Math.Abs(peak.frequency - expectedFreq) < tolerance)
                    {
                        // Additional check: harmonics should generally be weaker than fundamentals
                        // Allow some flexibility, but if peak is much stronger, it might be real
                        if (peak.magnitude < fundamental.magnitude * 2.0)
                        {
                            isHarmonic = true;
                            break;
                        }
                    }
                }

                if (isHarmonic)
                    break;
            }

            // Strategy 2: Check if any existing fundamental is a harmonic of this peak
            if (!isHarmonic)
            {
                var toRemove = new List<(double frequency, double magnitude)>();
                foreach (var fundamental in fundamentals)
                {
                    for (int harmonic = 2; harmonic <= 6; harmonic++)
                    {
                        double expectedFreq = peak.frequency * harmonic;
                        double tolerance = expectedFreq * HarmonicTolerance;

                        // If an existing "fundamental" is actually a harmonic of this peak
                        if (Math.Abs(fundamental.frequency - expectedFreq) < tolerance)
                        {
                            // If this peak is stronger, remove the harmonic and keep this as fundamental
                            if (peak.magnitude > fundamental.magnitude * MinHarmonicRatio)
                            {
                                toRemove.Add(fundamental);
                            }
                        }
                    }
                }

                // Remove false fundamentals that are actually harmonics
                foreach (var item in toRemove)
                {
                    fundamentals.Remove(item);
                }
            }

            if (!isHarmonic)
            {
                fundamentals.Add(peak);
            }
        }

        return fundamentals;
    }
}

/// <summary>
/// ONNX-based polyphonic pitch detector using Spotify's Basic Pitch model.
/// Provides more accurate multi-pitch detection than spectral peak analysis.
/// </summary>
public sealed class OnnxPolyphonicPitchDetector : IPolyphonicPitchDetector, IDisposable
{
    private const int ModelSampleRate = 22050; // Basic Pitch requires 22.05 kHz
    private const int WindowSize = 16384; // ~0.74s at 22050 Hz
    private const int HopSize = 4096; // ~0.186s overlap
    private const float OnsetThreshold = 0.5f;
    private const float FrameThreshold = 0.3f;
    private const int MinMidi = 21; // A0
    private const int MaxMidi = 108; // C8
    private const int NumPitchBins = MaxMidi - MinMidi + 1; // 88 piano keys

    private readonly Microsoft.ML.OnnxRuntime.InferenceSession _session;
    private readonly string _modelPath;

    public OnnxPolyphonicPitchDetector(string modelPath)
    {
        _modelPath = modelPath ?? throw new ArgumentNullException(nameof(modelPath));

        if (!File.Exists(modelPath))
            throw new FileNotFoundException($"ONNX model not found at: {modelPath}");

        try
        {
            // Create ONNX session with CPU provider
            var sessionOptions = new Microsoft.ML.OnnxRuntime.SessionOptions();
            _session = new Microsoft.ML.OnnxRuntime.InferenceSession(modelPath, sessionOptions);

            // Validate model input - Basic Pitch requires CQT preprocessing, not raw audio
            var inputMeta = _session.InputMetadata.First();
            var expectedDims = inputMeta.Value.Dimensions;

            // If the model expects > 20000 samples in dimension 1, it likely expects CQT features
            if (expectedDims.Length > 1 && expectedDims[1] > 20000)
            {
                throw new NotSupportedException(
                    $"This ONNX model requires preprocessed features (CQT), not raw audio. " +
                    $"Expected input shape: [{string.Join(", ", expectedDims)}]. " +
                    $"Basic Pitch ONNX models require Constant-Q Transform preprocessing, " +
                    $"which is not yet implemented. Use SpectralPeakPolyphonicDetector instead.");
            }
        }
        catch (Exception ex)
        {
            _session?.Dispose();
            throw new InvalidOperationException(
                $"Failed to load ONNX model from {modelPath}: {ex.Message}", ex);
        }
    }

    public IReadOnlyList<PolyphonicFrame> DetectPolyphonic(float[] monoSamples, int sampleRate)
    {
        if (monoSamples == null) throw new ArgumentNullException(nameof(monoSamples));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (monoSamples.Length == 0)
            return Array.Empty<PolyphonicFrame>();

        // Resample to 22050 Hz if needed
        float[] resampledAudio = sampleRate == ModelSampleRate
            ? monoSamples
            : ResampleAudio(monoSamples, sampleRate, ModelSampleRate);

        // Window the audio
        var windows = CreateWindows(resampledAudio);

        if (windows.Count == 0)
            return Array.Empty<PolyphonicFrame>();

        // Run inference on all windows
        var (noteActivations, onsetActivations) = RunInference(windows);

        // Convert model outputs to PolyphonicFrame format
        var frames = ConvertToFrames(noteActivations, onsetActivations);

        return frames;
    }

    /// <summary>
    /// Simple linear resampling (for production, use a proper resampler).
    /// </summary>
    private float[] ResampleAudio(float[] samples, int fromRate, int toRate)
    {
        if (fromRate == toRate)
            return samples;

        double ratio = (double)toRate / fromRate;
        int newLength = (int)(samples.Length * ratio);
        var resampled = new float[newLength];

        for (int i = 0; i < newLength; i++)
        {
            double sourceIndex = i / ratio;
            int index0 = (int)sourceIndex;
            int index1 = Math.Min(index0 + 1, samples.Length - 1);
            double fraction = sourceIndex - index0;

            resampled[i] = (float)(samples[index0] * (1 - fraction) + samples[index1] * fraction);
        }

        return resampled;
    }

    /// <summary>
    /// Creates overlapping windows from audio.
    /// </summary>
    private List<float[]> CreateWindows(float[] audio)
    {
        var windows = new List<float[]>();

        for (int start = 0; start + WindowSize <= audio.Length; start += HopSize)
        {
            var window = new float[WindowSize];
            Array.Copy(audio, start, window, 0, WindowSize);
            windows.Add(window);
        }

        // Handle last partial window if needed
        if (windows.Count == 0 && audio.Length > 0)
        {
            var window = new float[WindowSize];
            int copyLength = Math.Min(audio.Length, WindowSize);
            Array.Copy(audio, 0, window, 0, copyLength);
            windows.Add(window);
        }

        return windows;
    }

    /// <summary>
    /// Runs ONNX inference on audio windows.
    /// </summary>
    private (float[,] noteActivations, float[,] onsetActivations) RunInference(List<float[]> windows)
    {
        int numWindows = windows.Count;
        var allNoteActivations = new List<float[]>();
        var allOnsetActivations = new List<float[]>();

        foreach (var window in windows)
        {
            // Prepare input tensor: shape (1, WindowSize, 1)
            var inputTensor = new Microsoft.ML.OnnxRuntime.Tensors.DenseTensor<float>(
                new[] { 1, WindowSize, 1 });

            for (int i = 0; i < WindowSize; i++)
            {
                inputTensor[0, i, 0] = window[i];
            }

            // Create input
            var inputs = new List<Microsoft.ML.OnnxRuntime.NamedOnnxValue>
            {
                Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor(
                    _session.InputMetadata.Keys.First(), inputTensor)
            };

            // Run inference
            using var results = _session.Run(inputs);
            var outputs = results.ToList();

            // Basic Pitch outputs: contour (0), note (1), onset (2)
            // We primarily care about note and onset
            var noteOutput = outputs[1].AsEnumerable<float>().ToArray();
            var onsetOutput = outputs[2].AsEnumerable<float>().ToArray();

            allNoteActivations.Add(noteOutput);
            allOnsetActivations.Add(onsetOutput);
        }

        // Combine all windows' outputs
        // Each output has shape (time_steps, num_pitch_bins)
        // For simplicity, we'll take the first time step from each window
        int numFrames = allNoteActivations.Count;
        var noteActivations = new float[numFrames, NumPitchBins];
        var onsetActivations = new float[numFrames, NumPitchBins];

        for (int i = 0; i < numFrames; i++)
        {
            // Take first time step (or could average all time steps)
            for (int pitch = 0; pitch < Math.Min(NumPitchBins, allNoteActivations[i].Length); pitch++)
            {
                noteActivations[i, pitch] = allNoteActivations[i][pitch];
                onsetActivations[i, pitch] = allOnsetActivations[i][pitch];
            }
        }

        return (noteActivations, onsetActivations);
    }

    /// <summary>
    /// Converts model activations to PolyphonicFrame format.
    /// </summary>
    private IReadOnlyList<PolyphonicFrame> ConvertToFrames(
        float[,] noteActivations,
        float[,] onsetActivations)
    {
        int numFrames = noteActivations.GetLength(0);
        var frames = new List<PolyphonicFrame>();

        for (int frameIdx = 0; frameIdx < numFrames; frameIdx++)
        {
            var pitches = new List<(int midi, float confidence)>();

            for (int pitchIdx = 0; pitchIdx < NumPitchBins; pitchIdx++)
            {
                float noteConfidence = noteActivations[frameIdx, pitchIdx];
                float onsetConfidence = onsetActivations[frameIdx, pitchIdx];

                // A note is active if it exceeds the frame threshold
                // or if there's a strong onset
                bool isActive = noteConfidence >= FrameThreshold ||
                               onsetConfidence >= OnsetThreshold;

                if (isActive)
                {
                    int midiNote = MinMidi + pitchIdx;
                    float combinedConfidence = Math.Max(noteConfidence, onsetConfidence);
                    pitches.Add((midiNote, combinedConfidence));
                }
            }

            // Sort by confidence and limit to top 6 (guitar has 6 strings)
            var topPitches = pitches
                .OrderByDescending(p => p.confidence)
                .Take(6)
                .ToList();

            frames.Add(new PolyphonicFrame(topPitches));
        }

        return frames;
    }

    public void Dispose()
    {
        _session?.Dispose();
    }
}
