#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using TabEngine;
using TabEngine.Mapping;

namespace Transcription.BasicPitch;

/// <summary>
/// Native C# implementation of Basic Pitch using ONNX Runtime.
/// This eliminates the Python dependency for audio transcription.
/// </summary>
public sealed class NativeBasicPitchTranscriber : IDisposable
{
    // Basic Pitch model constants
    private const int SampleRate = 22050;
    private const int AudioNSamples = 43844; // ~2 seconds at 22050 Hz
    private const int FftHop = 256;
    private const int MidiOffset = 21; // A0
    private const int NumMidiPitches = 88; // A0 to C8
    private const float AnnotationsFps = SampleRate / (float)FftHop; // ~86.13

    private readonly InferenceSession? _session;
    private readonly string? _modelPath;
    private readonly BasicPitchOptions _options;
    private bool _disposed;

    /// <summary>
    /// Creates a new native Basic Pitch transcriber.
    /// </summary>
    /// <param name="modelPath">Path to the Basic Pitch ONNX model file.</param>
    /// <param name="options">Transcription options.</param>
    public NativeBasicPitchTranscriber(string? modelPath = null, BasicPitchOptions? options = null)
    {
        _options = options ?? new BasicPitchOptions();
        _modelPath = modelPath ?? FindDefaultModelPath();

        if (_modelPath != null && File.Exists(_modelPath))
        {
            try
            {
                var sessionOptions = new SessionOptions();
                sessionOptions.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
                _session = new InferenceSession(_modelPath, sessionOptions);
            }
            catch
            {
                _session = null;
            }
        }
    }

    /// <summary>
    /// Whether the native transcriber is available (model loaded successfully).
    /// </summary>
    public bool IsAvailable => _session != null;

    /// <summary>
    /// Finds the default model path from common locations.
    /// </summary>
    private static string? FindDefaultModelPath()
    {
        var possiblePaths = new[]
        {
            // Bundled with application
            Path.Combine(AppContext.BaseDirectory, "models", "basic_pitch_nmp.onnx"),
            Path.Combine(AppContext.BaseDirectory, "basic_pitch_nmp.onnx"),

            // User's Python installation
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "Python", "Python312", "Lib", "site-packages",
                "basic_pitch", "saved_models", "icassp_2022", "nmp.onnx"),

            // Common pip install locations on Windows
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Python", "Python312", "site-packages",
                "basic_pitch", "saved_models", "icassp_2022", "nmp.onnx"),
        };

        return possiblePaths.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Transcribes audio samples to MIDI notes.
    /// </summary>
    /// <param name="audioSamples">Mono audio samples at any sample rate.</param>
    /// <param name="inputSampleRate">Sample rate of input audio.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of detected notes with timing, pitch, and confidence.</returns>
    public Task<IReadOnlyList<BasicPitchNote>> TranscribeAsync(
        float[] audioSamples,
        int inputSampleRate,
        CancellationToken cancellationToken = default)
    {
        if (_session == null)
        {
            throw new InvalidOperationException("Basic Pitch model not loaded. Check if model file exists.");
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Step 1: Resample to 22050 Hz if needed
            var resampledAudio = inputSampleRate == SampleRate
                ? audioSamples
                : Resample(audioSamples, inputSampleRate, SampleRate);

            // Step 2: Process in overlapping windows
            var allNotes = new List<BasicPitchNote>();
            int hopSamples = AudioNSamples / 2; // 50% overlap

            for (int start = 0; start < resampledAudio.Length; start += hopSamples)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int end = Math.Min(start + AudioNSamples, resampledAudio.Length);
                var windowSamples = new float[AudioNSamples];
                Array.Copy(resampledAudio, start, windowSamples, 0, end - start);

                // Run inference on this window
                var windowNotes = ProcessWindow(windowSamples, start / (float)SampleRate);

                // Merge overlapping notes
                MergeNotes(allNotes, windowNotes);
            }

            // Apply minimum duration filter
            var filteredNotes = allNotes
                .Where(n => n.DurationMs >= _options.MinimumNoteLengthMs)
                .OrderBy(n => n.StartTimeSeconds)
                .ToList();

            return (IReadOnlyList<BasicPitchNote>)filteredNotes;
        }, cancellationToken);
    }

    /// <summary>
    /// Process a single window of audio samples.
    /// </summary>
    private List<BasicPitchNote> ProcessWindow(float[] samples, float timeOffset)
    {
        var notes = new List<BasicPitchNote>();

        if (_session == null) return notes;

        try
        {
            // Create input tensor: shape [1, samples]
            var inputTensor = new DenseTensor<float>(samples, new[] { 1, samples.Length });
            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("input", inputTensor)
            };

            using var results = _session.Run(inputs);

            // Get output tensors
            var noteOutput = results.FirstOrDefault(r => r.Name == "note")?.AsTensor<float>();
            var onsetOutput = results.FirstOrDefault(r => r.Name == "onset")?.AsTensor<float>();

            if (noteOutput == null) return notes;

            // Convert tensor outputs to note events
            notes = DecodeNotes(noteOutput, onsetOutput, timeOffset);
        }
        catch
        {
            // Inference failed, return empty
        }

        return notes;
    }

    /// <summary>
    /// Decode the neural network output tensors into note events.
    /// </summary>
    private List<BasicPitchNote> DecodeNotes(
        Tensor<float> noteTensor,
        Tensor<float>? onsetTensor,
        float timeOffset)
    {
        var notes = new List<BasicPitchNote>();

        var shape = noteTensor.Dimensions.ToArray();
        if (shape.Length < 2) return notes;

        int numFrames = shape[^2];
        int numPitches = shape[^1];

        float frameTime = 1.0f / AnnotationsFps;

        // Track active notes for each pitch
        var activeNotes = new Dictionary<int, (float startTime, float sumConfidence, int frames)>();

        for (int frame = 0; frame < numFrames; frame++)
        {
            float currentTime = timeOffset + frame * frameTime;

            for (int pitch = 0; pitch < Math.Min(numPitches, NumMidiPitches); pitch++)
            {
                float noteProb = GetTensorValue(noteTensor, frame, pitch);
                float onsetProb = onsetTensor != null ? GetTensorValue(onsetTensor, frame, pitch) : 0;

                int midiNote = pitch + MidiOffset;
                bool isActive = noteProb >= _options.FrameThreshold;
                bool isOnset = onsetProb >= _options.OnsetThreshold;

                if (isOnset || (isActive && !activeNotes.ContainsKey(midiNote)))
                {
                    // Start new note
                    if (activeNotes.ContainsKey(midiNote))
                    {
                        // End previous note
                        var prev = activeNotes[midiNote];
                        float duration = currentTime - prev.startTime;
                        float avgConfidence = prev.sumConfidence / prev.frames;

                        notes.Add(new BasicPitchNote(
                            midiNote,
                            prev.startTime,
                            duration,
                            avgConfidence));
                    }

                    activeNotes[midiNote] = (currentTime, noteProb, 1);
                }
                else if (isActive && activeNotes.ContainsKey(midiNote))
                {
                    // Continue note
                    var current = activeNotes[midiNote];
                    activeNotes[midiNote] = (current.startTime, current.sumConfidence + noteProb, current.frames + 1);
                }
                else if (!isActive && activeNotes.ContainsKey(midiNote))
                {
                    // End note
                    var prev = activeNotes[midiNote];
                    float duration = currentTime - prev.startTime;
                    float avgConfidence = prev.sumConfidence / prev.frames;

                    notes.Add(new BasicPitchNote(
                        midiNote,
                        prev.startTime,
                        duration,
                        avgConfidence));

                    activeNotes.Remove(midiNote);
                }
            }
        }

        // End any remaining active notes
        float endTime = timeOffset + numFrames * frameTime;
        foreach (var kvp in activeNotes)
        {
            float duration = endTime - kvp.Value.startTime;
            float avgConfidence = kvp.Value.sumConfidence / kvp.Value.frames;

            notes.Add(new BasicPitchNote(
                kvp.Key,
                kvp.Value.startTime,
                duration,
                avgConfidence));
        }

        return notes;
    }

    private static float GetTensorValue(Tensor<float> tensor, int frame, int pitch)
    {
        var dims = tensor.Dimensions.ToArray();

        // Handle different tensor shapes: [frames, pitches] or [1, frames, pitches]
        if (dims.Length == 2)
        {
            return tensor[frame, pitch];
        }
        else if (dims.Length == 3)
        {
            return tensor[0, frame, pitch];
        }

        return 0;
    }

    /// <summary>
    /// Merge overlapping notes from different windows.
    /// </summary>
    private static void MergeNotes(List<BasicPitchNote> existing, List<BasicPitchNote> newNotes)
    {
        foreach (var newNote in newNotes)
        {
            // Check for overlapping note with same pitch
            var overlap = existing.FirstOrDefault(n =>
                n.MidiPitch == newNote.MidiPitch &&
                Math.Abs(n.EndTimeSeconds - newNote.StartTimeSeconds) < 0.05);

            if (overlap.MidiPitch == newNote.MidiPitch && overlap.DurationSeconds > 0)
            {
                // Merge: extend existing note
                existing.Remove(overlap);
                var merged = new BasicPitchNote(
                    overlap.MidiPitch,
                    overlap.StartTimeSeconds,
                    newNote.EndTimeSeconds - overlap.StartTimeSeconds,
                    (overlap.Confidence + newNote.Confidence) / 2);
                existing.Add(merged);
            }
            else
            {
                existing.Add(newNote);
            }
        }
    }

    /// <summary>
    /// Simple linear interpolation resampling.
    /// </summary>
    private static float[] Resample(float[] input, int inputRate, int outputRate)
    {
        if (inputRate == outputRate) return input;

        double ratio = (double)inputRate / outputRate;
        int outputLength = (int)(input.Length / ratio);
        var output = new float[outputLength];

        for (int i = 0; i < outputLength; i++)
        {
            double srcIndex = i * ratio;
            int srcLow = (int)srcIndex;
            int srcHigh = Math.Min(srcLow + 1, input.Length - 1);
            float fraction = (float)(srcIndex - srcLow);

            output[i] = input[srcLow] * (1 - fraction) + input[srcHigh] * fraction;
        }

        return output;
    }

    /// <summary>
    /// Transcribes an audio file and returns detected notes mapped to guitar positions.
    /// </summary>
    public async Task<BasicPitchResult> TranscribeFileAsync(
        string audioFilePath,
        Tuning tuning,
        int capo = 0,
        int maxFret = 20,
        bool useViterbi = true,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(audioFilePath))
        {
            throw new FileNotFoundException("Audio file not found", audioFilePath);
        }

        // Load audio file (using NAudio via AudioDSP)
        var reader = new AudioDSP.AudioReader();
        var audioData = reader.Load(audioFilePath);

        // Transcribe
        var notes = await TranscribeAsync(audioData.Samples, audioData.SampleRate, cancellationToken);

        // Map to guitar positions
        var optimizer = useViterbi
            ? new ViterbiTabOptimizer(tuning, capo, maxFret)
            : null;

        var detectedNotes = new List<DetectedNote>();
        var midiPitches = notes.Select(n => n.MidiPitch).ToArray();

        FretPosition[]? optimizedPositions = null;
        if (optimizer != null && midiPitches.Length > 0)
        {
            optimizedPositions = optimizer.OptimizeNoteSequence(midiPitches);
        }

        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            FretPosition? position = null;

            if (optimizedPositions != null && i < optimizedPositions.Length)
            {
                var pos = optimizedPositions[i];
                if (pos.StringIndex >= 0)
                {
                    position = pos;
                }
            }

            if (position == null)
            {
                // Fallback to simple mapping
                var mapping = NoteMapper.TryMapPitch(note.MidiPitch, capo, maxFret, tuning.OpenStringMidi);
                if (mapping.HasValue)
                {
                    position = new FretPosition(mapping.Value.stringIndex, mapping.Value.fret);
                }
            }

            if (position.HasValue)
            {
                detectedNotes.Add(new DetectedNote(
                    StartTimeSeconds: note.StartTimeSeconds,
                    DurationSeconds: note.DurationSeconds,
                    MidiNote: note.MidiPitch,
                    Confidence: note.Confidence,
                    StringIndex: position.Value.StringIndex,
                    Fret: position.Value.Fret
                ));
            }
        }

        double duration = notes.Count > 0 ? notes.Max(n => n.EndTimeSeconds) : 0;

        return new BasicPitchResult
        {
            Success = true,
            Notes = detectedNotes,
            Chords = Array.Empty<DetectedChord>(),
            MidiFilePath = string.Empty, // No MIDI file for native transcription
            DurationSeconds = duration
        };
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _session?.Dispose();
            _disposed = true;
        }
    }
}

/// <summary>
/// Represents a note detected by Basic Pitch.
/// </summary>
public readonly record struct BasicPitchNote(
    int MidiPitch,
    float StartTimeSeconds,
    float DurationSeconds,
    float Confidence,
    PitchModulation.PitchModulationInfo? Modulation = null)
{
    /// <summary>Duration in milliseconds.</summary>
    public float DurationMs => DurationSeconds * 1000;

    /// <summary>End time in seconds.</summary>
    public float EndTimeSeconds => StartTimeSeconds + DurationSeconds;

    /// <summary>Whether this note has pitch modulation (bend/vibrato).</summary>
    public bool HasModulation => Modulation.HasValue && Modulation.Value.Type != PitchModulation.ModulationType.None;
}
