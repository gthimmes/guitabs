
#nullable enable
namespace AudioDSP;

public interface IMonophonicPitchDetector
{
    /// <summary>Returns per-frame MIDI notes (int) and confidences [0..1]. Unvoiced -> null.</summary>
    IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate);
}

/// <summary>
/// Pitch utility functions for converting between Hz and MIDI note numbers.
/// </summary>
public static class PitchUtils
{
    /// <summary>
    /// Converts frequency in Hz to MIDI note number (A440 = MIDI 69).
    /// </summary>
    /// <param name="hz">Frequency in Hz</param>
    /// <returns>MIDI note number</returns>
    public static int HzToMidi(double hz)
    {
        if (hz <= 0) throw new ArgumentOutOfRangeException(nameof(hz), "Frequency must be positive");
        return (int)Math.Round(69.0 + 12.0 * Math.Log2(hz / 440.0));
    }

    /// <summary>
    /// Converts MIDI note number to frequency in Hz (MIDI 69 = A440).
    /// </summary>
    /// <param name="midi">MIDI note number</param>
    /// <returns>Frequency in Hz</returns>
    public static double MidiToHz(int midi)
    {
        return 440.0 * Math.Pow(2.0, (midi - 69.0) / 12.0);
    }
}

/// <summary>
/// YIN monophonic pitch detector implementation.
/// Based on: de Cheveigné, A., &amp; Kawahara, H. (2002). "YIN, a fundamental frequency estimator for speech and music."
/// </summary>
public sealed class YinPitchDetector : IMonophonicPitchDetector
{
    private const int DefaultFrameSize = 2048;
    private const int DefaultHopSize = 256;
    private const double DefaultThreshold = 0.15;
    private const double MinConfidence = 0.5; // Minimum confidence to consider pitch valid
    private const double MinFrequency = 80.0;
    private const double MaxFrequency = 1300.0;

    private readonly int _frameSize;
    private readonly int _hopSize;
    private readonly double _threshold;

    /// <summary>
    /// Creates a YIN pitch detector with specified parameters.
    /// </summary>
    /// <param name="frameSize">Size of analysis frame (default 2048)</param>
    /// <param name="hopSize">Hop size between frames (default 256)</param>
    /// <param name="threshold">Threshold for pitch detection (default 0.15)</param>
    public YinPitchDetector(int frameSize = DefaultFrameSize, int hopSize = DefaultHopSize, double threshold = DefaultThreshold)
    {
        if (frameSize <= 0) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (threshold < 0 || threshold > 1) throw new ArgumentOutOfRangeException(nameof(threshold));

        _frameSize = frameSize;
        _hopSize = hopSize;
        _threshold = threshold;
    }

    public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
    {
        if (monoSamples == null) throw new ArgumentNullException(nameof(monoSamples));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (monoSamples.Length == 0)
            return Array.Empty<(int? midi, float confidence)>();

        var results = new List<(int? midi, float confidence)>();
        var halfFrameSize = _frameSize / 2;

        // Process frames
        for (int frameStart = 0; frameStart + _frameSize <= monoSamples.Length; frameStart += _hopSize)
        {
            var frame = new float[_frameSize];
            Array.Copy(monoSamples, frameStart, frame, 0, _frameSize);

            var (frequency, confidence) = DetectPitchInFrame(frame, sampleRate);

            if (frequency.HasValue && confidence >= MinConfidence)
            {
                // Check if frequency is in valid range
                if (frequency.Value >= MinFrequency && frequency.Value <= MaxFrequency)
                {
                    var midi = HzToMidi(frequency.Value);
                    results.Add((midi, (float)confidence));
                }
                else
                {
                    results.Add((null, 0.0f));
                }
            }
            else
            {
                results.Add((null, 0.0f));
            }
        }

        return results;
    }

    /// <summary>
    /// Detects pitch in a single frame using the YIN algorithm.
    /// </summary>
    private (double? frequency, double confidence) DetectPitchInFrame(float[] frame, int sampleRate)
    {
        var halfSize = frame.Length / 2;
        var yinBuffer = new double[halfSize];

        // Step 1: Calculate difference function
        CalculateDifference(frame, yinBuffer);

        // Step 2: Calculate cumulative mean normalized difference function
        CalculateCumulativeMeanNormalizedDifference(yinBuffer);

        // Step 3: Absolute threshold to find the period
        var tauEstimate = AbsoluteThreshold(yinBuffer);

        if (tauEstimate == -1)
            return (null, 0.0);

        // Calculate confidence (inverse of the minimum value found)
        var confidence = 1.0 - yinBuffer[tauEstimate];

        // Step 4: Parabolic interpolation for better accuracy
        var betterTau = ParabolicInterpolation(yinBuffer, tauEstimate);

        // Convert period (tau) to frequency
        var frequency = sampleRate / betterTau;

        return (frequency, confidence);
    }

    /// <summary>
    /// Step 1: Calculates the difference function (autocorrelation-based).
    /// </summary>
    private void CalculateDifference(float[] frame, double[] yinBuffer)
    {
        for (int tau = 0; tau < yinBuffer.Length; tau++)
        {
            double sum = 0.0;
            for (int i = 0; i < yinBuffer.Length; i++)
            {
                double delta = frame[i] - frame[i + tau];
                sum += delta * delta;
            }
            yinBuffer[tau] = sum;
        }
    }

    /// <summary>
    /// Step 2: Calculates the cumulative mean normalized difference function.
    /// </summary>
    private void CalculateCumulativeMeanNormalizedDifference(double[] yinBuffer)
    {
        yinBuffer[0] = 1.0;

        double runningSum = 0.0;
        for (int tau = 1; tau < yinBuffer.Length; tau++)
        {
            runningSum += yinBuffer[tau];
            yinBuffer[tau] *= tau / runningSum;
        }
    }

    /// <summary>
    /// Step 3: Finds the first minimum below the threshold.
    /// </summary>
    private int AbsoluteThreshold(double[] yinBuffer)
    {
        // Start from tau=1 (skip tau=0 which is always 1.0 after normalization)
        for (int tau = 1; tau < yinBuffer.Length; tau++)
        {
            if (yinBuffer[tau] < _threshold)
            {
                // Found a value below threshold, now find the local minimum
                while (tau + 1 < yinBuffer.Length && yinBuffer[tau + 1] < yinBuffer[tau])
                {
                    tau++;
                }
                return tau;
            }
        }

        // If no value below threshold, find the global minimum
        int minTau = 1;
        double minVal = yinBuffer[1];
        for (int tau = 2; tau < yinBuffer.Length; tau++)
        {
            if (yinBuffer[tau] < minVal)
            {
                minVal = yinBuffer[tau];
                minTau = tau;
            }
        }

        // Only return if confidence is reasonable
        if (minVal < 1.0)
            return minTau;

        return -1;
    }

    /// <summary>
    /// Step 4: Parabolic interpolation for sub-sample accuracy.
    /// </summary>
    private double ParabolicInterpolation(double[] yinBuffer, int tau)
    {
        if (tau < 1 || tau >= yinBuffer.Length - 1)
            return tau;

        double s0 = yinBuffer[tau - 1];
        double s1 = yinBuffer[tau];
        double s2 = yinBuffer[tau + 1];

        // Parabolic interpolation formula
        double adjustment = 0.5 * (s0 - s2) / (s0 - 2.0 * s1 + s2);

        return tau + adjustment;
    }

    /// <summary>
    /// Convert frequency in Hz to MIDI note number.
    /// </summary>
    private int HzToMidi(double hz)
    {
        return PitchUtils.HzToMidi(hz);
    }
}
