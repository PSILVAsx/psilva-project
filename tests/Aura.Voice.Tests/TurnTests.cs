namespace Aura.Voice.Tests;

public class TurnTests
{
    private static readonly EarsOptions Options = new();

    [Theory] [InlineData("abre o navegador", true, .4)] [InlineData("qual a diferença entre épico e história", false, .4)] [InlineData("Quanto custa?", false, .8)]
    [InlineData("comprei três camisas de quarenta e cinco reais", false, .8)] [InlineData("marca uma reunião com a", false, 1.4)] [InlineData("abre o navegador e", true, 1.4)] [InlineData("Lembra de comprar o...", false, 1.4)] [InlineData("", false, .8)]
    public void WaitsAsLongAsTheSentenceNeeds(string text, bool known, double want) => Assert.Equal(want, Turn.Wait(text, "pt", known, Options));

    [Theory] [InlineData("open the", true)] [InlineData("open the browser", false)] [InlineData("vou de carro", false)]
    public void KnowsWhatHangsInEnglish(string text, bool want) => Assert.Equal(want, Turn.Hanging(text, "en"));
}
