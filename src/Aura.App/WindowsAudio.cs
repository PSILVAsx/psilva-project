using System.Threading.Channels;
using Aura.Voice;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Aura.App;

/// <summary>Microfone padrão do Windows em 16 kHz mono. Reabre sozinho se o aparelho for trocado ou desconectado.</summary>
public sealed class WasapiMicrophone : IMicrophone
{
    private readonly Channel<float[]> _frames = Channel.CreateBounded<float[]>(new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = false });
    private readonly float[] _partial = new float[AudioFormat.Frame];
    private readonly Lock _gate = new();
    private WasapiCapture? _capture;
    private int _filled;
    private volatile bool _muted;

    /// <summary>Microfone desligado pelo usuário: o dispositivo é liberado de verdade.</summary>
    public bool Muted { get => _muted; set { _muted = value; if (value) Close(); } }

    public async ValueTask<float[]> ReadAsync(CancellationToken cancellation)
    {
        while (true)
        {
            if (_muted) { await Task.Delay(300, cancellation); continue; }
            Open();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            try { return await _frames.Reader.ReadAsync(limit.Token); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { Close(); }   // parou de chegar áudio: reabre
        }
    }
    public void Discard() { while (_frames.Reader.TryRead(out _)) { } }

    private void Open()
    {
        lock (_gate)
        {
            if (_capture is not null) return;
            WasapiCapture capture;
            try
            {
                using var devices = new MMDeviceEnumerator();
                capture = new WasapiCapture(devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications), true, 40)
                { WaveFormat = new WaveFormat(AudioFormat.Rate, 16, 1) };                       // o próprio Windows converte
                capture.DataAvailable += (_, e) => Accept(e.Buffer, e.BytesRecorded);
                capture.RecordingStopped += (_, e) => { if (e.Exception is not null) Log.Write("Microfone parou: " + e.Exception.Message); Close(); };
                capture.StartRecording();
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            { throw new InvalidOperationException("Não consegui usar o microfone. Confira se ele está ligado e liberado em Privacidade, Microfone.", e); }
            _capture = capture; _filled = 0;
        }
    }

    private void Accept(byte[] buffer, int bytes)
    {
        for (var i = 0; i + 1 < bytes; i += 2)
        {
            _partial[_filled++] = BitConverter.ToInt16(buffer, i) / 32768f;
            if (_filled < _partial.Length) continue;
            _frames.Writer.TryWrite([.. _partial]); _filled = 0;
        }
    }

    private void Close()
    {
        WasapiCapture? old; lock (_gate) { old = _capture; _capture = null; }
        // Fora da trava e em outra thread: Dispose espera a thread de captura terminar.
        if (old is not null) Task.Run(() => { try { old.Dispose(); } catch (Exception e) { Log.Write("Ao fechar o microfone: " + e.Message); } });
    }
    public void Dispose() { _muted = true; Close(); }
}

public sealed class WasapiSpeaker : ISpeaker
{
    public async Task PlayAsync(float[] samples, int rate, Action<double>? level, CancellationToken cancellation)
    {
        using var output = new WasapiOut(AudioClientShareMode.Shared, 60);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, e) => { if (e.Exception is null) ended.TrySetResult(); else ended.TrySetException(e.Exception); };
        output.Init(new Samples(samples, rate, level));
        output.Play();
        using var stop = cancellation.Register(output.Stop);
        await ended.Task;
        cancellation.ThrowIfCancellationRequested();
    }

    public void PlayFile(string path) => _ = Task.Run(async () =>
    {
        try
        {
            using var reader = new WaveFileReader(path); using var output = new WasapiOut(AudioClientShareMode.Shared, 60);
            var ended = new TaskCompletionSource(); output.PlaybackStopped += (_, _) => ended.TrySetResult();
            output.Init(reader); output.Play(); await ended.Task;
        }
        catch (Exception e) { Log.Write("Efeito sonoro não tocou: " + e.Message); }
    });
    public void Dispose() { }

    internal sealed class Samples(float[] data, int rate, Action<double>? level) : ISampleProvider
    {
        private int _at;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 1);
        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, data.Length - _at); if (n <= 0) return 0;
            // O NAudio entrega bytes disfarçados de float[]: Array.Copy percebe e recusa; elemento por elemento funciona.
            for (var i = 0; i < n; i++) buffer[offset + i] = data[_at + i];
            level?.Invoke(AudioFormat.Loudness(data.AsSpan(_at, n))); _at += n;
            return n;
        }
    }
}
