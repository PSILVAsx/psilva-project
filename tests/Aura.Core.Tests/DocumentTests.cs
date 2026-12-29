using System.IO.Compression;
using System.Text;
using Aura.Core.Desktop;
using Aura.Core.Documents;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Aura.Core.Tests;

public sealed class DocumentTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aura-doc-").FullName; public void Dispose() => Directory.Delete(_folder, true);
    private sealed class Paper(string? text = null) : IClipboard { public string? Text = text; public string? Read() => Text; public void Write(string t) => Text = t; }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 27, 15, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private readonly Paper _paper = new(); private readonly Clock _clock = new();
    private DocumentTools Tools() => new(new FileFinder([_folder], _clock).Find, _paper, _clock);
    private static ToolResult Run(DocumentTools t, params (string, object)[] given) => t.Create().First().ExecuteAsync(new("pt", given.ToDictionary(g => g.Item1, g => g.Item2)), default).Result;
    private string Save(string name, byte[] bytes) { var p = Path.Combine(_folder, name); File.WriteAllBytes(p, bytes); return p; }
    private string Office(string name, params (string Path, string Xml)[] parts)
    {
        using var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var (p, x) in parts) { using var s = new StreamWriter(z.CreateEntry(p).Open()); s.Write(x); }
        return Save(name, m.ToArray());
    }
    private static string Read(string path) => DocumentReader.Read(path, default).Text;

    [Fact]
    public void ReadsWord()
    {
        var p = Office("contrato.docx", ("word/document.xml", """<w:document xmlns:w="w"><w:body><w:p><w:r><w:t>Prazo:</w:t></w:r><w:r><w:t xml:space="preserve"> 20 de janeiro</w:t></w:r></w:p><w:p><w:r><w:instrText>HYPERLINK x</w:instrText></w:r><w:r><w:t>Multa de 2%</w:t></w:r></w:p></w:body></w:document>"""));
        Assert.Equal("Prazo: 20 de janeiro\nMulta de 2%", Read(p));
    }

    [Fact]
    public void ReadsSlidesInOrder()
    {
        string S(string t) => $"""<p:sld xmlns:p="p" xmlns:a="a"><a:p><a:r><a:t>{t}</a:t></a:r></a:p></p:sld>""";
        Assert.Equal("[Slide 1]\num\n[Slide 2]\ndois\n[Slide 10]\ndez", Read(Office("a.pptx", ("ppt/slides/slide10.xml", S("dez")), ("ppt/slides/slide2.xml", S("dois")), ("ppt/slides/slide1.xml", S("um")), ("ppt/slides/_rels/slide1.xml.rels", "<x/>"))));
    }

    [Fact]
    public void ReadsSheetsByRow() => Assert.Equal("[Planilha 1]\nCusto | 1500\nSim | direto", Read(Office("a.xlsx", ("xl/sharedStrings.xml", """<sst xmlns="x"><si><t>Custo</t></si><si><r><t>S</t></r><r><t>im</t></r></si></sst>"""),
        ("xl/worksheets/sheet1.xml", """<worksheet xmlns="x"><sheetData><row><c t="s"><v>0</v></c><c><f>1000+500</f><v>1500</v></c></row><row><c t="s"><v>1</v></c><c t="inlineStr"><is><t>direto</t></is></c></row></sheetData></worksheet>"""))));

    [Fact]
    public void ReadsPdf()
    {
        var b = new PdfDocumentBuilder(); var page = b.AddPage(595, 842); var font = b.AddStandard14Font(Standard14Font.Helvetica); page.AddText("Entrega em 20 de janeiro", 12, new PdfPoint(50, 700), font); page.AddText("Valor 45 mil reais", 12, new PdfPoint(50, 670), font);
        var text = Read(Save("proposta.pdf", b.Build())); Assert.Contains("Entrega em 20 de janeiro", text); Assert.Contains("Valor 45 mil reais", text);
    }

    [Fact]
    public void ReadsOldAndNewTextFiles() { Assert.Equal("ação já", Read(Save("a.txt", Encoding.UTF8.GetBytes("ação já")))); Assert.Equal("ação já", Read(Save("b.txt", Encoding.Latin1.GetBytes("ação já")))); }

    [Fact]
    public void AHugeOneIsCutAndADangerousOneRefused()
    {
        var r = DocumentReader.Read(Save("a.txt", Encoding.UTF8.GetBytes(new string('a', DocumentReader.MostLetters + 5))), default); Assert.False(r.Whole); Assert.Equal(DocumentReader.MostLetters, r.Text.Length);
        Assert.Throws<InvalidDataException>(() => Read(Office("mal.docx", ("word/document.xml", """<!DOCTYPE x [<!ENTITY e SYSTEM "file:///etc/passwd">]><w:document xmlns:w="w"><w:p><w:t>&e;</w:t></w:p></w:document>"""))));
        Assert.Throws<InvalidDataException>(() => Read(Save("mal.pdf", [1, 2, 3]))); Assert.Throws<InvalidDataException>(() => Read(Save("mal.docx", [1, 2, 3])));
    }

    [Fact]
    public void FindsByNameThenKeepsItOpenForHalfAnHour()
    {
        Save("Contrato Fornecedor.txt", Encoding.UTF8.GetBytes("O prazo é 20 de janeiro.\nA senha do portal é azul123.")); var t = Tools();
        var r = Run(t, ("name", "contrato")); Assert.True(r.Ok); Assert.Equal("Contrato Fornecedor.txt", r.Reading!.Title); Assert.Contains("20 de janeiro", r.Reading.Text); Assert.DoesNotContain("azul123", r.Reading.Text); Assert.NotNull(r.Panel); Assert.Contains("baixa o cérebro", r.Speech);
        Assert.Same(r.Reading, Run(t).Reading);
        _clock.Now += TimeSpan.FromMinutes(31); var late = Run(t); Assert.False(late.Ok); Assert.Contains("Qual documento", late.Speech);
        Assert.Contains("Não achei", Run(t, ("name", "xilofone")).Speech);
        Save("foto do contrato novo.zip", [1]); Assert.Contains("não consigo ler", Run(t, ("name", "foto")).Speech);
        Save("vazio.txt", []); Assert.Contains("não achei nada escrito", Run(t, ("name", "vazio")).Speech);
    }

    [Fact]
    public async Task ReadsWhatWasCopiedOnlyWhenAsked()
    {
        var t = Tools(); Assert.Contains("Control C", Run(t, ("from", "copied")).Speech); _paper.Text = " texto do cliente "; Assert.Equal("texto do cliente", Run(t, ("from", "copied")).Reading!.Text);
        var copy = t.Create().Last(); Assert.Equal(Risk.Reversible, copy.Definition.Risk); Assert.Contains("Copiado", (await copy.ExecuteAsync(new("pt", new Dictionary<string, object>()), default)).WithLast!("oi").Speech); Assert.Equal("oi", _paper.Text);
    }

    [Theory]
    [InlineData("não, eu queria o volume no máximo", "o volume no máximo")] [InlineData("Não, era pra abrir o Spotify.", "abrir o Spotify")] [InlineData("não era isso, eu quero ver as notícias", "ver as notícias")]
    [InlineData("eu quis dizer abaixa o som", "abaixa o som")] [InlineData("errado, eu pedi para mostrar os discos", "mostrar os discos")] [InlineData("Não foi isso que eu pedi, era pra você limpar a tela", "limpar a tela")] [InlineData("no, i wanted to open spotify", "open spotify")] [InlineData("i meant the weather", "the weather")]
    [InlineData("não quero sair", null)] [InlineData("não era pra abrir o Chrome", null)] [InlineData("eu queria uma pizza", null)] [InlineData("não", null)] [InlineData("não, obrigado", null)] [InlineData("era uma vez um gato", null)] [InlineData("não, eu não quero nada", null)]
    public void HearsACorrection(string said, string? meant) => Assert.Equal(meant, Correction.In(said));

    [Theory]
    [InlineData("põe no talo", "volume no máximo", "volume.set", true)] [InlineData("põe no talo", "o outro", "volume.set", false)] [InlineData("fecha tudo aí", "fechar o Chrome", "windows.close", false)] [InlineData("fecha ele", "abrir o Chrome", "programs.open", false)] [InlineData("talo", "volume no máximo", "volume.set", false)]
    public void TeachesOnlyWhatStandsAlone(string said, string meant, string tool, bool teaches) => Assert.Equal(teaches, Correction.Teaches(said, meant, tool));

    [Fact]
    public void TheBrainIsToldWhatWasTaught()
    {
        using var db = new AuraDatabase(":memory:"); db.Learn("põe no talo", "volume no máximo"); db.Save("prefere ser chamado de Rafa", MemoryKind.Preference, null, DateTimeOffset.Now);
        Assert.Contains("volume no máximo", db.Brief("aura põe no talo aí")); Assert.DoesNotContain("volume", db.Brief("o que é um épico")); Assert.Contains("Rafa", db.Brief("o que é um épico"));
    }

    [Fact]
    public async Task SaysHowMuchSpaceSheTakes()
    {
        Save("programa.bin", new byte[3_000_000]); var data = Directory.CreateDirectory(Path.Combine(_folder, "dados")).FullName; File.WriteAllBytes(Path.Combine(data, "cerebro.bin"), new byte[7_000_000]);
        var tool = SpaceTools.Create([new("O programa", "The app", _folder) { Except = data }, new("Meu cérebro", "My brain", data)], () => 2_000_000); var r = await tool.ExecuteAsync(new("pt", new Dictionary<string, object>()), default);
        Assert.Equal("Eu ocupo 10 megabytes, e a maior parte é meu cérebro. Acabei de limpar 2 MB de sobras.", r.Speech);
    }

    [Fact]
    public void TheScreenCacheIsTrimmedOnlyWhenBig()
    {
        var cache = Directory.CreateDirectory(Path.Combine(_folder, "EBWebView", "Default", "Cache")).FullName; File.WriteAllBytes(Path.Combine(cache, "a"), new byte[5000]); File.WriteAllBytes(Path.Combine(_folder, "EBWebView", "Local State"), new byte[10]);
        Assert.Equal(0, SpaceTools.TrimBrowser(_folder)); Assert.Equal(5000, SpaceTools.TrimBrowser(_folder, 1000)); Assert.True(File.Exists(Path.Combine(_folder, "EBWebView", "Local State")));
    }

    [Theory]
    [InlineData("quanto espaço você ocupa", "aura.space")] [InlineData("quanto você ocupa de espaço", "aura.space")] [InlineData("quanto espaço em disco você usa", "aura.space")] [InlineData("quanto de espaço você gasta", "aura.space")] [InlineData("how much space do you use", "aura.space")]
    [InlineData("copia isso", "text.copy")] [InlineData("copia a sua última resposta", "text.copy")] [InlineData("copy that", "text.copy")] [InlineData("resume o que eu copiei", "document.read")] [InlineData("traduz o texto copiado para inglês", "document.read")] [InlineData("explica o texto que copiei", "document.read")]
    [InlineData("lê o que está escrito na tela", "document.read")] [InlineData("o que está escrito na minha tela", "document.read")] [InlineData("traduz o texto da janela para português", "document.read")] [InlineData("limpa a tela", null)] [InlineData("copia o contrato para a outra pasta", null)] [InlineData("resume o contrato", null)]
    public void ShortcutsTakeOnlyTheWholeRequest(string said, string? tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool is "aura.space" or "text.copy" or "document.read" ? new IntentRouter().Interpret(said, "pt")!.Tool : null);

    [Fact]
    public void ReadsRtf() => Assert.Equal("Olá, João — ação\nValor | R$ 10", Read(Save("a.rtf", Encoding.Latin1.GetBytes(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\*\generator Word;}{\info{\author X}}\f0 Ol\'e1, Jo\u227?o \u8212?\~a\'e7\'e3o\par Valor\cell R$ 10{\pict 0102ff}}"))));

    [Fact]
    public void ReadsASavedPageWithoutItsCode() => Assert.Equal("Prazo & custo\nDia 20 | R$ 5", Read(Save("a.html", Encoding.UTF8.GetBytes("<html><head><title>x</title></head><body><script>if (a<b) roubar()</script><p>Prazo &amp; <b>custo</b></p><!-- nada --><table><tr><td>Dia 20</td><td>R$ 5</td></tr></table></body></html>"))).Replace(" |\n", "\n").TrimEnd(' ', '|'));

    [Fact]
    public void ReadsAnEmailAndNamesWhatIsAttached()
    {
        var mail = "From: =?utf-8?Q?Jo=C3=A3o?= <joao@x.test>\r\nTo: time@x.test\r\nSubject: =?utf-8?B?UmV1bmnDo28=?=\r\n =?utf-8?Q?_de_amanh=C3=A3?=\r\nContent-Type: multipart/mixed;\r\n boundary=\"AA\"\r\n\r\n--AA\r\nContent-Type: multipart/alternative; boundary=BB\r\n\r\n--BB\r\nContent-Type: text/plain; charset=iso-8859-1\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\nFica para =E0s 15h, com o=\r\n cliente.\r\n--BB\r\nContent-Type: text/html\r\n\r\n<p>repetido</p>\r\n--BB--\r\n--AA\r\nContent-Type: application/pdf; name=\"proposta.pdf\"\r\nContent-Transfer-Encoding: base64\r\n\r\nQUJD\r\n--AA--\r\n";
        Assert.Equal("De: João <joao@x.test>\nPara: time@x.test\nAssunto: Reunião de amanhã\nFica para às 15h, com o cliente.\nAnexos: proposta.pdf", Read(Save("a.eml", Encoding.Latin1.GetBytes(mail))));
    }

    [Fact]
    public void ReadsABookInItsOwnOrder() => Assert.Equal("primeiro\nsegundo", Read(Office("a.epub", ("OEBPS/livro.opf", """<package><manifest><item href="b.xhtml" id="b"/><item id="a" href="a%20a.xhtml"/></manifest><spine><itemref idref="a"/><itemref idref="b"/></spine></package>"""), ("OEBPS/b.xhtml", "<p>segundo</p>"), ("OEBPS/a a.xhtml", "<p>primeiro</p>"))));

    [Fact]
    public void KnowsDatesAndSheetNames() => Assert.Equal("[Planilha Cronograma]\n20/01/2027 | 46042\n", Read(Office("a.xlsx", ("xl/workbook.xml", """<workbook xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Cronograma" r:id="r1"/></sheets></workbook>"""), ("xl/_rels/workbook.xml.rels", """<Relationships><Relationship Id="r1" Target="worksheets/sheet1.xml"/></Relationships>"""),
        ("xl/styles.xml", """<styleSheet><numFmts><numFmt numFmtId="164" formatCode="dd/mm/yy"/></numFmts><cellStyleXfs><xf numFmtId="14"/></cellStyleXfs><cellXfs><xf numFmtId="0"/><xf numFmtId="164"/></cellXfs></styleSheet>"""), ("xl/worksheets/sheet1.xml", """<worksheet><sheetData><row><c s="1"><v>46407</v></c><c s="0"><v>46042</v></c></row></sheetData></worksheet>"""))) + "\n");

    private sealed class Eyes : IPictureReader
    {
        public bool Ready { get; init; } = true; public string? Copied;
        public Task<string> ReadFileAsync(string path, CancellationToken c) => Task.FromResult("recibo de 80 reais"); public Task<(string Text, int Pages)> ReadPdfAsync(string path, int most, CancellationToken c) => Task.FromResult(("contrato escaneado com multa de 2 por cento", 40));
        public Task<string?> ReadCopiedAsync(CancellationToken c) => Task.FromResult(Copied); public string Rows = ""; public Task<(string Title, string Text, string Rows)?> ReadWindowAsync(CancellationToken c) => Task.FromResult<(string, string, string)?>(("Erro", "Falha 0x80070005\nsenha: azul123", Rows));
    }

    [Fact]
    public async Task AWalletOnTheScreenComesWithItsSums()
    {
        var eyes = new Eyes { Rows = "Carteira | Total R$ 6.300,00\nPETR4 | 100 | R$ 38,50 | R$ 3.850,00\nsenha: azul123\nMXRF11 | 250 | R$ 9,80 | R$ 2.450,00" }; var tool = new DocumentTools(new FileFinder([_folder], _clock).Find, _paper, _clock, eyes).Create().First();
        Task<ToolResult> Ask() => tool.ExecuteAsync(new("pt", new Dictionary<string, object> { ["from"] = "screen" }), default);
        var first = await Ask(); Assert.True(first.Private); Assert.True(first.Reading!.Solved); Assert.Contains("somam 6.300 reais. O maior é PETR4, com 61%", first.Speech); Assert.Contains("PETR4: 100 x 38,50 = 3.850,00 reais, 61,1%", first.Reading.Text); Assert.DoesNotContain("azul123", first.Reading.Text);
        // Rolou a página: um repetido e um novo.
        eyes.Rows = "MXRF11 | 250 | R$ 9,80 | R$ 2.450,00\nITUB4 | 80 | R$ 34,25 | R$ 2.740,00\nVALE3 | 10 | R$ 60,00 | R$ 700,00"; var second = await Ask();
        Assert.Contains("Vi 3 ativos, que somam 9.040 reais", second.Speech); Assert.Contains("1 ficaram fora", second.Speech); Assert.Contains("a leitura não fechou: VALE3", second.Reading!.Text); Assert.Equal(3, ((Aura.Core.Display.RowsBlock)second.Panel!.Blocks[0]).Items.Count);
    }

    [Fact]
    public async Task ReadsPicturesScansAndTheWindowOnlyWhenAsked()
    {
        Save("recibo.png", [1]); var b = new PdfDocumentBuilder(); b.AddPage(100, 100); Save("escaneado.pdf", b.Build()); var eyes = new Eyes();
        async Task<ToolResult> Ask(IPictureReader? by, params (string, object)[] given) => await new DocumentTools(new FileFinder([_folder], _clock).Find, _paper, _clock, by).Create().First().ExecuteAsync(new("pt", given.ToDictionary(g => g.Item1, g => g.Item2)), default);
        Assert.Contains("80 reais", (await Ask(eyes, ("name", "recibo"))).Reading!.Text); var scan = (await Ask(eyes, ("name", "escaneado"))).Reading!; Assert.Contains("multa", scan.Text); Assert.False(scan.Whole);
        var window = (await Ask(eyes, ("from", "screen"))).Reading!; Assert.Equal("janela Erro", window.Title); Assert.Contains("0x80070005", window.Text); Assert.DoesNotContain("azul123", window.Text);
        eyes.Copied = "texto do print"; Assert.Equal("texto do print", (await Ask(eyes, ("from", "copied"))).Reading!.Text);
        Assert.Contains("leitor de imagens", (await Ask(new Eyes { Ready = false }, ("name", "recibo"))).Speech); Assert.Contains("leitor de imagens", (await Ask(null, ("from", "screen"))).Speech); Assert.False((await Ask(null, ("name", "escaneado"))).Ok);
    }
}
