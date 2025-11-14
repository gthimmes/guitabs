#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace AudioDSP;

/// <summary>
/// Represents a detected onset (note attack) in the audio.
/// </summary>
public readonly record struct Onset(double TimeSeconds, float Strength);

/// <summary>
/// Interface for onset detection algorithms.
/// </summary>
public interface IOnsetDetector
{
    /// <summary>
    /// Detects onset times (note attacks) in the audio signal.
    /// </summary>
    /// <param name="monoSamples">Mono audio samples normalized to [-1, 1]</param>
    /// <param name="sampleRate">Sample rate in Hz</param>
    /// <returns>List of detected onsets with timestamps in seconds</returns>
    IReadOnlyList<Onset> Detect(float[] monoSamples, int sampleRate);
}

/// <summary>
/// Energy-based onset detector using spectral flux and adaptive thresholding.
/// Detects note attacks by analyzing changes in signal energy and spectral content.
/// </summary>
public sealed class SpectralFluxOnsetDetector : IOnsetDetector
{
    private const int DefaultFrameSize = 2048;
    private const int DefaultHopSize = 256;
    private const double DefaultThreshold = 0.3;
    private const double DefaultPreAvgSeconds = 0.1; // Average energy before peak
    private const double DefaultPostAvgSeconds = 0.05; // Average energy after peak
    private const double DefaultWaitSeconds = 0.05; // Minimum time between onsets

    private readonly int _frameSize;
    private readonly int _hopSize;
    private readonly double _threshold;
    private readonly double _preAvgSeconds;
    private readonly double _postAvgSeconds;
    private readonly double _waitSeconds;

    /// <summary>
    /// Creates an onset detector with specified parameters.
    /// </summary>
    /// <param name="frameSize">Size of analysis frame (default 2048)</param>
    /// <param name="hopSize">Hop size between frames (default 256)</param>
    /// <param name="threshold">Threshold multiplier for peak detection (default 0.3)</param>
    /// <param name="preAvgSeconds">Pre-average window in seconds (default 0.1)</param>
    /// <param name="postAvgSeconds">Post-average window in seconds (default 0.05)</param>
    /// <param name="waitSeconds">Minimum time between onsets in seconds (default 0.05)</param>
    public SpectralFluxOnsetDetector(
        int frameSize = DefaultFrameSize,
        int hopSize = DefaultHopSize,
        double threshold = DefaultThreshold,
        double preAvgSeconds = DefaultPreAvgSeconds,
        double postAvgSeconds = DefaultPostAvgSeconds,
        double waitSeconds = DefaultWaitSeconds)
    {
        if (frameSize <= 0) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (threshold < 0) throw new ArgumentOutOfRangeException(nameof(threshold));
        if (preAvgSeconds < 0) throw new ArgumentOutOfRangeException(nameof(preAvgSeconds));
        if (postAvgSeconds < 0) throw new ArgumentOutOfRangeException(nameof(postAvgSeconds));
        if (waitSeconds < 0) throw new ArgumentOutOfRangeException(nameof(waitSeconds));

        _frameSize = frameSize;
        _hopSize = hopSize;
        _threshold = threshold;
        _preAvgSeconds = preAvgSeconds;
        _postAvgSeconds = postAvgSeconds;
        _waitSeconds = waitSeconds;
    }

    public IReadOnlyList<Onset> Detect(float[] monoSamples, int sampleRate)
    {
        if (monoSamples == null) throw new ArgumentNullException(nameof(monoSamples));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (monoSamples.Length == 0)
            return Array.Empty<Onset>();

        // Step 1: Compute spectral flux envelope
        var fluxEnvelope = ComputeSpectralFlux(monoSamples, sampleRate);

        if (fluxEnvelope.Count == 0)
            return Array.Empty<Onset>();

        // Step 2: Apply adaptive thresholding and peak picking
        var onsets = PickPeaks(fluxEnvelope, sampleRate);

        return onsets;
    }

    /// <summary>
    /// Computes spectral flux (change in magnitude spectrum) for each frame.
    /// </summary>
    private List<(double timeSeconds, float flux)> ComputeSpectralFlux(float[] samples, int sampleRate)
    {
        var envelope = new List<(double, float)>();
        float[]? previousMagnitudes = null;

        for (int frameStart = 0; frameStart + _frameSize <= samples.Length; frameStart += _hopSize)
        {
            var frame = new float[_frameSize];
            Array.Copy(samples, frameStart, frame, 0, _frameSize);

            // Apply Hann window
            ApplyHannWindow(frame);

            // Compute magnitude spectrum
            var magnitudes = ComputeMagnitudeSpectrum(frame);

            // Compute spectral flux (sum of positive differences)
            float flux = 0.0f;
            if (previousMagnitudes != null)
            {
                for (int i = 0; i < magnitudes.Length; i++)
                {
                    float diff = magnitudes[i] - previousMagnitudes[i];
                    if (diff > 0)
                        flux += diff;
                }
            }

            double timeSeconds = (double)frameStart / sampleRate;
            envelope.Add((timeSeconds, flux));

            previousMagnitudes = magnitudes;
        }

        return envelope;
    }

    /// <summary>
    /// Applies Hann window to the frame for better frequency resolution.
    /// </summary>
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
    /// Computes magnitude spectrum from time-domain frame.
    /// Uses a simple DFT for lower frequencies (sufficient for onset detection).
    /// </summary>
    private float[] ComputeMagnitudeSpectrum(float[] frame)
    {
        // For onset detection, we only need lower frequencies
        // Compute magnitude spectrum for first half of FFT bins
        int numBins = frame.Length / 2;
        var magnitudes = new float[numBins];

        for (int k = 0; k < numBins; k++)
        {
            double real = 0.0;
            double imag = 0.0;

            // Simple DFT (not optimized, but sufficient for onset detection)
            // For production, consider using FFTSharp or similar library
            for (int n = 0; n < frame.Length; n++)
            {
                double angle = -2.0 * Math.PI * k * n / frame.Length;
                real += frame[n] * Math.Cos(angle);
                imag += frame[n] * Math.Sin(angle);
            }

            magnitudes[k] = (float)Math.Sqrt(real * real + imag * imag);
        }

        return magnitudes;
    }

    /// <summary>
    /// Picks peaks from the flux envelope using adaptive thresholding.
    /// </summary>
    private IReadOnlyList<Onset> PickPeaks(List<(double timeSeconds, float flux)> envelope, int sampleRate)
    {
        var onsets = new List<Onset>();

        int preAvgFrames = (int)(_preAvgSeconds * sampleRate / _hopSize);
        int postAvgFrames = (int)(_postAvgSeconds * sampleRate / _hopSize);
        int waitFrames = (int)(_waitSeconds * sampleRate / _hopSize);

        double lastOnsetTime = -_waitSeconds;

        for (int i = 0; i < envelope.Count; i++)
        {
            var (time, flux) = envelope[i];

            // Compute local average before and after current frame
            double preAvg = ComputeLocalAverage(envelope, i, -preAvgFrames, 0);
            double postAvg = ComputeLocalAverage(envelope, i, 1, postAvgFrames);

            // Adaptive threshold: current flux must exceed pre-average by threshold factor
            // and be greater than post-average (to ensure it's a peak)
            double threshold = preAvg + _threshold * (preAvg + 1e-6);

            if (flux > threshold && flux > postAvg)
            {
                // Ensure minimum wait time between onsets
                if (time - lastOnsetTime >= _waitSeconds)
                {
                    onsets.Add(new Onset(time, flux));
                    lastOnsetTime = time;
                }
            }
        }

        return onsets;
    }

    /// <summary>
    /// Computes average flux in a local window.
    /// </summary>
    private double ComputeLocalAverage(List<(double timeSeconds, float flux)> envelope, int centerIndex, int startOffset, int endOffset)
    {
        int startIdx = Math.Max(0, centerIndex + startOffset);
        int endIdx = Math.Min(envelope.Count - 1, centerIndex + endOffset);

        if (startIdx >= endIdx)
            return 0.0;

        double sum = 0.0;
        int count = 0;

        for (int i = startIdx; i <= endIdx; i++)
        {
            sum += envelope[i].flux;
            count++;
        }

        return count > 0 ? sum / count : 0.0;
    }
}
