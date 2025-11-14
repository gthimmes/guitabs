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
    private const double MinFrequency = 80.0; // Low E string
    private const double MaxFrequency = 1300.0; // High frets
    private const double MinPeakConfidence = 0.3;
    private const double HarmonicTolerance = 0.02; // 2% frequency tolerance for harmonic detection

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
            frames.Add(new PolyphonicFrame(pitches));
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
            .Select(p => (frequency: p.frequency, magnitude: p.magnitude / maxMagnitude))
            .Where(p => p.magnitude > MinPeakConfidence)
            .OrderByDescending(p => p.magnitude)
            .Take(_maxPitches)
            .Select(p => (midi: PitchUtils.HzToMidi(p.frequency), confidence: (float)p.magnitude))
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
    /// </summary>
    private List<(double frequency, double magnitude)> FindSpectralPeaks(
        List<(double frequency, double magnitude)> spectrum,
        int sampleRate)
    {
        var peaks = new List<(double, double)>();

        if (spectrum.Count < 3)
            return peaks;

        // Find local maxima
        for (int i = 1; i < spectrum.Count - 1; i++)
        {
            var (freq, mag) = spectrum[i];
            var (_, prevMag) = spectrum[i - 1];
            var (_, nextMag) = spectrum[i + 1];

            // Local maximum
            if (mag > prevMag && mag > nextMag && mag > 0.01)
            {
                peaks.Add((freq, mag));
            }
        }

        return peaks;
    }

    /// <summary>
    /// Filters out harmonics, keeping only fundamental frequencies.
    /// A peak is considered a harmonic if it's close to an integer multiple of a stronger peak.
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

            // Check if this peak is a harmonic of any existing fundamental
            foreach (var fundamental in fundamentals)
            {
                // Check if peak frequency is close to 2x, 3x, 4x, etc. of fundamental
                for (int harmonic = 2; harmonic <= 8; harmonic++)
                {
                    double expectedFreq = fundamental.frequency * harmonic;
                    double tolerance = expectedFreq * HarmonicTolerance;

                    if (Math.Abs(peak.frequency - expectedFreq) < tolerance)
                    {
                        isHarmonic = true;
                        break;
                    }
                }

                if (isHarmonic)
                    break;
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
/// Placeholder for ONNX-based polyphonic pitch detector (e.g., Basic Pitch, MT3).
/// Requires ONNX Runtime and pre-trained model files.
/// </summary>
public sealed class OnnxPolyphonicPitchDetector : IPolyphonicPitchDetector
{
    private readonly string _modelPath;

    public OnnxPolyphonicPitchDetector(string modelPath)
    {
        _modelPath = modelPath ?? throw new ArgumentNullException(nameof(modelPath));
    }

    public IReadOnlyList<PolyphonicFrame> DetectPolyphonic(float[] monoSamples, int sampleRate)
    {
        // TODO: Implement ONNX Runtime integration
        // 1. Load ONNX model from _modelPath
        // 2. Preprocess audio (resample, normalize as needed by model)
        // 3. Run inference
        // 4. Post-process output to PolyphonicFrame format

        throw new NotImplementedException(
            "ONNX-based polyphonic pitch detection requires ONNX Runtime integration. " +
            "Use SpectralPeakPolyphonicDetector as a basic alternative, or implement ONNX model loading.");
    }
}
