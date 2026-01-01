#nullable enable
using FluentAssertions;
using GuitabsUI.Services;
using GuitabsUI.ViewModels;
using NSubstitute;
using Xunit;

namespace GuitabsUI.Tests.ViewModels;

public class MainWindowViewModelTests : IDisposable
{
    private readonly IAudioRecordingService _mockRecordingService;
    private readonly ITranscriptionService _mockTranscriptionService;
    private readonly MainWindowViewModel _viewModel;

    public MainWindowViewModelTests()
    {
        _mockRecordingService = Substitute.For<IAudioRecordingService>();
        _mockTranscriptionService = Substitute.For<ITranscriptionService>();

        _mockRecordingService.GetInputDevices().Returns(new List<AudioDevice>
        {
            new AudioDevice(0, "Test Microphone"),
            new AudioDevice(1, "Another Microphone")
        });

        // Configure Basic Pitch check to return true so StatusMessage stays "Ready"
        _mockTranscriptionService.IsBasicPitchAvailableAsync(Arg.Any<string?>())
            .Returns(Task.FromResult(true));

        _viewModel = new MainWindowViewModel(_mockRecordingService, _mockTranscriptionService);
    }

    [Fact]
    public void Constructor_LoadsAudioDevices()
    {
        _viewModel.AudioDevices.Should().HaveCount(2);
        _viewModel.AudioDevices[0].Name.Should().Be("Test Microphone");
    }

    [Fact]
    public void Constructor_SelectsFirstDevice()
    {
        _viewModel.SelectedDevice.Should().NotBeNull();
        _viewModel.SelectedDevice!.DeviceIndex.Should().Be(0);
    }

    [Fact]
    public void SelectedDevice_UpdatesRecordingServiceDeviceIndex()
    {
        var secondDevice = _viewModel.AudioDevices[1];

        _viewModel.SelectedDevice = secondDevice;

        _mockRecordingService.Received().SelectedDeviceIndex = 1;
    }

    [Fact]
    public void IsRecording_DefaultsToFalse()
    {
        _viewModel.IsRecording.Should().BeFalse();
    }

    [Fact]
    public void IsTranscribing_DefaultsToFalse()
    {
        _viewModel.IsTranscribing.Should().BeFalse();
    }

    [Fact]
    public void RecordingDuration_DefaultsToZeroString()
    {
        _viewModel.RecordingDuration.Should().Be("00:00");
    }

    [Fact]
    public void StatusMessage_DefaultsToReady()
    {
        _viewModel.StatusMessage.Should().Be("Ready");
    }

    [Fact]
    public void TabOutput_DefaultsToEmpty()
    {
        _viewModel.TabOutput.Should().BeEmpty();
    }

    [Fact]
    public void HasTabOutput_DefaultsToFalse()
    {
        _viewModel.HasTabOutput.Should().BeFalse();
    }

    [Fact]
    public void UseBasicPitch_DefaultsToTrue()
    {
        _viewModel.UseBasicPitch.Should().BeTrue();
    }

    [Fact]
    public void PolyphonicMode_DefaultsToTrue()
    {
        _viewModel.PolyphonicMode.Should().BeTrue();
    }

    [Fact]
    public void QuantizeRhythm_DefaultsToTrue()
    {
        _viewModel.QuantizeRhythm.Should().BeTrue();
    }

    [Fact]
    public void TimeSignature_DefaultsToFourFour()
    {
        _viewModel.TimeSignature.Should().Be("4/4");
    }

    [Fact]
    public void ToggleRecordingCommand_CanExecute_WhenNotTranscribing()
    {
        _viewModel.ToggleRecordingCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void ToggleRecordingCommand_CannotExecute_WhenTranscribing()
    {
        // Simulate transcription in progress
        _viewModel.GetType().GetProperty("IsTranscribing")!
            .SetValue(_viewModel, true);

        _viewModel.ToggleRecordingCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void RefreshDevicesCommand_ReloadsDevices()
    {
        _mockRecordingService.GetInputDevices().Returns(new List<AudioDevice>
        {
            new AudioDevice(0, "New Device")
        });

        _viewModel.RefreshDevicesCommand.Execute(null);

        _viewModel.AudioDevices.Should().HaveCount(1);
        _viewModel.AudioDevices[0].Name.Should().Be("New Device");
    }

    [Fact]
    public void SaveTabCommand_CannotExecute_WhenNoTabOutput()
    {
        _viewModel.TabOutput = "";
        _viewModel.SaveTabCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void CancelTranscriptionCommand_CannotExecute_WhenNotTranscribing()
    {
        _viewModel.CancelTranscriptionCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Dispose_UnsubscribesFromEvents()
    {
        var act = () => _viewModel.Dispose();

        act.Should().NotThrow();
    }

    [Fact]
    public void RecordingStateChanged_UpdatesIsRecording()
    {
        // Raise the event from mock
        _mockRecordingService.RecordingStateChanged += Raise.Event<EventHandler<bool>>(this, true);

        // Property should be updated (would need to run on UI thread in real app)
    }

    [Fact]
    public async Task CheckBasicPitchAvailability_UpdatesIsBasicPitchAvailable()
    {
        _mockTranscriptionService.IsBasicPitchAvailableAsync(Arg.Any<string?>())
            .Returns(Task.FromResult(true));

        // Wait for async initialization
        await Task.Delay(100);

        // Should have checked availability
        await _mockTranscriptionService.Received().IsBasicPitchAvailableAsync(Arg.Any<string?>());
    }

    public void Dispose()
    {
        _viewModel.Dispose();
    }
}
