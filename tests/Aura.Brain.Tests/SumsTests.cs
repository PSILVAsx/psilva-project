using Aura.Brain;

namespace Aura.Brain.Tests;

public sealed class SumsTests
{
    [Fact]
    public void ComputesWhatTheBrainWroteAndCarriesResults()
    {
        var s = Sums.Solve("""{"tool":"sums","relation":"juros sobre juros","sums":[{"name":"fator","what":"fator","expression":"1.01^12"},{"name":"total","what":"total em reais","expression":"1000*fator"},{"name":"ganho","what":"ganho","expression":"total-1000"}]}""");
        Assert.Contains("= 1126.82503", s); Assert.Contains("= 126.82503", s); Assert.Contains("juros sobre juros", s);
    }

    [Theory] [InlineData("""{"tool":"sums","relation":"x","sums":[]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"c+1"}]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"1/0"},{"name":"b","what":"b","expression":"a*2"}]}""")] [InlineData("nada")]
    public void NeverGuessesWhatCannotBeComputed(string text) => Assert.Equal("", Sums.Solve(text));

    [Fact] public void FormatFitsTheEngine() => Assert.Contains("expression", Grammar.From(Sums.Schema));
}
