using Microsoft.Extensions.Logging;
using Moq;
using Schnack.Models;
using Schnack.Services;

namespace Schnack.Tests;

public class NAudioRecordingServiceTests
{
    [Fact]
    public void StartRecording_DeviceMissing_LeavesServiceUsableAndNoFileBehind()
    {
        // Gerät 99 gibt es nicht — wie ein abgestecktes USB-Mikrofon, das in den Einstellungen steht.
        var settings = Mock.Of<ISettingsService>(s => s.Settings == new AppSettings { MicrophoneDeviceId = 99 });
        using var sut = new NAudioRecordingService(settings, Mock.Of<ILogger<NAudioRecordingService>>());
        var path = Path.Combine(Path.GetTempPath(), $"schnack_test_{Guid.NewGuid():N}.wav");

        var first = Assert.ThrowsAny<Exception>(() => sut.StartRecording(path));
        var second = Assert.ThrowsAny<Exception>(() => sut.StartRecording(path));

        // Vorher meldete der zweite Versuch "Already recording" — bis zum Neustart der App.
        Assert.Equal(first.GetType(), second.GetType());
        Assert.False(sut.IsRecording);
        Assert.False(File.Exists(path));
    }
}
