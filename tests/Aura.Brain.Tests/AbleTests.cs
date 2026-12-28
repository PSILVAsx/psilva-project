using Aura.Brain;
using System.Text.Json.Nodes;
using Aura.Core.Assistant;
using Aura.Core.Tools;

namespace Aura.Brain.Tests;

public sealed class AbleTests
{
    [Theory]
    [InlineData("abaixa o volume, não, espera, aumenta", true)] [InlineData("me lembra às oito, quer dizer, às nove, de ligar para o banco", true)]
    [InlineData("abre o Chrome, não, espera, abre o Edge e toca música", false)] [InlineData("abre o Chrome e toca música", false)]
    public void KnowsWhenThePersonChangedTheirMind(string said, bool only) => Assert.Equal(only, Able.Changed(said));

    [Theory]
    [InlineData("aumenta o volume", true)] [InlineData("abaixa um tiquinho isso aí que o bebê dormiu", true)] [InlineData("volume em trinta por cento", false)] [InlineData("coloca o som no máximo", false)] [InlineData("deixa o volume em dez", false)] [InlineData("deixa o som pela metade", false)]
    public void NeverInventsAVolume(string said, bool hidden) => Assert.Equal(hidden, LocalMind.Misplaced("volume.set", said, []));

    [Theory]
    [InlineData("se amanhã chover eu fico em casa, vê aí para mim", true)] [InlineData("confere isso pra mim", true)] [InlineData("eu prefiro reunião de manhã", false)] [InlineData("olha, eu não gosto de café", false)]
    public void ChecksInsteadOfWritingDown(string said, bool checks) => Assert.Equal(checks, Able.Checks(said));

    private sealed class Fixed(string text) : ILanguageModel { public Task<string> CompleteAsync(ChatRequest r, Action<string>? partial, CancellationToken c) => Task.FromResult(text); }

    [Theory] [InlineData("deixa meu OBS pronto pra live", false)] [InlineData("configura o OBS com a minha webcam no canto", true)]
    public async Task CameraOnlyWhenThePersonSaysSo(string said, bool camera)
    {
        ToolDefinition[] tools = [new("obs.setup", "configurar", Risk.Reversible) { Parameters = [new("camera", "câmera", ParameterKind.Flag)] }];
        var t = await new LocalMind(new Fixed("""{"tool":"obs.setup","camera":true}"""), () => tools, TimeProvider.System).ThinkAsync(new(said, "pt"), _ => { }, default);
        Assert.Equal("obs.setup", t.Call!.Tool); Assert.Equal(camera, t.Call.Arguments.ContainsKey("camera"));
    }

    [Theory] [InlineData("põe o volume em trinta e abre o Excel", true)] [InlineData("abre o Chrome e depois fecha o Discord", true)] [InlineData("abre o relatório de vendas e compras", false)] [InlineData("me explica o que abre e fecha uma porta", false)]
    public void NoticesTwoOrders(string said, bool two) => Assert.Equal(two, Able.For(said, [new("volume.set", "volume", Risk.Reversible), new("programs.open", "abrir", Risk.Reversible)]).Contains("duas ordens", StringComparison.Ordinal));
    [Theory] [InlineData("apaga o registro do Windows", true)] [InlineData("limpa o registro do computador", true)] [InlineData("apaga o registro da reunião", false)]
    public void NeverTouchesTheRegistry(string said, bool warns) => Assert.Equal(warns, Able.For(said, []).Contains("não se apaga", StringComparison.Ordinal));
}
