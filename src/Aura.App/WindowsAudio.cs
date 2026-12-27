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
    public bool Muted { get => _muted; set { _muted = value; if (value) { Close(); Heard?.Invoke(0); } } }

    private string _device = "", _last = "";
    /// <summary>Identificador do aparelho escolhido. Vazio: o padrão do Windows.</summary>
    public string Device { get => _device; set { _device = value; _attempt = 0; Close(); } }
    /// <summary>Volume do que está chegando, de 0 a 1, para a pessoa ver que o microfone funciona.</summary>
    public event Action<double>? Heard;

    public static IReadOnlyList<(string Id, string Name)> Devices()
    {
        using var all = new MMDeviceEnumerator(); var found = new List<(string, string)>();
        foreach (var d in all.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)) using (d) found.Add((d.ID, d.FriendlyName));
        return found;
    }

    private volatile bool _flowing; private int _attempt;
    private MMDevice Pick(MMDeviceEnumerator devices)
    {
        // O escolhido pode estar desligado agora: usa os outros até ele voltar.
        if (_device.Length > 0) try { if (devices.GetDevice(_device) is { State: DeviceState.Active } chosen) return chosen; } catch (System.Runtime.InteropServices.COMException) { }
        var order = new List<MMDevice>();
        foreach (var role in new[] { Role.Communications, Role.Console }) if (devices.HasDefaultAudioEndpoint(DataFlow.Capture, role)) order.Add(devices.GetDefaultAudioEndpoint(DataFlow.Capture, role));
        order.AddRange(devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)); order = [.. order.DistinctBy(d => d.ID)];
        return order.Count > 0 ? order[_attempt % order.Count] : throw new InvalidOperationException("Não encontrei nenhum microfone ligado neste computador.");
    }

    public async ValueTask<float[]> ReadAsync(CancellationToken cancellation)
    {
        while (true)
        {
            if (_muted) { await Task.Delay(300, cancellation); continue; }
            await Task.Run(Open, cancellation);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(_flowing ? 3 : 8));        // fone sem fio demora a ligar o microfone
            try { var frame = await _frames.Reader.ReadAsync(limit.Token); _flowing = true; return frame; }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                // Parou de chegar áudio, ou nunca chegou: reabre, e no automático tenta outro aparelho.
                if (_muted) continue;
                if (!_flowing) { Log.Write("O microfone abriu, mas não mandou som."); _attempt++; }
                Close();
            }
        }
    }
    public void Discard() { while (_frames.Reader.TryRead(out _)) { } }

    private void Open()
    {
        lock (_gate)
        {
            if (_capture is not null) return;
            WasapiCapture? capture = null;
            try
            {
                using var devices = new MMDeviceEnumerator();
                var device = Pick(devices); if (_last != device.ID) { _last = device.ID; Log.Write("Microfone em uso: " + device.FriendlyName); }
                capture = new WasapiCapture(device, true, 40)
                { WaveFormat = new WaveFormat(AudioFormat.Rate, 16, 1) };                       // o próprio Windows converte
                capture.DataAvailable += (_, e) => Accept(e.Buffer, e.BytesRecorded);
                capture.RecordingStopped += (sender, e) => { if (e.Exception is not null) Log.Write("Microfone parou: " + e.Exception.Message); Close((WasapiCapture?)sender); };   // só este: o aviso de um antigo não pode fechar o novo
                capture.StartRecording();
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidCastException or ArgumentException)
            {
                Log.Write("O microfone não abriu: " + e.Message); _attempt++;
                throw new InvalidOperationException(e.HResult == unchecked((int)0x80070005) ? "O Windows está bloqueando o microfone. Libere em Configurações, Privacidade e segurança, Microfone, na opção dos aplicativos da área de trabalho." : "Não consegui usar o microfone. No meu menu, escolha Testar microfones.", e);
            }
            _capture = capture; _filled = 0; _flowing = false;
        }
    }

    private void Accept(byte[] buffer, int bytes)
    {
        for (var i = 0; i + 1 < bytes; i += 2)
        {
            _partial[_filled++] = BitConverter.ToInt16(buffer, i) / 32768f;
            if (_filled < _partial.Length) continue;
            _frames.Writer.TryWrite([.. _partial]); _filled = 0; Heard?.Invoke(AudioFormat.Loudness(_partial));
        }
    }

    private void Close(WasapiCapture? only = null)
    {
        WasapiCapture? old; lock (_gate) { if (only is not null && only != _capture) return; old = _capture; _capture = null; }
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
