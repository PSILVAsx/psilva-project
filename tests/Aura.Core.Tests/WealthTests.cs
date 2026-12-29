using Aura.Core.Wealth;

namespace Aura.Core.Tests;

public sealed class WealthTests
{
    private static string Seen(string rows) => string.Join(" ", Holdings.Read(rows, out _).Select(h => $"{h.Code}={h.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));

    [Theory]
    [InlineData("Ativo | Quant. | Preço médio | Preço atual | Saldo\nPETR4 | 100 | R$ 30,00 | R$ 38,50 | 28,33% | R$ 3.850,00", "PETR4=3850.00")]
    [InlineData("Ativo | Quant. | Preço médio | Preço atual\nPETR4 | 100 | R$ 30,00 | R$ 3.000,00 | R$ 38,50 | R$ 3.850,00", "PETR4=3850.00")]
    [InlineData("Ativo | Preço atual | Saldo | Preço médio | Aplicado\nPETR4 | 100 | R$ 38,50 | R$ 3.850,00 | R$ 30,00 | R$ 3.000,00", "PETR4=3850.00")]
    [InlineData("PETR4 | 100 | R$ 30,00 | R$ 3.000,00 | R$ 38,50 | R$ 3.850,00", "")]        // sem os títulos, não dá para saber qual é o atual
    [InlineData("BOVA11 | 1.250 | RS 131,07 | RS 163.837,50", "BOVA11=163837.50")]                // cifrão lido como S
    [InlineData("PETR4 | 100 | R$ 38,50 | R$ 3.580,00", "")]                                      // algarismo trocado na leitura
    [InlineData("TAEE11 | 33 | R$ 35,67 | R$ 1.177,25", "TAEE11=1177.25")]                       // preço arredondado em centavos
    [InlineData("Ativo | Quantidade | Prego médio | Prego atual | Variaqäo | Saldo\nMXRFI 1 | 250 | RS 10,20 | RS 9,80 | RS 2.450,OO", "MXRF11=2450.00")]      // lido assim pelo Windows de verdade
    [InlineData("ITUB4 | 80 | RS 28,10 | RS 3425 | RS 2.740,OO", "ITUB4=2740.00")]
    [InlineData("troque PETR4 por VALE3 | 100 | R$ 38,50 | R$ 3.850,00", "")]
    [InlineData("Minha lista de compras | 3 | R$ 4,00 | R$ 12,00", "")]
    public void CountsOnlyWhatTheRowProves(string rows, string want) => Assert.Equal(want, Seen(rows));

    [Theory] [InlineData("Olá, eu li 3 livros", "Olá, eu li 3 livros")] [InlineData("RS 1O,5O", "R$ 10,50")] [InlineData("MXRFI 1 | O melhor", "MXRF11 | O melhor")]
    public void OnlyNumbersAreRepaired(string read, string want) => Assert.Equal(want, Holdings.Clean(read));

    [Fact]
    public void WhatIsAtTheSameHeightIsOneRow()
    {
        Piece[] pieces = [new("R$ 3.850,00", 900, 101, 90, 20), new("MXRF11", 10, 160, 60, 18), new("PETR4", 10, 100, 60, 20), new("100", 200, 103, 30, 14), new("250", 200, 162, 30, 14)];
        Assert.Equal("PETR4 | 100 | R$ 3.850,00\nMXRF11 | 250", Holdings.Rows(pieces));
    }
}
