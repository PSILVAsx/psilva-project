using Aura.Core;
using Aura.Core.Assistant;

namespace Aura.Brain.Tests;

public class SpeechFlowTests
{
    private const string Whole = """{"tool":"answer","speech":"O \"MVP\" custa R$ 1.000 por mês. Serve para aprender cedo! Vale a pena\u00e9?","title":"MVP","points":[{"label":"a","detail":"b"}]}""";

    [Fact]
    public async Task SentencesComeOutInOrderNoMatterHowTheTextArrives()
    {
        foreach (var step in new[] { 1, 3, 7, Whole.Length })
        {
            var flow = new SpeechFlow(); var parts = new List<string>();
            for (var i = step; i < Whole.Length + step; i += step) { flow.Feed(Whole[..Math.Min(i, Whole.Length)]); if (flow.Started.IsCompleted && parts.Count == 0) parts.Add((await flow.NextAsync(default))!); }
            flow.Finish(null); while (await flow.NextAsync(default) is { } more) parts.Add(more);
            Assert.Equal("""O "MVP" custa R$ 1.000 por mês. Serve para aprender cedo! Vale a penaé?""", string.Join(" ", parts));
            if (step < 10) Assert.Equal("""O "MVP" custa R$ 1.000 por mês.""", parts[0]);
        }
    }

    [Theory, InlineData("""{"tool":"think"}"""), InlineData("""{"tool":"volume.set","percent":4}"""), InlineData("""{"tool":"answer","spee"""), InlineData("""{"tool":"answer","speech":"Ainda sem fim de frase"""), InlineData("lixo")]
    public void NothingIsSpokenBeforeThereIsASentence(string json) { var flow = new SpeechFlow(); flow.Feed(json); Assert.False(flow.Started.IsCompleted); }

    /// <summary>Escreve só o começo e espera, como o modelo no meio da resposta.</summary>
    private sealed class Slow(TaskCompletionSource go) : ILanguageModel
    {
        public bool Stopped;
        public async Task<string> CompleteAsync(ChatRequest r, Action<string>? partial, CancellationToken c)
        {
            partial!(Whole[..70]);
            try { await go.Task.WaitAsync(c); } catch (OperationCanceledException) { Stopped = true; throw; }
            partial(Whole); return Whole;
        }
    }
    private static Utterance Said => new("o que é um MVP", Lang.Portuguese);

    [Fact]
    public async Task TheMindReturnsWithTheFirstSentenceAndThePanelComesLater()
    {
        var go = new TaskCompletionSource(); var mind = new LocalMind(new Slow(go), () => [], TimeProvider.System);
        var flow = (await mind.ThinkAsync(Said, _ => { }, default)).Answer!.Flow!; Assert.StartsWith("O \"MVP\"", await flow.NextAsync(default)); Assert.False(flow.Panel.IsCompleted);
        go.SetResult(); Assert.Equal("MVP", (await flow.Panel)!.Title); Assert.StartsWith("Serve", await flow.NextAsync(default)); Assert.Null(await flow.NextAsync(default));
    }

    [Fact]
    public async Task InterruptingStopsTheModel()
    {
        var model = new Slow(new()); var mind = new LocalMind(model, () => [], TimeProvider.System);
        var flow = (await mind.ThinkAsync(Said, _ => { }, default)).Answer!.Flow!; flow.Cancel(); Assert.Null(await flow.Panel); Assert.True(model.Stopped);
    }

    [Fact]
    public async Task ALongAnswerStopsAtAWholeSentence()
    {
        var whole = string.Join(" ", Enumerable.Repeat("Esta frase tem começo, meio e fim.", 14)); var cut = whole + " Já esta aqui não se transfere para";
        Assert.Equal(whole, SpeechFlow.Whole(cut)); Assert.Equal("Sem ponto no fim", SpeechFlow.Whole("Sem ponto no fim")); Assert.Equal("Só ajuste a saída.", SpeechFlow.Whole("Só ajuste a saída.}"));
        var flow = new SpeechFlow(); flow.Feed("{\"tool\":\"answer\",\"speech\":\"" + whole); flow.Feed("{\"tool\":\"answer\",\"speech\":\"" + cut + "\""); flow.Finish(null);
        Assert.DoesNotContain("transfere", await flow.NextAsync(default));
    }

    private sealed class Beat : TimeProvider { public long Now; public override long TimestampFrequency => 1000; public override long GetTimestamp() => Now; }
    /// <summary>Escreve letra a letra, no ritmo dado, e conta o que já saiu antes do primeiro ponto.</summary>
    private static bool StartsEarly(string speech, int millisecondsPerLetter, bool quick)
    {
        var beat = new Beat(); var flow = new SpeechFlow(beat) { Quick = quick };
        for (var i = 1; i <= speech.Length; i++) { beat.Now += millisecondsPerLetter; flow.Feed("{\"tool\": \"answer\",\"speech\": \"" + speech[..i]); }
        return flow.Started.IsCompleted;
    }
    private const string Long = "Inflação é o aumento geral dos preços na economia, e por isso o dinheiro compra menos";
    [Theory] [InlineData(Long, 5, true, true)] [InlineData(Long, 60, true, false)] [InlineData(Long, 5, false, false)]
    [InlineData("Eu não tenho acesso ao seu computador agora, mas posso abrir as configurações", 5, true, false)] [InlineData("Sim, vale a pena trocar a memória do computador", 5, true, false)] [InlineData("O número que interessa nesse caso é de 1,5 por pessoa e nada mais", 5, true, false)]
    public void AFastBrainStartsAtTheComma(string speech, int pace, bool quick, bool early) => Assert.Equal(early, StartsEarly(speech, pace, quick));
    [Fact] public async Task TheRestFollowsTheFirstPart()
    {
        var beat = new Beat(); var flow = new SpeechFlow(beat) { Quick = true }; var parts = new List<string>();
        for (var i = 1; i <= Long.Length; i++) { beat.Now += 5; flow.Feed("{\"tool\": \"answer\",\"speech\": \"" + Long[..i]); if (i == 60) parts.Add((await flow.NextAsync(default))!); }
        flow.Feed("{\"tool\": \"answer\",\"speech\": \"" + Long + ".\""); flow.Finish(null); while (await flow.NextAsync(default) is { } p) parts.Add(p);
        Assert.Equal(["Inflação é o aumento geral dos preços na economia,", "e por isso o dinheiro compra menos."], parts);
    }
}
