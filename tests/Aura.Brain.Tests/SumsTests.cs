using Aura.Brain;

namespace Aura.Brain.Tests;

public sealed class SumsTests
{
    [Fact]
    public void ShortRowsBecomeTheSameSum()
    {
        var full = Sums.Named("""{"tool":"sums","asked":"total em reais","facts":[["3","camisas"],["45","reais cada"]],"relation":"some e desconte","sums":[["cheio","preço das três","3 * 45"],["total","com desconto","cheio * 0.9"]]}""");
        Assert.Contains("121.5", Sums.Solve(full)); Assert.Equal("121,5", Sums.Figure(Sums.Solve(full))); Assert.Equal("", Sums.Doubt(full)); Assert.Equal("quebrado", Sums.Named("quebrado"));
        Assert.Contains("[a-z] [a-z_]{0,31}", Grammar.From(Sums.Schema));
    }

    [Fact]
    public void ComputesWhatTheBrainWroteAndCarriesResults()
    {
        var s = Sums.Solve("""{"tool":"sums","relation":"juros sobre juros","sums":[{"name":"fator","what":"fator","expression":"1.01^12"},{"name":"total","what":"total em reais","expression":"1000*fator"},{"name":"ganho","what":"ganho","expression":"total-1000"}]}""");
        Assert.Contains("= 1126.82503", s); Assert.Contains("= 126.82503", s); Assert.DoesNotContain("juros sobre juros", s);
    }

    [Theory] [InlineData("""{"tool":"sums","relation":"x","sums":[]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"c+1"}]}""")] [InlineData("""{"tool":"sums","relation":"x","sums":[{"name":"a","what":"a","expression":"1/0"},{"name":"b","what":"b","expression":"a*2"}]}""")] [InlineData("nada")]
    public void NeverGuessesWhatCannotBeComputed(string text) => Assert.Equal("", Sums.Solve(text));

    [Theory]
    [InlineData("PERT", "somar 2, 14 e quatro vezes o 5, e dividir por seis", "2 + 4 * 5 + 14", "46 / 6", "6")]
    [InlineData("taxa anual", "juros compostos de 3 por cento em 12 meses", "pow(1 + 0.03; 12) - 1", "pow(1 + 0.03; 12) - 1 * 100", "42,58")]
    [InlineData("chance", "nenhum seis em 4 lances de 6 lados, com 5 e 1", "pow(5/6,4)", "1 - a", "51,7747%")]
    [InlineData("total", "somar 12 e 24, e dividir 37 por 5", "12 + 24", "37 / 5", "7,4")]   // o 37 foi dito: não é cópia errada
    public void ACopyMistakeIsNotAResult(string asked, string rule, string first, string second, string want) =>
        Assert.Equal(want, Sums.Figure(Sums.Solve($$"""{"asked":"{{asked}}","facts":[],"relation":"{{rule}}","sums":[{"name":"a","what":"primeiro","expression":"{{first}}"},{"name":"b","what":"a vezes 100","expression":"{{second}}"}]}""")));

    [Theory] [InlineData("30 * 5", true)] [InlineData("3 * 5", false)]
    public void TheRuleHasToBeInTheSteps(string years, bool want) => Assert.Equal(want, Sums.Doubt($$"""{"asked":"dias de aviso","facts":[],"relation":"30 dias mais três vezes os anos completos","sums":[{"name":"anos","what":"dias pelos anos","expression":"{{years}}"},{"name":"total","what":"total","expression":"30 + anos"}]}""").Contains("nenhum passo multiplica por 3", StringComparison.Ordinal));
    [Fact] public void WhichSideItIsGoesWithTheNumber() => Assert.Contains("Regra usada: atraso é o planejado menos o entregue", Sums.Solve("""{"asked":"se está adiantado ou atrasado, em reais","facts":[],"relation":"atraso é o planejado menos o entregue","sums":[{"name":"a","what":"diferença","expression":"100 - 90"}]}"""));
    [Fact] public void KeepsOtherAlphabetsOut() { Assert.Contains(@"\u2E80", Grammar.From(Sums.Schema, "quanto dá por ano")); Assert.DoesNotContain(@"\u2E80", Grammar.From(Sums.Schema, "como se escreve obrigado em japonês")); }

    [Fact] public void FormatFitsTheEngine() => Assert.Contains("relation", Grammar.From(Sums.Schema));
    [Fact] public void RefusesALimitItCannotKeep() => Assert.Throws<NotSupportedException>(() => Grammar.From(new System.Text.Json.Nodes.JsonObject { ["type"] = "string", ["pattern"] = "^a$" }));

    [Theory]
    [InlineData("mil e duzentos em doze vezes ou mil e oitenta à vista", "1200|12|1080")] [InlineData("chuveiro de sete mil e quinhentos watts em duzentos e vinte volts", "7500|220")] [InlineData("rendendo zero vírgula oito por cento", "0.8")] [InlineData("zero vírgula zero cinco", "0.05")]
    [InlineData("em mil novecentos e noventa e oito", "1998")] [InlineData("um milhão e meio de linhas e vinte e cinco mil trezentos e quarenta", "1000000|25340")] [InlineData("um carro e uma moto", "")] [InlineData("a um por cento ao mês", "1")] [InlineData("dois, três e quatro", "2|3|4")] [InlineData("cinco mais seis", "5|6")] [InlineData("e aí, tudo bem", "")]
    public void ReadsSpokenNumbers(string text, string want) => Assert.Equal(want, string.Join('|', Said.Numbers(text).Select(n => n.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))));

    [Theory] [InlineData("custa dois reais e oitenta de taxa", "2.8")] [InlineData("paguei vinte reais e cinquenta centavos", "20.5")] [InlineData("dei dez reais e trinta pessoas vieram", "10|30")] [InlineData("ficou em quarenta reais e noventa", "40.9")] [InlineData("paga noventa centavos e custa cem reais", "0.9|100")]
    public void ReadsMoneyWithCents(string text, string want) => Assert.Equal(want, string.Join('|', Said.Numbers(text).Select(n => n.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))));

    [Theory] [InlineData("dormi às onze e quarenta da noite e acordei às seis e quinze", "1420|375")] [InlineData("das nove da manhã até as cinco e meia da tarde", "540|1050")] [InlineData("saio à meia-noite", "0")] [InlineData("cheguei ao meio-dia", "720")] [InlineData("às doze e dez da noite", "10")] [InlineData("a três quilômetros daqui", "")] [InlineData("o resto da dez vezes", "")]
    public void ReadsTheClock(string text, string want) => Assert.Equal(want, string.Join('|', Said.Clocks(text).Select(c => c.Minutes)));

    [Theory] [InlineData("leva uma hora e vinte e quero às sete da noite, começo que horas", "uma hora e vinte = 80 minutos")] [InlineData("dura oito horas e meia", "oito horas e meia = 510 minutos")] [InlineData("trabalho duas horas e trinta pessoas ajudam", "trinta = 30")] [InlineData("o filme tem duas horas e dez minutos", "= 130 minutos")] [InlineData("chego às três horas e dez da tarde", "15:10")]
    public void ReadsHowLongThingsTake(string text, string want) => Assert.Contains(want, Said.Reminder(text));

    [Theory] [InlineData("orçamento de quatrocentos mil, já gastei cento e cinquenta e o que está pronto vale cento e vinte, onde vai parar", "cento e cinquenta = 150000; cento e vinte = 120000")] [InlineData("projeto de seiscentos mil, entreguei trezentos gastando duzentos e cinquenta", "trezentos = 300000; duzentos e cinquenta = 250000")]
    public void OneThousandServesThemAll(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory] [InlineData("ganho vinte mil e trabalho há quinze anos")] [InlineData("devo vinte mil a dez por cento, em trinta dias")] [InlineData("mil e quinhentos em doze vezes")] [InlineData("custa trinta mil e dou cem reais")]
    public void ThousandStaysWhereItBelongs(string text) => Assert.DoesNotContain("dito uma vez", Said.Reminder(text));

    [Theory] [InlineData("o assado leva uma hora e vinte e quero servir às sete da noite, coloco no forno que horas", "Coloque às cinco e quarenta e cinco.", true)] [InlineData("tenho dez caixas de doze, quantas latas", "São 120 latas.", true)] [InlineData("tenho dez caixas de doze, quantas latas", "Você tem dez caixas de doze.", false)]
    [InlineData("comprei faz três dias e quero trocar os dez", "Você tem 7 dias.", false)] [InlineData("quantos anos tem o Brasil", "Tem 526 anos.", false)]
    public void NoticesSumsDoneInTheHead(string said, string speech, bool want) => Assert.Equal(want, Sums.Guess(said, speech));

    [Theory] [InlineData("1126.825", "Viram mil e doze reais.", true)] [InlineData("1126.825", "Viram 1.126,83 reais.", false)] [InlineData("1126.825", "Viram mil cento e vinte e seis reais.", false)] [InlineData("405 (no relógio, 06:45 do dia seguinte)", "Você sai às 06:45.", false)] [InlineData("0.51", "A chance é de 51%.", false)]
    [InlineData("24600", "Dá 24,6 mil reais.", false)] [InlineData("5.417", "São 6 sprints.", false)] [InlineData("6", "São 5 sprints.", true)] [InlineData("30.75 (no relógio, 06:45 do dia seguinte)", "Você sai às 30,75 horas.", true)] [InlineData("6", "Depende do time.", false)] [InlineData("500000", "Vai parar em cincocentos mil.", true)] [InlineData("10 (nota: lá# ou si bemol)", "Sai si maior.", true)] [InlineData("10 (nota: lá# ou si bemol)", "A forma de sol vira lá sustenido.", false)] [InlineData("10 (nota: lá# ou si bemol)", "Sai si bemol maior.", false)]
    public void TheSpokenNumberIsTheCalculatedOne(string result, string speech, bool off) => Assert.Equal(off, Sums.Off($"\n[Contas:\n- a: 1 + 1 = 2\n- b: 3 * 3 = {result}\nCopie = x.]", speech));

    [Theory] [InlineData("500000", "500.000")] [InlineData("1126.825", "1.126,83")] [InlineData("405 (no relógio, 06:45 do dia seguinte)", "06:45 do dia seguinte")] [InlineData("0.125 (12.5%)", "12,5%")] [InlineData("10 (nota: lá# ou si bemol)", "lá#")] [InlineData("80 (1 h 20 min)", "1 h 20 min")]
    public void SaysTheResultAsPeopleDo(string result, string want) => Assert.Equal(want, Sums.Figure($"\n- b: 3 * 3 = {result}\n"));
    [Fact] public void TheResultCannotBeLeftOut() => Assert.Contains("lead{1,14} [(/]? \"R$ 500.000\"", Grammar.From(LocalMind.Told("R$ 500.000")));

    [Theory] [InlineData("400000 - 150", true)] [InlineData("10000 + 1200", false)] [InlineData("400000 / 120 * 150", false)] [InlineData("1000 + 50", false)]
    public void SuspectsALostThousand(string expression, bool want) => Assert.Equal(want, Sums.Doubt(Sum(("a", expression))).Contains("tamanhos muito diferentes", StringComparison.Ordinal));
    [Theory] [InlineData("hora de saída em horas e minutos", "(1335 + 510) / 60", "06:45 do dia seguinte")] [InlineData("hora de saída em minutos totais", "1335 + 510", "06:45 do dia seguinte")] [InlineData("hora de saída no relógio", "1845 / 60", "06:45 do dia seguinte")] [InlineData("horário de começar, em minutos", "1140 - 80", "no relógio, 17:40)")]
    public void AMomentIsAClock(string what, string expression, string want) => Assert.Contains(want, Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
    [Theory] [InlineData("valor da hora de trabalho", "60 * 2")] [InlineData("duração em horas", "61 / 2")]
    public void AnAmountIsNotAClock(string what, string expression) => Assert.DoesNotContain("no relógio", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
    [Fact] public void BitsAreConvertedOnce() { Assert.Contains("só um dos lados", Sums.Doubt(Sum(("megabits", "60000 * 8"), ("tempo", "megabits / (300 / 8)")))); Assert.Contains("só um dos lados", Sums.Doubt(Sum(("segundos dos bits", "60 * 8000 / (300 / 8)")))); Assert.DoesNotContain("só um dos lados", Sums.Doubt(Sum(("megabits", "60000 * 8"), ("tempo", "megabits / 300")))); }
    [Fact]
    public void KeepsTheMinutesOfAClock()
    {
        const string Night = """{"tool":"sums","asked":"a hora de saída do turno","facts":[],"relation":"x","sums":[{"name":"fim","what":"minutos totais desde a meia-noite","expression":"1335 + 510"},{"name":"horas","what":"horas completas da saída","expression":"ceil(fim / 60)"},{"name":"resto","what":"minutos restantes","expression":"fim % 60"}]}""";
        Assert.Contains("06:45", Sums.Figure(Sums.Solve(Night))); Assert.Equal("", Sums.Doubt(Night));
        Assert.Contains("= 2", Sums.Solve("""{"tool":"sums","asked":"preço do estacionamento em reais, por hora cheia","facts":[],"relation":"x","sums":[{"name":"h","what":"horas cobradas","expression":"ceil(95 / 60)"}]}"""));
    }
    [Theory] [InlineData("quanto demora para baixar sessenta giga em trezentos mega", "60*8000/300", true)] [InlineData("quanto é quinze por cento de oitenta", "80*15/100", false)] [InlineData("quanto é quinze por cento de oitenta", "80*0.15", false)] [InlineData("divide cento e quarenta e quatro por doze", "144/12", false)] [InlineData("com vinte por cento de desconto, cento e sessenta vira quanto", "160*0.8", false)]
    public void AProblemIsNotJustASum(string said, string expression, bool want) => Assert.Equal(want, Sums.Modeled(said, expression));
    [Theory] [InlineData("quanto demora para baixar sessenta giga numa internet de trezentos mega", "480000 megabits")] [InlineData("minha internet sobe 20 mega, quanto demora para mandar um vídeo de 1,5 GB", "12000 megabits")]
    public void FilesComeInTheUnitOfTheInternet(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory] [InlineData("tenho dezesseis giga de memória, chega para jogar")] [InlineData("minha internet é de trezentos mega e cai toda hora")]
    public void OnlyFilesAreConverted(string text) => Assert.DoesNotContain("megabits", Said.Reminder(text));
    [Theory] [InlineData("Use uma rede diferente.}", "Use uma rede diferente.")] [InlineData("Escreva {nome}", "Escreva {nome}")] [InlineData("Tudo certo.", "Tudo certo.")]
    public void AStrayBraceIsNotSpoken(string said, string want) => Assert.Equal(want, LocalMind.Clean(said));
    [Theory] [InlineData("2 * 50", true)] [InlineData("2 ^ 8", false)] [InlineData("2 ^ bits", false)] [InlineData("2 ^ 6", false)]
    public void ANumberFromNowhereIsSuspect(string total, bool want) => Assert.Equal(want, Sums.Doubt($$"""{"tool": "sums","asked": "quantos computadores cabem numa rede barra vinte e seis","facts": [{"number": "/26","means": "prefixo da rede"}],"relation": "2 elevado a (32 menos 26), menos 2","sums": [{"name": "bits","what": "quantos bits sobram","expression": "32 - 26"},{"name": "total","what": "quantos endereços existem","expression": "{{total}}"},{"name": "livres","what": "quantos ficam para os computadores","expression": "total - 2"}]}""").Contains("nenhum passo seguinte", StringComparison.Ordinal));
    [Fact] public void TimeIsNotRoundedUp() { Assert.Contains("perdeu os minutos", Sums.Doubt(Sum(("horas", "ceil(1638 / 3600)")))); Assert.DoesNotContain("perdeu os minutos", Sums.Doubt(Sum(("sprints", "ceil(130 / 24)")))); }
    [Fact] public void SuspectsALostThousandInsideAStep() => Assert.Contains("tamanhos muito diferentes", Sums.Doubt(Sum(("gasto", "150 + 120"), ("falta", "400000 - gasto"))));

    private static string Sum(params (string Name, string Expression)[] steps) => $$"""{"tool":"sums","asked":"x","facts":[],"relation":"x","sums":[{{string.Join(",", steps.Select(s => $$"""{"name":"{{s.Name}}","what":"{{s.Name}}","expression":"{{s.Expression}}"}"""))}}]}""";
    [Theory] [InlineData("4 + 13", true)] [InlineData("4 + maior", true)] [InlineData("maior + 2", false)] [InlineData("maior", false)]
    public void APartIsAddedOnlyOnce(string total, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Sum(("design", "4"), ("codigo", "4 + 9"), ("maior", "max(13; 11)"), ("total", total))).Contains("entra duas vezes", StringComparison.Ordinal));
    [Fact] public void InterestKeepsItsStart() => Assert.DoesNotContain("duas vezes", Sums.Doubt(Sum(("juros", "10000 * 1.12 - 10000"), ("imposto", "juros * 0.15"), ("fica", "10000 + juros - imposto"))));
    [Theory] [InlineData("hora extra vale pelo menos 50% a mais, o dobro", "20 * 2", true)] [InlineData("hora extra vale 50% a mais", "20 * 1.5", false)] [InlineData("hora extra vale 50 por cento a mais", "20 + 20 * 0.5", false)] [InlineData("no domingo é 100% a mais", "20 * 2", false)]
    public void TheRuleItSaidIsTheRuleItUses(string rule, string hour, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Sum(("hora", hour), ("total", "10 * hora")).Replace("\"relation\":\"x\"", $"\"relation\":\"{rule}\"", StringComparison.Ordinal)).Contains("nenhum passo usa isso", StringComparison.Ordinal));
    [Fact]
    public void PointsAtWhatDoesNotFit()
    {
        Assert.Contains("nenhum passo seguinte", Sums.Doubt(Sum(("bits", "32 - 26"), ("total", "2 ^ 26 - 2")))); Assert.Contains("só repete um número", Sums.Doubt(Sum(("soma", "2 + 4"), ("tom", "5")))); Assert.Contains("não pôde ser calculado", Sums.Doubt(Sum(("corrente", "7500 / 220"), ("disjuntor", "proximo(34)"))));
        Assert.Equal("", Sums.Doubt(Sum(("bits", "32 - 26"), ("total", "2 ^ bits - 2")))); Assert.Equal("", Sums.Doubt(Sum(("a", "50000 / 10"), ("b", "30000 / 2")))); Assert.Equal("", Sums.Doubt(Sum(("idc", "100 / 120"), ("fim", "500 / (100 / 120)")))); Assert.Equal("", Sums.Doubt("nada"));
    }

    [Theory] [InlineData("cobrou um serviço que eu nunca pedi e já paguei cem reais", false)] [InlineData("em que tom fica se eu subir dois tons", true)] [InlineData("projeto de duzentos mil, entreguei oitenta", true)] [InlineData("quantas câmeras cabem numa rede de vinte", true)] [InlineData("quais são as notas do acorde de mi maior", true)] [InlineData("como eu treino acorde no violão", false)]
    public void OnlyCountsWhenThereIsSomethingToCount(string said, bool want) => Assert.Equal(want, Able.Weighs(said));

    [Theory] [InlineData("(2 * 20 / 10) ** 0.5", "= 2")] [InlineData("sqrt(9)", "= 3")] [InlineData("ceil(5.2) * 2", "= 12")] [InlineData("min(30 + 3 * 25; 90)", "= 90")] [InlineData("max(3, 4)", "= 4")] [InlineData("ceil(12 / 1,5)", "= 8")] [InlineData("ceil(7500 / 220; 10, 16, 20, 25, 32, 40, 50)", "= 40")] [InlineData("max(3; 9; 4)", "= 9")]
    public void UnderstandsHowTheBrainWritesSums(string expression, string want) => Assert.Contains(want + "\n", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"x","expression":"{{expression}}"}]}"""));

    [Theory] [InlineData("sqrt(0-1)")] [InlineData("max(1)")] [InlineData("ceil(60; 10; 20)")] [InlineData("max(10,16,20) where max > 3")] [InlineData("system(1)")]
    public void RefusesWhatIsNotASum(string expression) => Assert.Equal("", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"x","expression":"{{expression}}"}]}"""));

    [Theory] [InlineData("hora de chegada em minutos", "500+180", "no relógio, 11:20")] [InlineData("tempo em horas", "5/2", "2 h 30 min")] [InlineData("fim, em minutos desde a meia-noite", "1280+170", "00:10 do dia seguinte")] [InlineData("chance de sair", "1/8", "(12.5%)")] [InlineData("tempo em segundos", "2000", "cerca de 33 minutos")]
    public void SaysTimeAsPeopleDo(string what, string expression, string want) => Assert.Contains(want, Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
    [Theory] [InlineData("quais são as notas do acorde de si menor", "terça do acorde", "11 + 3", "(nota: ré)")] [InlineData("que acorde sai com capotraste", "acorde que sai", "9 + 2", "(nota: si)")]
    public void NamesTheNote(string asked, string what, string expression, string want) => Assert.Contains(want, Sums.Solve($$"""{"tool":"sums","asked":"{{asked}}","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));
    [Theory] [InlineData("nota final na escola", "5 + 3")] [InlineData("intervalo do acorde em semitons", "4 + 3")]
    public void OnlyMusicHasNotes(string what, string expression) => Assert.DoesNotContain("(nota:", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));

    [Theory] [InlineData("valor da hora em reais", "31/2")] [InlineData("tempo em horas", "3")] [InlineData("caixas", "7.5")]
    public void LeavesOtherNumbersAlone(string what, string expression) => Assert.DoesNotContain(" min)", Sums.Solve($$"""{"tool":"sums","asked":"x","relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));

    private static string Money(string expression) => $$"""{"tool":"sums","asked":"quanto vira","facts":[{"number":"mil reais","means":"valor inicial"},{"number":"1 por cento","means":"taxa mensal"}],"relation":"juros compostos","sums":[{"name":"total","what":"total em reais","expression":"{{expression}}"}]}""";
    [Theory, InlineData("mil_reais * 1.01 ^ 12"), InlineData("valor_inicial * 1.01 ^ 12")]
    public void ANumberCanBeCalledByItsName(string expression) { Assert.Contains("1126.825", Sums.Solve(Money(expression))); Assert.Equal("", Sums.Doubt(Money(expression))); }
    [Fact] public void APercentIsNotGuessedByName() => Assert.Contains("não pôde ser calculado", Sums.Doubt(Money("1000 * taxa_mensal")));
    [Theory, InlineData("1000 * (1 + (1/100)^12)"), InlineData("1000 * 1 + 0.01 ^ 12"), InlineData("1000 * (1+1/100^(12))"), InlineData("1000 * (1 + 1/100) ^ 12"), InlineData("1000 * (1 + 0.01) ^ 12")]
    public void TheParenthesisHoldsTheWholeRate(string expression) { Assert.StartsWith("1126.825", Sums.Final(Sums.Solve(Money(expression)))); Assert.DoesNotContain("eleva só a taxa", Sums.Doubt(Money(expression)), StringComparison.Ordinal); }
    [Fact] public void ARateCalledByNameIsAlsoHeld() => Assert.StartsWith("2421.4", Sums.Final(Sums.Solve("""{"tool":"sums","asked":"quanto valem","facts":[{"number":"dois mil","means":"valor inicial"}],"relation":"juros compostos","sums":[{"name":"taxa_decimal","what":"taxa","expression":"0.8 / 100"},{"name":"meses","what":"meses","expression":"2 * 12"},{"name":"fator","what":"fator de crescimento","expression":"1 + taxa_decimal ^ meses"},{"name":"fim","what":"valor final em reais","expression":"2000 * fator"}]}""")));
    [Fact] public void TheNameOfTheNoteIsNotAStep() { var sum = """{"tool":"sums","asked":"que acorde soa","facts":[{"number":"terceira","means":"casa"}],"relation":"forma mais casa","sums":[{"name":"acorde","what":"nota do acorde","expression":"9 + 3"},{"name":"nome","what":"nome da nota","expression":"dó"}]}"""; Assert.Equal("", Sums.Doubt(sum)); Assert.Contains("(nota: dó)", Sums.Solve(sum)); }
    [Theory, InlineData("entrei em abril e ganho três mil, quanto recebo em dezembro", "de abril a dezembro, contando os dois = 9 meses"), InlineData("de novembro até fevereiro", "= 4 meses")]
    public void MonthsAreCountedByTheProgram(string said, string want) => Assert.Contains(want, Said.Reminder(said), StringComparison.Ordinal);
    [Fact] public void OneMonthIsNotASpan() => Assert.DoesNotContain("contando os dois", Said.Reminder("nasci em março de mil novecentos e noventa"), StringComparison.Ordinal);
    [Theory, InlineData("minha mãe de repente ficou com a fala enrolada e um braço caído"), InlineData("meu avô está com a boca torta"), InlineData("ele desmaiou e não acorda")]
    public void AnEmergencyBringsTheCardWithTheNumber(string said) => Assert.Contains("192", Skills.For(said), StringComparison.Ordinal);
    private static string Net(string first, string second) => $$"""{"tool":"sums","asked":"quantos computadores cabem","facts":[{"number":"vinte e seis","means":"prefixo da rede"}],"relation":"endereços menos rede e difusão","sums":[{"name":"total","what":"endereços","expression":"{{first}}"},{"name":"fim","what":"computadores","expression":"{{second}}"}]}""";
    [Theory, InlineData("2^10", "2^10 - 2", true), InlineData("2^(32-26)", "total - 2", false), InlineData("32 - 26", "2^6 - 2", false)]
    public void AnExponentMustComeFromSomewhere(string first, string second, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Net(first, second)).Contains("o expoente 10", StringComparison.Ordinal));
    [Fact] public void TheShorterSameSumIsNotASlip() => Assert.Equal("66", Sums.Final(Sums.Solve("""{"tool":"sums","asked":"dias de aviso","facts":[{"number":"12","means":"anos completos"}],"relation":"30 dias mais três vezes os anos","sums":[{"name":"base","what":"30 dias mais três vezes os anos","expression":"30 + 3 * 12"},{"name":"soma","what":"soma das partes","expression":"30 + 36"},{"name":"fim","what":"menor entre a soma e 90","expression":"min(66; 90)"}]}""")));
    [Fact] public void OutsideInterestTheExpressionStays() => Assert.Equal("1.25", Sums.Final(Sums.Solve(Sum(("x", "1 + 0.5 ^ 2")))));
    [Fact] public void TheUnknownMayComeWithWords() { var sum = """{"tool":"sums","asked":"prefixo de sub-rede","facts":[{"number":"30","means":"aparelhos"}],"relation":"menor rede com lugar","sums":[{"name":"total","what":"endereços","expression":"2^(32-n)"},{"name":"prefixo","what":"número de bits do prefixo","expression":"n tal que 2^(32-n) - 2 >= 30"}]}"""; Assert.Equal("27", Sums.Final(Sums.Solve(sum))); Assert.Equal("", Sums.Doubt(sum)); }
    [Theory, InlineData("o teste dá cinco por cento de falso positivo em mil reais", true), InlineData("mil reais a um por cento por doze meses", false)]
    public void ANumberThatWasSaidMustAppear(string said, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Money("1000 * 1.01 ^ 12"), said).Contains("não entrou nos dados", StringComparison.Ordinal));
    [Fact] public void RoundsDownToo() => Assert.Contains("= 62", Sums.Solve(Money("floor(2^(32-26)-1.5)")));

    [Fact] public void AStepWrittenAnotherWayIsNotForgotten() => Assert.DoesNotContain("nenhum passo seguinte", Sums.Doubt(Sum(("nao", "1 - 1/6"), ("nenhum", "(1 - 1/6)^4"), ("chance", "1 - (5/6)^4"))));
    private static string Trip(string there, string back) => $$"""{"tool":"sums","asked":"velocidade média de ida e volta","facts":[{"number":"60 km/h","means":"velocidade na ida"},{"number":"40 km/h","means":"velocidade na volta"}],"relation":"distância total dividida pelo tempo total","sums":[{"name":"ida","what":"tempo da ida","expression":"{{there}}"},{"name":"volta","what":"tempo da volta","expression":"{{back}}"},{"name":"media","what":"velocidade média","expression":"2 / (ida + volta)"}]}""";
    [Theory, InlineData("60 / 1000 / 60", "40 / 1000 / 60", true), InlineData("1 / 60", "1 / 40", false)]
    public void AnAverageStaysBetweenItsParts(string there, string back, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Trip(there, back)).Contains("entre a menor e a maior", StringComparison.Ordinal));
    [Theory, InlineData("caixas de um metro e meio quadrado", "um metro e meio quadrado = 1.5 metro quadrados de área"), InlineData("custa dois milhões e meio", "dois milhões e meio = 2500000"), InlineData("um cano de três metros e meio", "três metros e meio = 3.5 metros")]
    public void AHalfBelongsToTheNumber(string text, string want) => Assert.Contains(want, Said.Reminder(text));

    [Theory, InlineData("1 * (80 - t_final) = 3 * (t_final - 20)", "= 35"), InlineData("5 * x + 12 = 2 * x + 30", "= 6"), InlineData("x = 4 * 5", "= 20"), InlineData("100 / x = 8", "= 12.5"), InlineData("x ^ 2 = 144", "= 12"), InlineData("11 + 3 = 14 (que é ré)", "11 + 3 = 14\n"), InlineData("32 - 5 = 99", "= 27")]
    public void SolvesAnEquation(string expression, string want) { var sum = Sum(("a", expression)); Assert.Contains(want, Sums.Solve(sum)); Assert.DoesNotContain("não pôde ser calculado", Sums.Solve(sum)); }
    [Theory, InlineData("2^(32-n) - 2 >= 30", "prefixo da rede", "27"), InlineData("2^(32-n) - 2 >= 50", "prefixo da rede", "26"), InlineData("2^(32-n) - 2 > 30", "prefixo da rede", "26"), InlineData("n * 1.5 >= 13.2", "quantas caixas comprar", "9"), InlineData("n * 40 <= 500", "quantos cabem", "12"), InlineData("p * 0.8 >= 30", "o preço", "37,5")]
    public void SolvesALimit(string expression, string what, string want) { var sum = Labelled(what, ("n", what, expression)); Assert.Equal(want, Sums.Figure(Sums.Solve(sum))); Assert.DoesNotContain("não pôde", Sums.Doubt(sum)); }
    [Fact] public void ACheckIsNotAStep() { var sum = Sum(("total", "2^6 - 2"), ("serve", "total >= 30")); Assert.Contains("= 62", Sums.Solve(sum)); Assert.DoesNotContain("não pôde", Sums.Doubt(sum)); }
    [Theory, InlineData("x + y = 3"), InlineData("x = x + 1"), InlineData("x ^ 2 = 0 - 4"), InlineData("a = b = c")]
    public void LeavesAnEquationWithoutAnswer(string expression) => Assert.Equal("", Sums.Solve(Sum(("s", expression))));
    [Fact] public void TheUnknownCanBeUsedLater() { var sum = Sum(("perdido", "80 - t"), ("t_igual", "80 - t = 3 * (t - 20)"), ("dobro", "t * 2")); Assert.Contains("= 70", Sums.Solve(sum)); Assert.DoesNotContain("não pôde", Sums.Solve(sum)); }

    [Theory, InlineData("1680 - 1500 / 1500 * 100", true), InlineData("(1680 - 1500) / 1500 * 100", false), InlineData("1000 - 500 / 2", false), InlineData("9 * 5 - 3 / 3", false)]
    public void ADifferenceIsDividedWhole(string expression, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Sum(("a", expression))).Contains("entre parênteses", StringComparison.Ordinal));
    [Theory, InlineData("1 / 1", true), InlineData("5 - 5", true), InlineData("1 / 51", false), InlineData("0.5 * 100", false)]
    public void AChanceIsNeitherNeverNorAlways(string expression, bool want) { var sum = Sum(("a", expression)).Replace("\"asked\":\"x\"", "\"asked\":\"chance de estar doente\"", StringComparison.Ordinal); Assert.Equal(want, Sums.Impossible(sum)); Assert.Equal(want, Sums.Doubt(sum).Contains("a chance deu", StringComparison.Ordinal)); }
    [Fact] public void ARuleWithoutStepsIsAskedAgain() { Assert.Contains("nenhum passo", Sums.Doubt(Sum().Replace("\"relation\":\"x\"", "\"relation\":\"some a forma com a casa\"", StringComparison.Ordinal))); Assert.Equal("", Sums.Doubt(Sum())); }
    [Theory, InlineData("a hora de saída do turno", "soma o início com a duração", "1335 + 510", "06:45 do dia seguinte"), InlineData("tempo em segundos para baixar o jogo", "divide o tamanho pela velocidade", "480000 / 300", "cerca de 27 minutos")]
    public void TheAskedUnitCounts(string asked, string what, string expression, string want) => Assert.Contains(want, Sums.Solve($$"""{"tool":"sums","asked":"{{asked}}","facts":[],"relation":"x","sums":[{"name":"x","what":"{{what}}","expression":"{{expression}}"}]}"""));

    private static string Labelled(string asked, params (string Name, string What, string Expression)[] steps) => $$"""{"tool":"sums","asked":"{{asked}}","facts":[{"number":"doze anos","means":"tempo de casa"}],"relation":"x","sums":[{{string.Join(",", steps.Select(s => $$"""{"name":"{{s.Name}}","what":"{{s.What}}","expression":"{{s.Expression}}"}"""))}}]}""";
    [Theory, InlineData("48", 12, "66"), InlineData("90", 5, "45"), InlineData("90", 25, "90"), InlineData("66", 12, "66")]
    public void AResultFromTheHeadGivesWayToTheCalculator(string head, int years, string want)
    {
        var sum = Labelled("dias de aviso prévio", ("base", "30 dias mais três por ano", $"30 + 3 * {years}"), ("resultado", "valor calculado", head), ("final", "o menor entre o resultado e 90", $"min({head}; 90)"));
        Assert.Equal(want, Sums.Final(Sums.Solve(sum))); Assert.Equal("", Sums.Doubt(sum));
    }
    [Fact] public void AChanceCopiedFromTheHeadIsReckoned()
    {
        var sum = Labelled("a chance de as duas serem ases, em porcentagem", ("total", "produto das duas chances", "(4 / 52) * (3 / 51)"), ("resultado_decimal", "valor numérico da conta anterior", "0.0037"), ("resultado_porcentagem", "resultado convertido para porcentagem", "0.37"));
        Assert.StartsWith("0.4524", Sums.Final(Sums.Solve(sum)), StringComparison.Ordinal);
    }
    [Theory, InlineData("limite", "valor máximo da conta", "90"), InlineData("anos", "resultado do cadastro", "12"), InlineData("meses", "meses do ano", "12")]
    public void ANumberThatIsNotAResultStays(string name, string what, string number) => Assert.Equal(number, Sums.Final(Sums.Solve(Labelled("x", ("base", "a soma", "30 + 3 * 12"), (name, what, number)))));
    [Theory, InlineData("1080", true), InlineData("1200", false)]
    public void ADiscountIsMeasuredOnTheFullPrice(string over, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Labelled("o desconto em porcentagem", ("diferenca", "a diferença", "1200 - 1080"), ("desconto", "o desconto", $"120 / {over} * 100"))).Contains("preço cheio", StringComparison.Ordinal));
    [Fact] public void ReadsAPowerWrittenByName() => Assert.StartsWith("42.57", Sums.Final(Sums.Solve(Sum(("fator", "pow(1 + 3 / 100; 12)"), ("ano", "(fator - 1) * 100")))), StringComparison.Ordinal);

    [Fact] public void TheResultIsNotTheExtraStep()
    {
        var sum = Labelled("índice de custo e o que ele diz em dinheiro", ("idc", "índice de custo", "80000 / 100000"), ("idc_result", "valor do índice", "0.8"), ("custo_final", "quanto o projeto vai custar no fim se continuar nesse ritmo", "100000 * 100000 / 80000"));
        Assert.Equal("0.8", Sums.Final(Sums.Solve(sum)));
        Assert.Equal("7", Sums.Final(Sums.Solve(Labelled("dias até terminar tudo", ("a", "dias até a metade", "2 + 3"), ("b", "dias no total", "a + 2")))));
    }
    [Theory, InlineData("ceil(bruta)", "arredonda para cima", true), InlineData("ceil(bruta * 1.1)", "arredonda com a perda", false)]
    public void WhatWasNamedWithoutANumberIsNotForgotten(string expression, string what, bool doubt)
    {
        var sum = Labelled("quantas caixas comprar", ("bruta", "caixas sem perda", "4 * 3 / 1.5"), ("final", what, expression)).Replace("\"doze anos\"", "\"perda\"", StringComparison.Ordinal);
        Assert.Equal(doubt, Sums.Doubt(sum).Contains("ficou sem número", StringComparison.Ordinal));
    }
    [Fact] public void ARuleThatOnlyNamesTheCalculationIsAskedAgain() => Assert.Contains("nenhum passo", Sums.Doubt(Sum().Replace("\"relation\":\"x\"", "\"relation\":\"calcular a probabilidade pelo complemento\"", StringComparison.Ordinal)));

    [Fact] public void TheForgottenResultTakesThePlaceOfTheNumberFromNowhere()
    {
        Assert.Equal("62", Sums.Final(Sums.Solve(Sum(("bits", "32 - 26"), ("todas", "2 ^ 24"), ("uteis", "2 ^ 24 - 2"), ("maximo", "floor(2 ^ 24 - 2)")))));
        Assert.Equal("10", Sums.Final(Sums.Solve(Sum(("diferenca", "1200 - 1080"), ("fracao", "114 / 1200"), ("porcentagem", "114 / 1200 * 100")))));
        Assert.Equal("34", Sums.Final(Sums.Solve(Sum(("a", "4 * 5"), ("b", "2 * 7"), ("total", "a + b")))));          // o 20 é usado mais adiante
        Assert.Equal("75", Sums.Final(Sums.Solve(Sum(("a", "4 * 5"), ("b", "15 * 5"), ("total", "b")))));
    }
    [Theory, InlineData("valor que cada pessoa paga", "42.35"), InlineData("quantas parcelas a pessoa paga", "43")]
    public void MoneyKeepsItsCents(string what, string want) => Assert.Equal(want, Sums.Final(Sums.Solve(Labelled("quanto cada um deve pagar", ("total", "a conta com o serviço", "231 + (231 * 10 / 100)"), ("parte", what, "ceil((231 + (231 * 10 / 100)) / 6)")))));
    [Fact] public void NumbersSpelledInsideTheSumAreRead() => Assert.Equal("1", Sums.Final(Sums.Solve(Sum(("area_parede", "cinco * dois e oitenta"), ("area_total", "area_parede * duas"), ("latas", "ceil(area_total / quarenta)")))));
    [Fact] public void ANoteKeepsItsNameWhenSemitonesAreMentioned()
    {
        var chord = Sums.Solve(Labelled("notas do acorde de sol maior", ("base", "número da nota sol na lista", "7"), ("terceira", "nota que fica 4 semitons acima da base", "7 + 4 = 11"), ("quinta", "nota que fica 7 semitons acima da base", "7 + 7 = 14")));
        Assert.Contains("(nota: si)", chord); Assert.Contains("(nota: ré)", chord); Assert.True(Sums.Off(chord, "São sol, dó sustenido e mi."));
    }
    [Theory, InlineData("715", true), InlineData("695", false)]
    public void AClockReadFromTheHeadIsSuspect(string end, bool doubt) => Assert.Equal(doubt, Sums.Doubt(Labelled("tempo da reunião em minutos, de 09:50 a 11:35", ("inicio", "início em minutos", "590"), ("fim", "fim em minutos", end), ("dura", "tempo em minutos", $"{end} - 590"))).Contains("achado de cabeça", StringComparison.Ordinal));
    [Fact] public void ClocksAndMeasuresAreReadAsTheyAreSaid()
    {
        Assert.Equal("590|695", string.Join('|', Said.Clocks("a reunião começou às nove e cinquenta e acabou onze e trinta e cinco").Select(c => c.Minutes)));
        Assert.Equal("5|2.8|40", string.Join('|', Said.Numbers("parede de cinco metros por dois e oitenta, a lata rende quarenta").Select(n => n.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Equal("1.75", string.Join('|', Said.Numbers("tenho um metro e setenta e cinco").Select(n => n.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))));
    }
    [Theory, InlineData("1 + 1", true), InlineData("1000 * 1.01 ^ 12", false)]
    public void WhatWasSaidAndNotUsedIsPointedOut(string expression, bool doubt) => Assert.Equal(doubt, Sums.Doubt($$"""{"tool":"sums","asked":"quanto vira","facts":[{"number":"1000","means":"valor inicial"},{"number":"1","means":"taxa"},{"number":"12","means":"meses"}],"relation":"juros compostos","sums":[{"name":"base","what":"valor inicial","expression":"1000"},{"name":"fim","what":"valor final","expression":"{{expression}}"}]}""").Contains("fora da conta", StringComparison.Ordinal));
    [Fact] public void TheSameResultFoundTwiceIsNotForgotten() => Assert.Equal("", Sums.Doubt(Sum(("prefixo", "32 - 5"), ("bits", "2 + 3"), ("outra", "32 - bits"))));
    [Fact] public void AComparisonAnswersTheQuestion()
    {
        var sum = Sums.Solve(Sum(("consumo", "25 * 6"), ("aguenta", "200 > consumo"))); Assert.Contains("200 > 150 é verdadeiro", sum); Assert.Equal("150", Sums.Final(sum));
        Assert.Contains("28 > 40 é falso", Sums.Solve(Sum(("area", "14 * 2"), ("falta", "area > 40"))));
    }
    [Theory, InlineData("10000 + 6000 + 3000 + 1000", true), InlineData("6000 + 3000 + 1000", false)]
    public void TheTotalIsNotAddedToItsParts(string expression, bool doubt) => Assert.Equal(doubt, Sums.Doubt($$"""{"tool":"sums","asked":"total","facts":[{"number":"dez mil","means":"em três ações"},{"number":"6000","means":"uma"},{"number":"3000","means":"outra"},{"number":"1000","means":"última"}],"relation":"somar","sums":[{"name":"total","what":"valor total","expression":"{{expression}}"}]}""").Contains("já é a soma", StringComparison.Ordinal));
    [Theory, InlineData("90000 / 75000", "ficou acima de 1"), InlineData("80000 / 100000", "ficou abaixo de 1")]
    public void AnIndexSaysItsSide(string expression, string want) => Assert.Contains(want, Sums.Solve(Labelled("o índice de custo", ("idc", "índice de custo", expression))));
    [Fact] public void AMeasureCanFollowAnother() => Assert.Contains("3.2", string.Join('|', Said.Numbers("um tapete de dois e meio por três e vinte cobre").Select(n => n.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))));
    [Theory, InlineData("comprei por cento e vinte e quero lucro", "120"), InlineData("dez por cento e vinte reais", "10|20"), InlineData("quero vinte e cinco por cento", "25"), InlineData("quanto por cento e vinte reais", "20")]
    public void APriceIsNotAPercentage(string text, string want) => Assert.Equal(want, string.Join('|', Said.Numbers(text).Select(n => n.Value)));
    [Theory, InlineData("quais são as notas do acorde de mi maior", "mi = 4 na"), InlineData("acorde de fá sustenido menor", "fá sustenido = 6 na"), InlineData("escala de si bemol", "si bemol = 10 na")]
    public void ANoteComesWithItsNumber(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Fact] public void OnlyMusicGetsNoteNumbers() => Assert.Equal("", Said.Reminder("o carro ficou lá e o sol estava forte para mi"));
    [Theory, InlineData("índice de custo", "70000 / 60000", "abaixo do custo"), InlineData("índice de custo", "60000 / 75000", "acima do custo"), InlineData("índice de prazo", "70000 / 80000", "atrasado"), InlineData("índice de prazo", "60000 / 50000", "adiantado")]
    public void AProjectIndexIsReadForHer(string what, string expression, string want) => Assert.Contains(want, Sums.Solve(Labelled("como está o projeto pelo que foi entregue", ("i", what, expression), ("r", "atraso em reais", "80000 - 70000"))));
    [Theory, InlineData("5000 * 0.5", true), InlineData("5000 * 0.5 / 100", false)]
    public void ARateIsNotAHalf(string expression, bool doubt) => Assert.Equal(doubt, Sums.Doubt($$"""{"tool":"sums","asked":"quanto rende","facts":[{"number":"5000","means":"na poupança"},{"number":"0,5","means":"rendimento da poupança ao mês"}],"relation":"x","sums":[{"name":"r","what":"rendimento","expression":"{{expression}}"}]}""").Contains("em por cento e entrou", StringComparison.Ordinal));
    [Fact] public void AThousandSaidOnceIsNotMissing() => Assert.Equal("", Sums.Doubt("""{"tool":"sums","asked":"atraso","facts":[{"number":"80000","means":"planejado"},{"number":"70000","means":"entregue"}],"relation":"x","sums":[{"name":"a","what":"atraso","expression":"80000 - 70000"}]}""", "planejei oitenta mil e entreguei setenta"));
    [Theory, InlineData("quantos computadores cabem numa rede barra vinte e seis", "64 endereços, dos quais 62"), InlineData("quantas redes barra vinte e oito cabem dentro de uma barra vinte e quatro", "cabem 16 redes /28"), InlineData("numa rede /29 sobram quantos", "8 endereços, dos quais 6")]
    public void ANetworkComesWithItsSize(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("comi uma barra de vinte e seis gramas"), InlineData("dia 24/12 a rede cai")]
    public void NotEveryBarIsANetwork(string text) => Assert.DoesNotContain("bits livres", Said.Reminder(text));
    [Theory, InlineData("chega num lugar três horas adiantado", "a mais: hora de lá = hora daqui + 3"), InlineData("lá são cinco horas a menos", "daqui - 5"), InlineData("o fuso de lá fica uma hora atrás", "daqui - 1")]
    public void TheOtherClockSaysItsSide(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Fact] public void ALateFlightIsNotATimeZone() => Assert.DoesNotContain("relógio marca", Said.Reminder("meu voo está três horas atrasado"));
    [Theory, InlineData("jogo dois dados, qual a chance de sair a soma dez", "3 somam 10"), InlineData("dois dados somarem sete", "6 somam 7")]
    public void ThePairsOfDiceAreCounted(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Fact] public void AnArticleIsNotPartOfThePrice() => Assert.Equal("180|120", string.Join('|', Said.Numbers("vendi por cento e oitenta uma coisa que me custou cento e vinte").Select(n => n.Value)));
    [Fact] public void MinutesReadAsHoursAreNotForgotten() => Assert.Equal("", Sums.Doubt(Sum(("chegada", "22 * 60 + 11 * 60"), ("em_horas", "chegada / 60"), ("local", "chegada + 3 * 60"))));
    [Theory, InlineData("100000 * 0.8", true), InlineData("60000 - 75000", false)]
    public void ABudgetNobodyToldIsNotInvented(string expression, bool doubt) => Assert.Equal(doubt, Sums.Doubt($$"""{"tool":"sums","asked":"como está","facts":[{"number":"50000","means":"planejado"},{"number":"60000","means":"entregue"},{"number":"75000","means":"gasto"}],"relation":"x","sums":[{"name":"a","what":"índice de prazo","expression":"60000 / 50000"},{"name":"b","what":"custo","expression":"{{expression}}"}]}""", "era para entregar cinquenta mil, entreguei sessenta e gastei setenta e cinco").Contains("ninguém disse", StringComparison.Ordinal));
    [Fact] public void SundayWithoutADayOffIsNotASpareMargin() => Assert.Equal("", Sums.Doubt("""{"tool":"sums","asked":"quanto recebo","facts":[{"number":"30 reais","means":"hora"},{"number":"6 horas","means":"no domingo"},{"number":"sem folga","means":"não terá descanso"}],"relation":"domingo sem folga vale 2 vezes","sums":[{"name":"base","what":"seis horas","expression":"30 * 6"},{"name":"total","what":"em dobro","expression":"base * 2"}]}"""));
    [Theory, InlineData("uma doença atinge uma pessoa em cada mil", "de 1000, 1 sim e 999 não"), InlineData("três em cada dez clientes desistem", "de 10, 3 sim e 7 não")]
    public void OneInAThousandIsNotAThousand(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("rendendo um por cento ao mês por dois anos", "dois anos = 24 meses"), InlineData("mil a um por cento ao mês dá quanto em um ano", "um ano = 12 meses")]
    public void YearsAreCountedInMonthsWhenTheRateIsMonthly(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Fact] public void YearsStayYearsOtherwise() => Assert.DoesNotContain("meses", Said.Reminder("trabalhei doze anos na firma"));
    [Fact] public void HowManyPointsThereAreIsNotAValue() => Assert.Equal("", Sums.Doubt("""{"tool":"sums","asked":"PERT em dias","facts":[{"number":"2","means":"otimista"},{"number":"5","means":"provável"},{"number":"14","means":"pessimista"}],"relation":"PERT","sums":[{"name":"m","what":"média","expression":"(2 + 4 * 5 + 14) / 6"}]}""", "na estimativa de três pontos, otimista dois dias, provável cinco, pessimista quatorze, qual é o PERT"));
    [Fact] public void ACommentAfterTheSumIsNotAFailure() => Assert.Equal("", Sums.Doubt(Sum(("indice", "80000 / 100000"), ("sentido", "0.8 significa que para cada real gasto, só foi entregue 0.8 de valor"))));
    [Fact] public void ToldThatAStepIsMissingItHasToWriteOne() => Assert.NotEqual(Grammar.From(Sums.Schema), Grammar.From(Sums.Stern));
    [Fact] public void ASentenceInPlaceOfAStepIsAComment() => Assert.Equal("", Sums.Doubt(Sum(("divisao", "80000 / 100000"), ("resultado_idc", "0.8"), ("interpretacao", "o projeto gastou mais do que entregou até agora"))));
    [Fact] public void WordsThatAskForASumAreStillAFailure() => Assert.Contains("não pôde ser calculado", Sums.Doubt(Sum(("indice", "80000 / 100000"), ("impacto", "valor planejado para esta etapa menos valor entregue"))));
    [Theory, InlineData("44", "40"), InlineData("40", "40")]
    public void ASlipBeforeTheListIsCorrected(string head, string want) => Assert.Contains($"= {want}", Sums.Solve(Labelled("disjuntor em amperes", ("corrente", "corrente em amperes", "4400 / 110"), ("disjuntor", "disjuntor em amperes", $"ceil({head}; 10; 16; 20; 25; 32; 40; 50; 63)"))));
    [Theory, InlineData("preciso de uma sub-rede para trinta aparelhos, qual prefixo eu uso", "/27 (30 endereços úteis), já contando"), InlineData("qual prefixo para 50 computadores na rede", "50 aparelhos, com ou sem o roteador, é a /26"), InlineData("sub-rede para cento e vinte e seis máquinas", "/25 (126 endereços úteis), já contando")]
    public void TheSmallestNetworkComesReady(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("fui a sessenta por hora e voltei a quarenta pelo mesmo caminho, qual foi minha velocidade média", "4800 / 100"), InlineData("fui a 80 por hora e voltei a 120, qual a velocidade média", "19200 / 200")]
    public void ThereAndBackComesInHours(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Fact] public void ATeamSpeedIsNotATrip() => Assert.DoesNotContain("trecho", Said.Reminder("a velocidade média do time é trinta pontos e faltam noventa"));
    [Theory, InlineData("lá são três horas a mais que aqui e falo com ele às nove da manhã", true), InlineData("que horas são em Lisboa", false), InlineData("lá são três horas a mais, que horas são em Lisboa", false)]
    public void AKnownOffsetIsASum(string text, bool want) => Assert.Equal(want, Said.Offset(text));
    [Theory, InlineData("divido uma rede barra vinte e quatro em quatro partes iguais", "cada parte é uma /26, com 62"), InlineData("quero dividir a rede /24 em 3 partes", "cada parte é uma /26"), InlineData("tiro duas cartas de um baralho de cinquenta e duas sem devolver", "a segunda de 51"), InlineData("uma urna com cinco bolas, tiro duas sem repor", "tira só 1 do total"), InlineData("dois pintores pintam a casa em seis dias, com três pintores leva quantos dias", "= 12 dias de trabalho de um só; com 3"), InlineData("4 máquinas fazem o lote em 6 horas, e 8 máquinas", "= 24 horas")]
    public void WhatSheCountedWrongComesCounted(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("duas pessoas chegam em seis dias e quero três quartos"), InlineData("dividi a conta em quatro partes")]
    public void NotEveryCountIsACrewOrANetwork(string text) { Assert.DoesNotContain("serviço inteiro", Said.Reminder(text)); Assert.DoesNotContain("cada parte é", Said.Reminder(text)); }
    [Fact] public void ASprintIsNotCutInHalf() => Assert.Contains("= 12", Sums.Solve(Labelled("quantas semanas", ("total_sprints", "número de sprints necessárias para acabar o backlog", "100 / 18"), ("semanas", "tempo total em semanas", "total_sprints * 2"))));
    [Fact] public void PointsPerSprintKeepTheirFraction() => Assert.Contains("18.5", Sums.Solve(Labelled("média", ("media", "média de pontos por sprint", "37 / 2"))).Replace(',', '.'));
    [Fact] public void ASumWrittenInWordsIsDone() => Assert.Equal("", Sums.Doubt(Labelled("quanto vou gastar", ("idc", "índice de custo", "cem mil dividido por noventa mil"), ("final", "custo final", "trezentos mil multiplicado por idc"))));
    [Fact] public void ACommaIsADecimalPoint() => Assert.Equal("", Sums.Doubt("""{"tool":"sums","asked":"quantas placas","facts":[{"number":"4 metros","means":"largura"},{"number":"3,5 metros","means":"comprimento"},{"number":"50 centímetros","means":"lado"}],"relation":"área sobre área","sums":[{"name":"area_piso","what":"área do piso","expression":"4 * 3,5"},{"name":"area_placa","what":"área da placa","expression":"0,5 * 0,5"},{"name":"placas","what":"quantas placas","expression":"ceil(area_piso / area_placa)"}]}"""));
    [Fact] public void TheThirdOfAChordIsNotForgotten() => Assert.Equal("", Sums.Doubt(Labelled("notas do acorde", ("base", "nota ré", "2"), ("terca", "terça menor somada à base", "2 + 3"), ("quinta", "quinta justa somada à base", "2 + 7")), "quais são as notas do acorde de ré menor"));
    [Theory, InlineData("um aquecedor ligado três horas por dia gasta quanto em trinta dias", "em 30 dias = 90 horas"), InlineData("o time faz quinze por sprint de três semanas", "sprints inteiras x 3"), InlineData("com sprints de duas semanas, são quantas semanas", "sprints inteiras x 2"), InlineData("ganho cinco mil, gasto três mil e oitocentos, em quantos meses junto quinze mil", "= 1200"), InlineData("um lugar com cinco horas a menos, são dez da noite aqui", "22:00"), InlineData("quatro metros por três e meio", "três e meio = 3.5")]
    public void WhatWasLostOnTheWayComesReady(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("são doze pessoas na festa"), InlineData("são vinte e três da equipe de vendas"), InlineData("é uma pessoa boa")]
    public void PeopleAreNotAnHour(string text) => Assert.Empty(Said.Clocks(text));
    [Theory, InlineData("ganho três mil e gasto cinco mil"), InlineData("trabalho oito horas por dia"), InlineData("a sprint começa na segunda e dura o mês")]
    public void NothingIsAddedWithoutTheNumbers(string text) { var all = Said.Reminder(text); Assert.DoesNotContain("sobra", all); Assert.DoesNotContain("ao todo", all); Assert.DoesNotContain("cada sprint", all); }
    [Fact] public void AnHourAndAHalfIsNotAMissingNumber() => Assert.Equal("", Sums.Doubt(Labelled("chegar que horas", ("saida", "hora de saída em minutos desde a meia-noite", "7 * 60 + 40"), ("chegada", "hora de chegada em minutos desde a meia-noite", "saida + 95")), "saio de casa às sete e quarenta e o trajeto leva uma hora e trinta e cinco, chego que horas"));
    [Fact] public void ARateAloneIsNotRaised() => Assert.Contains("(1 + 0.009) ^ 12", Sums.Solve("""{"tool":"sums","asked":"rendimento anual em por cento","facts":[{"number":"100","means":"cota"}],"relation":"taxa mensal composta","sums":[{"name":"mensal","what":"retorno mensal","expression":"0.9 / 100"},{"name":"anual","what":"retorno anual em por cento","expression":"((0.009 ^ 12) - 1) * 100"}]}""").Replace("((1", "(1"));
    [Fact] public void AFallKeepsItsPower() => Assert.Contains("0.9 ^ 12 - 1", Sums.Solve("""{"tool":"sums","asked":"queda em um ano","facts":[{"number":"10","means":"queda ao mês"}],"relation":"taxa de queda","sums":[{"name":"a","what":"variação","expression":"0.9 ^ 12 - 1"}]}"""));
    [Fact]
    public void TheNotesOfAChordAreAllTheAnswer()
    {
        var chord = Sums.Solve(Labelled("notas do acorde de sol maior", ("base", "número da nota sol", "7 + 0"), ("d", "nota da terça", "7 + 4"), ("g", "nota da quinta", "14 - 12")));
        Assert.Contains("todas as notas", chord); Assert.False(Sums.Off(chord, "As notas do acorde de sol maior são sol,")); Assert.True(Sums.Off(Sums.Solve(Labelled("que acorde soa", ("a", "nota do acorde", "9 + 2"))), "Soa como sol."));
    }
    [Fact] public void ATinyNumberIsNotAWayAroundTheFigure() => Assert.Contains("₀-₉", Grammar.From(LocalMind.Told("10")));
    [Theory, InlineData("a tela ficou azul depois que instalei uma memória nova", true), InlineData("meu PC está lento, faz um diagnóstico", false)]
    public void WhatChangedIsAlreadyKnown(string said, bool hidden) => Assert.Equal(hidden, LocalMind.Misplaced("system.diagnose", said, []));
    [Theory, InlineData("no Excel quero que a célula fique vermelha quando o prazo já passou", true), InlineData("no Excel quero ver o total da minha planilha de gastos", false)]
    public void AskingHowIsNotReadingAFile(string said, bool general) => Assert.Equal(general, Able.General(said));
    [Theory, InlineData("uma camisa subiu de cinquenta para sessenta reais, aumentou quantos por cento", "= 20%"), InlineData("o aluguel passou de 1200 para 1080", "caiu 120"), InlineData("quantas redes barra vinte e sete cabem numa barra vinte e quatro", "cabem 8 redes /27")]
    public void AChangeIsMeasuredOnTheOldValue(string text, string want) => Assert.Contains(want, Said.Reminder(text));
    [Theory, InlineData("a reunião foi de três horas para o time todo"), InlineData("viajo de carro para São Paulo")]
    public void NotEveryFromToIsAChange(string text) => Assert.DoesNotContain("valor de antes", Said.Reminder(text));
    [Fact] public void WhereSheLivesHasAnOffset() => Assert.True(Said.Offset("são três da tarde aqui e minha prima mora onde são quatro horas a mais, que horas são lá"));
    [Fact] public void AnArticleBeforeAStepIsNothing() => Assert.Equal("2000", Sums.Final(Sums.Solve(Labelled("quantas cópias", ("razao", "razão entre as impressoras", "cinco dividido por três"), ("producao", "cópias em uma hora", "mil e duzentas vezes a razao"))))[..4]);
    [Fact] public void SprintsAreNotSoldInSizes() => Assert.Contains("= 10", Sums.Solve(Labelled("quantas semanas", ("sprints_necessarias", "número de sprints para 100 pontos", "100 / 22"), ("sprints_arredondadas", "número de sprints inteiras", "ceil(sprints_necessarias; 16; 20; 25)"), ("semanas", "tempo total em semanas", "sprints_arredondadas * 2"))));
    [Fact] public void ACountIsNeverAlmostNothing() => Assert.True(Sums.Impossible(Labelled("quantas redes /27 cabem numa rede /24", ("diff", "diferença", "8 - 27"), ("power", "quantas cabem", "2 ^ diff"))));
    [Theory, InlineData("meu fone bluetooth conecta mas o som continua saindo na caixa", true), InlineData("abre as configurações de som", false), InlineData("o som está baixo mas não sei onde mexo", false)]
    public void AComplaintIsNotAScreen(string said, bool hidden) => Assert.Equal(hidden, LocalMind.Misplaced("settings.open", said, []));
    [Fact]
    public void ARepeatedSentenceEndsTheSpeech()
    {
        var (text, closed) = SpeechFlow.Speech("""{"tool": "answer","speech": "Você paga 2.040 reais. O desconto é de quinze por cento. O desconto é de quinze por cento. O desc""");
        Assert.Equal("Você paga 2.040 reais. O desconto é de quinze por cento.", text); Assert.True(closed);
        Assert.False(SpeechFlow.Speech("""{"tool": "answer","speech": "Sim. Pode ir agora. Sim. Mas leve um casaco""").Closed);
    }
}
