using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AudioDSP;
using FluentAssertions;
using Xunit;

namespace AudioDSP.Tests;

public class ModelManagerTests
{
    [Fact]
    public void Constructor_UsesDefaultDirectory_WhenNoneSpecified()
    {
        var manager = new ModelManager();
        manager.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_AcceptsCustomDirectory()
    {
        var customDir = Path.Combine(Path.GetTempPath(), "custom-models");
        var manager = new ModelManager(customDir);
        manager.Should().NotBeNull();
    }

    [Fact]
    public void IsBasicPitchModelCached_ReturnsFalse_WhenModelDoesNotExist()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var manager = new ModelManager(tempDir);

        var result = manager.IsBasicPitchModelCached();

        result.Should().BeFalse();

        // Cleanup
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);
    }

    [Fact]
    public void IsBasicPitchModelCached_ReturnsTrue_WhenModelExists()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);
        var modelPath = Path.Combine(tempDir, "basic_pitch_nmp.onnx");
        File.WriteAllText(modelPath, "fake model data");

        var manager = new ModelManager(tempDir);

        var result = manager.IsBasicPitchModelCached();

        result.Should().BeTrue();

        // Cleanup
        Directory.Delete(tempDir, true);
    }

    [Fact]
    public async Task GetBasicPitchModelAsync_ReturnsExistingPath_WhenModelCached()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);
        var modelPath = Path.Combine(tempDir, "basic_pitch_nmp.onnx");
        File.WriteAllText(modelPath, "fake model data");

        var manager = new ModelManager(tempDir);

        var result = await manager.GetBasicPitchModelAsync();

        result.Should().Be(modelPath);
        File.Exists(result!).Should().BeTrue();

        // Cleanup
        Directory.Delete(tempDir, true);
    }

    [Fact]
    public async Task GetBasicPitchModelAsync_CreatesDirectory_WhenNotExists()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        // Create a mock HttpClient that returns a small fake model
        var mockHandler = new MockHttpMessageHandler((request, cancellationToken) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new ByteArrayContent(new byte[] { 1, 2, 3, 4, 5 });
            return Task.FromResult(response);
        });
        var httpClient = new HttpClient(mockHandler);

        var manager = new ModelManager(tempDir, httpClient);

        var result = await manager.GetBasicPitchModelAsync();

        // Directory should be created
        Directory.Exists(tempDir).Should().BeTrue();

        // Cleanup
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);
    }

    [Fact]
    public async Task GetBasicPitchModelAsync_ReturnsNull_OnDownloadFailure()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        // Create a mock HttpClient that always fails
        var mockHandler = new MockHttpMessageHandler((request, cancellationToken) =>
        {
            throw new HttpRequestException("Network error");
        });
        var httpClient = new HttpClient(mockHandler);

        var manager = new ModelManager(tempDir, httpClient);

        var result = await manager.GetBasicPitchModelAsync();

        result.Should().BeNull();

        // Cleanup
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);
    }
}

/// <summary>
/// Mock HTTP message handler for testing
/// </summary>
internal class MockHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

    public MockHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _handler = handler;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return _handler(request, cancellationToken);
    }
}
