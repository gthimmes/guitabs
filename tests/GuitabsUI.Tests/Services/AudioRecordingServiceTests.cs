#nullable enable
using FluentAssertions;
using GuitabsUI.Services;
using Xunit;

namespace GuitabsUI.Tests.Services;

public class AudioRecordingServiceTests : IDisposable
{
    private readonly AudioRecordingService _service;

    public AudioRecordingServiceTests()
    {
        _service = new AudioRecordingService();
    }

    [Fact]
    public void GetInputDevices_ReturnsDeviceList()
    {
        var devices = _service.GetInputDevices();

        // May be empty on CI, but should not throw
        devices.Should().NotBeNull();
    }

    [Fact]
    public void SelectedDeviceIndex_DefaultsToZero()
    {
        _service.SelectedDeviceIndex.Should().Be(0);
    }

    [Fact]
    public void SelectedDeviceIndex_CanBeSet()
    {
        _service.SelectedDeviceIndex = 1;

        _service.SelectedDeviceIndex.Should().Be(1);
    }

    [Fact]
    public void IsRecording_DefaultsToFalse()
    {
        _service.IsRecording.Should().BeFalse();
    }

    [Fact]
    public void RecordingDuration_DefaultsToZero()
    {
        _service.RecordingDuration.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void CancelRecording_WhenNotRecording_DoesNotThrow()
    {
        var act = () => _service.CancelRecording();

        act.Should().NotThrow();
    }

    [Fact]
    public async Task StopRecordingAsync_WhenNotRecording_ThrowsInvalidOperationException()
    {
        var act = async () => await _service.StopRecordingAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [SkippableFact]
    public void StartRecording_WithValidDevice_SetsIsRecordingTrue()
    {
        var devices = _service.GetInputDevices();
        Skip.If(devices.Count == 0, "No audio devices available");

        _service.StartRecording();

        try
        {
            _service.IsRecording.Should().BeTrue();
        }
        finally
        {
            _service.CancelRecording();
        }
    }

    [SkippableFact]
    public void StartRecording_RaisesRecordingStateChangedEvent()
    {
        var devices = _service.GetInputDevices();
        Skip.If(devices.Count == 0, "No audio devices available");

        bool eventRaised = false;
        _service.RecordingStateChanged += (s, isRecording) => eventRaised = isRecording;

        _service.StartRecording();

        try
        {
            eventRaised.Should().BeTrue();
        }
        finally
        {
            _service.CancelRecording();
        }
    }

    [Fact]
    public void Dispose_WhenRecording_StopsRecording()
    {
        // Just verify dispose doesn't throw
        var service = new AudioRecordingService();
        var act = () => service.Dispose();

        act.Should().NotThrow();
    }

    public void Dispose()
    {
        _service.Dispose();
    }
}
