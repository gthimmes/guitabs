
#nullable enable
using System;
using System.IO;
using System.Linq;
using FFMpegCore;
using FFMpegCore.Pipes;

namespace AudioDSP;

/// <summary>
/// Result of audio file loading.
/// </summary>
public readonly record struct AudioData(float[] Samples, int SampleRate);

/// <summary>
/// Reads audio files using FFmpeg and converts them to 44.1kHz mono PCM float samples.
/// </summary>
public sealed class AudioReader
{
    private const int TargetSampleRate = 44100;

    /// <summary>
    /// Loads an audio file and transcodes it to 44.1kHz mono PCM.
    /// </summary>
    /// <param name="filePath">Path to the audio file</param>
    /// <returns>Audio data as float samples normalized to [-1, 1]</returns>
    /// <exception cref="ArgumentNullException">If filePath is null</exception>
    /// <exception cref="FileNotFoundException">If the file does not exist</exception>
    /// <exception cref="InvalidOperationException">If FFmpeg processing fails</exception>
    public AudioData Load(string filePath)
    {
        if (filePath == null)
            throw new ArgumentNullException(nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Audio file not found: {filePath}", filePath);

        try
        {
            // Use FFmpeg to decode audio to raw PCM
            using var outputStream = new MemoryStream();

            FFMpegArguments
                .FromFileInput(filePath)
                .OutputToPipe(new StreamPipeSink(outputStream), options => options
                    .WithAudioCodec("pcm_s16le")  // 16-bit PCM
                    .WithAudioSamplingRate(TargetSampleRate)
                    .WithCustomArgument("-ac 1")  // Mono
                    .ForceFormat("s16le"))        // Raw 16-bit PCM
                .ProcessSynchronously();

            // Convert 16-bit PCM to float samples normalized to [-1, 1]
            var pcmBytes = outputStream.ToArray();
            var samples = ConvertPcmToFloat(pcmBytes);

            return new AudioData(samples, TargetSampleRate);
        }
        catch (Exception ex) when (ex is not ArgumentNullException && ex is not FileNotFoundException)
        {
            throw new InvalidOperationException($"Failed to process audio file: {filePath}", ex);
        }
    }

    /// <summary>
    /// Converts 16-bit PCM byte array to normalized float array [-1, 1].
    /// </summary>
    private float[] ConvertPcmToFloat(byte[] pcmBytes)
    {
        if (pcmBytes.Length % 2 != 0)
            throw new InvalidOperationException("PCM byte array length must be even (16-bit samples)");

        var numSamples = pcmBytes.Length / 2;
        var samples = new float[numSamples];

        for (int i = 0; i < numSamples; i++)
        {
            // Read 16-bit signed integer (little-endian)
            short pcmValue = (short)(pcmBytes[i * 2] | (pcmBytes[i * 2 + 1] << 8));

            // Normalize to [-1, 1]
            samples[i] = pcmValue / 32768.0f;
        }

        return samples;
    }
}
