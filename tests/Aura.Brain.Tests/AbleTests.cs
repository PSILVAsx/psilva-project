using Aura.Brain;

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
}
