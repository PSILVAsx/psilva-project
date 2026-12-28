using Aura.Brain;

namespace Aura.Brain.Tests;

public sealed class SumsTests
{
    [Fact]
    public void ComputesWhatTheBrainWroteAndCarriesResults()
    {
        var s = Sums.Solve("""{"tool":"sums","relation":"juros sobre juros","sums":[{"name":"fator","what":"fator","expression":"1.01^12"},{"name":"total","what":"total em reais","expression":"1000*fator"},{"name":"ganho","what":"ganho","expression":"total-1000"}]}""");
        Assert.Contains("= 1126.82503", s); Assert.Contains("= 126.82503", s); Assert.DoesNotContain("juros sobre juros", s);
    }

    [Theory] [InlineData("""{"tool":"sums","relation":"x","sums":[]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"c+1"}]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"1/0"},{"name":"b","what":"b","expression":"a*2"}]}""")] [InlineData("nada")]
    public void NeverGuessesWhatCannotBeComputed(string text) => Assert.Equal("", Sums.Solve(text));

    [Fact] public void FormatFitsTheEngine() => Assert.Contains("expression", Grammar.From(Sums.Schema));

    [Theory]
    [InlineData("mil e duzentos em doze vezes ou mil e oitenta à vista", "1200|12|1080")] [InlineData("chuveiro de sete mil e quinhentos watts em duzentos e vinte volts", "7500|220")] [InlineData("rendendo zero vírgula oito por cento", "0.8")] [InlineData("zero vírgula zero cinco", "0.05")]
    [InlineData("em mil novecentos e noventa e oito", "1998")] [InlineData("um milhão e meio de linhas e vinte e cinco mil trezentos e quarenta", "1000000|25340")] [InlineData("um carro e uma moto", "")] [InlineData("a um por cento ao mês", "1")] [InlineData("dois, três e quatro", "2|3|4")] [InlineData("cinco mais seis", "5|6")] [InlineData("e aí, tudo bem", "")]
    public void ReadsSpokenNumbers(string text, string want) => Assert.Equal(want, string.Join('|', Said.Numbers(text).Select(n => n.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))));

    [Theory] [InlineData("custa dois reais e oitenta de taxa", "2.8")] [InlineData("paguei vinte reais e cinquenta centavos", "20.5")] [InlineData("dei dez reais e trinta pessoas vieram", "10|30")] [InlineData("ficou em quarenta reais e noventa", "40.9")]
    public void ReadsMoneyWithCents(string text, string want) => Assert.Equal(want, string.Join('|', Said.Numbers(text).Select(n => n.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))));

    [Theory] [InlineData("dormi às onze e quarenta da noite e acordei às seis e quinze", "1420|375")] [InlineData("das nove da manhã até as cinco e meia da tarde", "540|1050")] [InlineData("saio à meia-noite", "0")] [InlineData("cheguei ao meio-dia", "720")] [InlineData("às doze e dez da noite", "10")] [InlineData("a três quilômetros daqui", "")] [InlineData("o resto da dez vezes", "")]
    public void ReadsTheClock(string text, string want) => Assert.Equal(want, string.Join('|', Said.Clocks(text).Select(c => c.Minutes)));

    private static string Sum(string than, string side, params (string Name, string Expression)[] steps) => $$"""{"tool":"sums","asked":"x","relation":"x","than":"{{than}}","side":"{{side}}","sums":[{{string.Join(",", steps.Select(s => $$"""{"name":"{{s.Name}}","what":"{{s.Name}}","expression":"{{s.Expression}}"}"""))}}]}""";
    [Fact]
    public void PointsAtWhatDoesNotFit()
    {
        Assert.Contains("nenhum passo seguinte", Sums.Doubt(Sum("0", "unknown", ("bits", "32 - 26"), ("total", "2 ^ 26 - 2")))); Assert.Contains("esperava um resultado maior", Sums.Doubt(Sum("500000", "more", ("custo", "500000 * (100000 / 120000)"))));
        Assert.Equal("", Sums.Doubt(Sum("64", "less", ("bits", "32 - 26"), ("total", "2 ^ bits - 2")))); Assert.Equal("", Sums.Doubt(Sum("0", "unknown", ("a", "50000 / 10"), ("b", "30000 / 2")))); Assert.Equal("", Sums.Doubt(Sum("0", "unknown", ("idc", "100 / 120"), ("fim", "500 / (100 / 120)")))); Assert.Equal("", Sums.Doubt("nada"));
    }

    [Theory] [InlineData("(2 * 20 / 10) ** 0.5", "= 2")] [InlineData("sqrt(9)", "= 3")] [InlineData("ceil(5.2) * 2", "= 12")] [InlineData("min(30 + 3 * 25; 90)", "= 90")] [InlineData("max(3, 4)", "= 4")] [InlineData("ceil(12 / 1,5)", "= 8")]
    public void UnderstandsHowTheBrainWritesSums(string expression, string want) => Assert.Contains(want + "\n", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"x","expression":"{{expression}}"}]}"""));

    [Theory] [InlineData("sqrt(0-1)")] [InlineData("max(1)")] [InlineData("max(10,16,20) where max > 3")] [InlineData("system(1)")]
    public void RefusesWhatIsNotASum(string expression) => Assert.Equal("", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"x","expression":"{{expression}}"}]}"""));

    [Theory] [InlineData("hora de chegada em minutos", "500+180", "11 h 20 min")] [InlineData("tempo em horas", "5/2", "2 h 30 min")] [InlineData("tempo em segundos", "2000", "cerca de 33 minutos")]
    public void SaysTimeAsPeopleDo(string what, string expression, string want) => Assert.Contains(want, Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
    [Theory] [InlineData("valor da hora em reais", "31/2")] [InlineData("tempo em horas", "3")] [InlineData("caixas", "7.5")]
    public void LeavesOtherNumbersAlone(string what, string expression) => Assert.DoesNotContain(" min)", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
}
