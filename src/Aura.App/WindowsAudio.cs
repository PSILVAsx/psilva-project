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
        foreach (var d in all.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)) using (d) { string id; try { id = d.ID; } catch (System.Runtime.InteropServices.COMException) { continue; } found.Add((id, NameOf(d))); }
        return found;
    }

    // Um aparelho com o cadastro estragado não pode esconder os outros.
    private static string NameOf(MMDevice d) { try { return d.FriendlyName; } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { return "Microfone sem nome"; } }

    private volatile bool _flowing; private int _attempt; private long _checked; private string _trouble = "";
    private static readonly float[] Silence = new float[AudioFormat.Frame];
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
            // Desligado, entrega silêncio: quem estava ouvindo termina sozinho, em vez de ficar preso esperando som.
            if (_muted) { await Task.Delay((int)(AudioFormat.FrameSeconds * 1000), cancellation); return [.. Silence]; }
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
            if (_capture is not null && !Moved()) return;
            WasapiCapture? capture = null;
            try
            {
                using var devices = new MMDeviceEnumerator();
                var device = Pick(devices); if (_last != device.ID) { _last = device.ID; Log.Write("Microfone em uso: " + NameOf(device)); }
                capture = new WasapiCapture(device, true, 40)
                { WaveFormat = new WaveFormat(AudioFormat.Rate, 16, 1) };                       // o próprio Windows converte
                capture.DataAvailable += (sender, e) => { if (_capture is null || _capture == sender) Accept(e.Buffer, e.BytesRecorded); };
                capture.RecordingStopped += (sender, e) => { if (e.Exception is not null) Log.Write("Microfone parou: " + e.Exception.Message); Close((WasapiCapture?)sender); };   // só este: o aviso de um antigo não pode fechar o novo
                Discard(); _filled = 0; capture.StartRecording(); _trouble = "";
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidCastException or ArgumentException)
            {
                capture?.Dispose(); _attempt++; if (_trouble != e.Message) Log.Write("O microfone não abriu: " + (_trouble = e.Message));
                throw new InvalidOperationException(e.HResult == unchecked((int)0x80070005) ? "O Windows está bloqueando o microfone. Libere em Configurações, Privacidade e segurança, Microfone, na opção dos aplicativos da área de trabalho." : "Não consegui usar o microfone. No meu menu, escolha Testar microfones.", e);
            }
            _capture = capture; _flowing = false; _checked = Environment.TickCount64;
        }
    }

    /// <summary>A pessoa ligou um fone, ou o escolhido voltou: a cada dez segundos confere se ainda é o aparelho certo.</summary>
    private bool Moved()
    {
        if (_attempt > 0 && _device.Length == 0 || Environment.TickCount64 - _checked < 10_000) return false; _checked = Environment.TickCount64;
        try { using var devices = new MMDeviceEnumerator(); if (Pick(devices).ID == _last) return false; } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { return false; }
        Close(); return true;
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
        // O texto do Windows aqui é "Element not found": não diz nada a ninguém.
        static InvalidOperationException Silent(Exception e) { Log.Write("Sem saída de som: " + e.Message); return new("Não consegui usar a saída de som. Confira se há caixa ou fone ligado no Windows.", e); }
        WasapiOut opened; try { opened = new WasapiOut(AudioClientShareMode.Shared, 60); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException) { throw Silent(e); }
        using var output = opened;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, e) => { if (e.Exception is null) ended.TrySetResult(); else ended.TrySetException(Silent(e.Exception)); };
        try { output.Init(new Samples(samples, rate, level)); output.Play(); } catch (System.Runtime.InteropServices.COMException e) { throw Silent(e); }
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
