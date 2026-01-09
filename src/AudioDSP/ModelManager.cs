#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace AudioDSP;

/// <summary>
/// Manages download and caching of ML models for audio processing.
/// </summary>
public sealed class ModelManager
{
    private const string BasicPitchModelUrl =
        "https://raw.githubusercontent.com/spotify/basic-pitch/main/basic_pitch/saved_models/icassp_2022/nmp.onnx";

    private static readonly string DefaultModelDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".guitabs",
        "models"
    );

    private readonly string _modelDirectory;
    private readonly HttpClient _httpClient;

    public ModelManager(string? modelDirectory = null, HttpClient? httpClient = null)
    {
        _modelDirectory = modelDirectory ?? DefaultModelDirectory;
        _httpClient = httpClient ?? new HttpClient();
    }

    /// <summary>
    /// Gets the path to the Basic Pitch ONNX model, downloading it if necessary.
    /// </summary>
    /// <returns>Path to the model file, or null if download failed</returns>
    public async Task<string?> GetBasicPitchModelAsync()
    {
        var modelPath = Path.Combine(_modelDirectory, "basic_pitch_nmp.onnx");

        // Check if model already exists
        if (File.Exists(modelPath))
        {
            return modelPath;
        }

        // Create directory if it doesn't exist
        Directory.CreateDirectory(_modelDirectory);

        try
        {
            Console.WriteLine("Downloading Basic Pitch model (first run only)...");

            var response = await _httpClient.GetAsync(BasicPitchModelUrl);
            response.EnsureSuccessStatusCode();

            var modelBytes = await response.Content.ReadAsByteArrayAsync();
            await File.WriteAllBytesAsync(modelPath, modelBytes);

            Console.WriteLine($"Model downloaded successfully to: {modelPath}");
            return modelPath;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to download Basic Pitch model: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Checks if the Basic Pitch model is already cached locally.
    /// </summary>
    public bool IsBasicPitchModelCached()
    {
        var modelPath = Path.Combine(_modelDirectory, "basic_pitch_nmp.onnx");
        return File.Exists(modelPath);
    }
}
