namespace Aura.Core;

/// <summary>
/// Recurso pesado carregado no primeiro uso e liberado após um tempo parado.
/// É o que mantém a RAM baixa em espera: só o detector do nome fica residente.
/// </summary>
public sealed class OnDemand<T>(Func<T> load, TimeSpan idle) : IDisposable where T : class, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _timerGate = new();
    private Timer? _timer;
    private T? _value;
    private long _uses;

    /// <summary>Quanto esperar parado, decidido ao fim de cada uso. Sem isto, sempre o mesmo tempo.</summary>
    public Func<TimeSpan>? Rest { get; init; }

    public bool IsLoaded => _value is not null;

    /// <summary>Carrega antes da hora, em segundo plano (ao ouvir o nome, por exemplo).</summary>
    public Task WarmAsync() => UseAsync(_ => 0, default);

    public async Task<TResult> UseAsync<TResult>(Func<T, TResult> work, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            _uses++;
            return await Task.Run(() => work(_value ??= load()), cancellation);
        }
        finally { _gate.Release(); Schedule(); }
    }

    /// <summary>Libera agora, sem esperar o tempo parado.</summary>
    public async Task ReleaseAsync(CancellationToken cancellation) { await _gate.WaitAsync(cancellation); try { _value?.Dispose(); _value = null; } finally { _gate.Release(); } }

    private void Schedule()
    {
        lock (_timerGate)
        {
            _timer ??= new Timer(_ => ReleaseIfIdle());
            _timer.Change(Rest?.Invoke() ?? idle, Timeout.InfiniteTimeSpan);
        }
    }

    private void ReleaseIfIdle()
    {
        if (!_gate.Wait(0)) return;        // em uso: o fim do uso agenda de novo
        try { _value?.Dispose(); _value = null; } finally { _gate.Release(); }
        // Devolve ao Windows a memória que os modelos ocupavam.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    }

    public void Dispose() { _timer?.Dispose(); _gate.Wait(); try { _value?.Dispose(); _value = null; } finally { _gate.Release(); } }
}
