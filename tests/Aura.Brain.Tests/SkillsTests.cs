using Aura.Brain;

namespace Aura.Brain.Tests;

public sealed class SkillsTests
{
    [Fact]
    public void EveryCardIsShortAndCanBeFound()
    {
        Assert.True(Skills.All.Count >= 28); Assert.Equal(Skills.All.Count, Skills.All.Select(s => s.Name).Distinct().Count());
        Assert.All(Skills.All, s => { Assert.InRange(s.Body.Length, 300, 1750); Assert.True(s.When.Length > 5); Assert.All(s.When, w => Assert.True(w.TrimEnd('*').Length > 1, s.Name + ": " + w)); Assert.True(s.Description.Length > 10); });
    }

    [Theory]
    [InlineData("comprei pela internet há quatro dias e me arrependi, a loja diz que só troca", "consumidor")] [InlineData("a geladeira nova veio com defeito e a loja mandou falar com o fabricante", "consumidor")] [InlineData("preciso do total de vendas de cada mês numa consulta só", "dados")]
    [InlineData("minha função às vezes devolve zero vírgula três", "programacao")] [InlineData("meu programa funciona na minha máquina e quebra no servidor", "programacao")]
    [InlineData("quantos aparelhos cabem numa sub-rede barra vinte e oito", "redes")] [InlineData("comprei memória e ela roda mais devagar", "computador")] [InlineData("fui demitido, quanto eu recebo de rescisão", "trabalho-brasil")]
    [InlineData("quero um visto de trabalho para o Canadá", "canada")] [InlineData("me ajuda a melhorar meu inglês", "ingles")] [InlineData("analisa a minha carteira de ações", "investimentos")] [InlineData("como eu preencho esse formulário", "formularios")] [InlineData("na sprint o diretor quer decidir sozinho", "scrum")] [InlineData("treina uma entrevista de emprego comigo", "carreira")]
    public void FindsTheSubject(string said, string name) => Assert.Contains(name, Skills.Find(said).Select(s => s.Name));

    [Theory] [InlineData("abre a planilha de gastos")] [InlineData("toca uma música")] [InlineData("que horas são")] [InlineData("aumenta o volume")] [InlineData("oi, tudo bem com você")] [InlineData("bota o OBS pra gravar")] [InlineData("me lembra de tomar o remédio às dez da noite depois do jantar")] [InlineData("configura o OBS para live")]
    public void StaysOutOfOrdersAndSmallTalk(string said) => Assert.Equal("", Skills.For(said));

    [Fact] public void NeverMoreThanTwo() => Assert.True(Skills.Find("no Canadá vale a pena negociar salário na entrevista em inglês, com visto e investimentos").Count <= 2);
    [Fact] public void RefusesACardWithoutHeader() => Assert.Throws<FormatException>(() => Skills.Parse("só texto"));
}
