using System.Runtime.InteropServices;
using NAudio.Wave;
using Microsoft.Extensions.Logging;
using Schnack.Models;

namespace Schnack.Services;

public sealed class NAudioRecordingService : IRecordingService
{
    private readonly ISettingsService _settings;
    private readonly ILogger<NAudioRecordingService> _logger;

    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _currentFilePath;
    private TaskCompletionSource<string>? _stopTcs;
    private bool _disposed;

    // Kopie der Samples für die Live-Vorschau; geschrieben auf dem NAudio-Thread.
    private readonly List<short> _samples = [];
    private readonly object _samplesLock = new();

    public bool IsRecording => _waveIn != null;

    public NAudioRecordingService(ISettingsService settings, ILogger<NAudioRecordingService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public void StartRecording(string filePath)
    {
        if (_waveIn != null)
            throw new InvalidOperationException("Already recording");

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        _currentFilePath = filePath;
        lock (_samplesLock) _samples.Clear();
        try
        {
            _waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(16000, 16, 1),
                DeviceNumber = _settings.Settings.MicrophoneDeviceId ?? -1
            };

            _writer = new WaveFileWriter(filePath, _waveIn.WaveFormat);
            _waveIn.DataAvailable += OnDataAvailable;
            _waveIn.RecordingStopped += OnRecordingStopped;
            _waveIn.StartRecording();
        }
        catch
        {
            // Sonst bliebe _waveIn gesetzt und jeder weitere Start scheiterte bis zum Neustart.
            var waveIn = _waveIn;
            Release();
            waveIn?.Dispose();
            File.Delete(filePath);
            throw;
        }

        _logger.LogInformation("Recording started");
    }

    public string StopRecording()
    {
        if (_currentFilePath == null)
            throw new InvalidOperationException("Not recording");

        var path = _currentFilePath;

        // Gerät während der Aufnahme abgezogen: NAudio hat schon gestoppt und die Datei
        // geschlossen — das bis dahin Gesprochene wird verarbeitet.
        if (_waveIn == null)
        {
            _currentFilePath = null;
            return path;
        }

        _stopTcs = new TaskCompletionSource<string>();

        if (_settings.Settings.DebugLogging)
            _logger.LogDebug("StopRecording: StopRecording() vor Wait, thread {Thread}", Environment.CurrentManagedThreadId);

        // This triggers OnRecordingStopped asynchronously on NAudio's internal thread
        _waveIn.StopRecording();

        // Block until OnRecordingStopped has flushed and closed the WaveFileWriter
        // so the STT backend receives a complete WAV file.
        // 5s Timeout: Schutz gegen hängenden NAudio-Treiber (z.B. abgestecktes USB-Mikrofon).
        if (!_stopTcs.Task.Wait(TimeSpan.FromSeconds(5)))
        {
            _logger.LogError("Recording stop timeout after 5s — NAudio did not signal completion");
            // Gerät aufgeben, ohne es zu entsorgen: Dispose könnte im hängenden Treiber blockieren.
            Release();
            throw new SchnackException(SchnackError.MicrophoneStopTimeout,
                "NAudio did not signal RecordingStopped within 5s");
        }

        if (_settings.Settings.DebugLogging)
            _logger.LogDebug("StopRecording: Wait beendet, thread {Thread}", Environment.CurrentManagedThreadId);

        _currentFilePath = null;
        return path;
    }

    private void Release()
    {
        if (_waveIn != null)
        {
            _waveIn.DataAvailable -= OnDataAvailable;
            _waveIn.RecordingStopped -= OnRecordingStopped;
        }
        _writer?.Dispose();
        _writer = null;
        _waveIn = null;
        _currentFilePath = null;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        _writer?.Write(e.Buffer, 0, e.BytesRecorded);

        var pcm = MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, e.BytesRecorded));
        lock (_samplesLock) _samples.AddRange(pcm);
    }

    public float[] SnapshotSamples()
    {
        lock (_samplesLock)
        {
            var result = new float[_samples.Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = _samples[i] / 32768f;
            return result;
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        // Close writer BEFORE signalling completion — transcription needs the complete file
        _writer?.Flush();
        _writer?.Dispose();
        _writer = null;

        _waveIn?.Dispose();
        _waveIn = null;

        var bytes = _currentFilePath != null && File.Exists(_currentFilePath)
            ? new FileInfo(_currentFilePath).Length
            : 0;
        _logger.LogInformation("Recording stopped, file size: {Bytes} bytes", bytes);

        if (e.Exception != null)
            _logger.LogError(e.Exception.GetType().Name + ": Recording stopped with error");

        _stopTcs?.TrySetResult(_currentFilePath ?? string.Empty);
        _stopTcs = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _waveIn?.StopRecording();
        // Give OnRecordingStopped time to flush
        _stopTcs?.Task.Wait(TimeSpan.FromSeconds(2));
        _writer?.Dispose();
        _waveIn?.Dispose();
    }
}
