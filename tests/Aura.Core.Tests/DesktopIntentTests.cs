using Aura.Core.Desktop;
using Aura.Core.Intents;

namespace Aura.Core.Tests;

public class DesktopIntentTests
{
    /// <summary>Resultado legível: "volume.set percent=40".</summary>
    private static string? Read(string said) => new IntentRouter().Interpret(said, "pt") is { } c
        ? string.Join(' ', [c.Tool, .. c.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value}")]) : null;

    [Theory]
    // Som
    [InlineData("Aura, aumenta o volume", "volume.change by=10")]
    [InlineData("abaixa um pouco o som", "volume.change by=-5")]
    [InlineData("baixa a música", "volume.change by=-10")]
    [InlineData("mais alto", "volume.change by=10")]
    [InlineData("um pouco mais baixo", "volume.change by=-5")]
    [InlineData("aumenta bastante", "volume.change by=25")]
    [InlineData("aumenta o volume em vinte", "volume.change by=20")]
    [InlineData("volume em quarenta por cento", "volume.set percent=40")]
    [InlineData("Coloca o volume em 35%.", "volume.set percent=35")]
    [InlineData("abaixa o volume para trinta e cinco", "volume.set percent=35")]
    [InlineData("volume no máximo", "volume.set percent=100")]
    [InlineData("volume pela metade", "volume.set percent=50")]
    [InlineData("qual o volume?", "volume.read")]
    [InlineData("tira o som", "volume.mute on=True")]
    [InlineData("coloca no mudo", "volume.mute on=True")]
    [InlineData("volta o som", "volume.mute on=False")]
    [InlineData("turn it up", "volume.change by=10")]
    [InlineData("set the volume to forty five", "volume.set percent=45")]
    [InlineData("mute", "volume.mute on=True")]
    // Voz dela
    [InlineData("usa a voz dois", "voice.choose item=2")]
    [InlineData("troca para a voz 3", "voice.choose item=3")]
    [InlineData("volta para a voz original", "voice.choose item=0")]
    [InlineData("troca de voz", "voice.choose")]
    [InlineData("usa a voz William", "voice.choose item=4")]
    [InlineData("volta para a voz do William", "voice.choose item=4")]
    [InlineData("use voice one", "voice.choose item=1")]
    // Mídia
    [InlineData("pausa a música", "media.pause")]
    [InlineData("para o vídeo", "media.pause")]
    [InlineData("Pausa.", "media.pause")]
    [InlineData("continua", "media.play")]
    [InlineData("toca a música", "media.play")]
    [InlineData("volta a música", "media.play")]
    [InlineData("próxima música", "media.next")]
    [InlineData("pula essa", "media.next")]
    [InlineData("música anterior", "media.previous")]
    [InlineData("volta uma música", "media.previous")]
    [InlineData("que música é essa?", "media.now")]
    [InlineData("o que está tocando", "media.now")]
    [InlineData("next song", "media.next")]
    [InlineData("pause the music", "media.pause")]
    // Janelas
    [InlineData("minimiza o Chrome", "windows.minimize name=chrome")]
    [InlineData("minimiza essa janela", "windows.minimize")]
    [InlineData("coloca o Spotify em tela cheia", "windows.maximize name=spotify")]
    [InlineData("fecha o bloco de notas", "windows.close name=bloco de notas")]
    [InlineData("fecha essa janela", "windows.close")] [InlineData("some com o navegador", "windows.close name=navegador")] [InlineData("some com essa janela", "windows.close")]
    [InlineData("volta para o Word", "windows.focus name=word")]
    [InlineData("mostra a área de trabalho", "windows.desktop")]
    [InlineData("minimiza tudo", "windows.desktop")]
    [InlineData("quais janelas estão abertas?", "windows.list")]
    [InlineData("switch to Firefox", "windows.focus name=firefox")]
    [InlineData("close Notepad", "windows.close name=notepad")]
    [InlineData("fecha a Aura", "ui.mode mode=hidden")]
    [InlineData("minimiza", "ui.mode mode=compact")]
    [InlineData("tela cheia", "ui.mode mode=full")]
    // Programas, com os erros comuns do reconhecedor no verbo
    [InlineData("Abre o Spotify", "programs.open name=spotify")]
    [InlineData("Abriu o Google Chrome.", "programs.open name=google chrome")]
    [InlineData("Abril Word", "programs.open name=word")]
    [InlineData("Abre os Potiffi", "programs.open glued=True name=potiffi")]
    [InlineData("abre a calculadora por favor", "programs.open name=calculadora")]
    [InlineData("abre o jogo Valorant", "programs.open name=valorant")]
    [InlineData("open Visual Studio Code", "programs.open name=visual studio code")]
    [InlineData("instala o VLC", "programs.install name=vlc")]
    [InlineData("instala o programa 7-Zip pra mim", "programs.install name=7 zip")]
    [InlineData("baixa o programa OBS Studio", "programs.install name=obs studio")]
    [InlineData("install Firefox please", "programs.install name=firefox")]
    // Configurações e pastas
    [InlineData("abre as configurações", "settings.open page=home")]
    [InlineData("abre as configurações de som", "settings.open page=sound")]
    [InlineData("mostra as configurações do bluetooth", "settings.open page=bluetooth")]
    [InlineData("open sound settings", "settings.open page=sound")]
    [InlineData("abre a pasta downloads", "folders.open name=downloads")]
    [InlineData("abre os documentos", "folders.open name=documentos")]
    [InlineData("abre a pasta de contratos", "folders.open name=contratos")]
    // Arquivos
    [InlineData("procura o arquivo orçamento", "files.find name=orcamento")]
    [InlineData("cadê a planilha de gastos?", "files.find kind=sheet name=gastos")]
    [InlineData("acha meu currículo", "files.find name=curriculo")]
    [InlineData("procura as fotos de ontem", "files.find kind=image when=yesterday")]
    [InlineData("mostra meus últimos documentos", "files.find kind=document when=recent")]
    [InlineData("onde está o contrato de aluguel", "files.find name=contrato de aluguel")]
    [InlineData("procura um PDF chamado manual da placa", "files.find kind=pdf name=manual da placa")]
    [InlineData("abre a planilha de gastos", "files.find kind=sheet name=gastos open=True")]
    [InlineData("find my latest photos", "files.find kind=image when=recent")]
    [InlineData("search for the budget spreadsheet", "files.find kind=sheet name=budget")]
    [InlineData("abre o primeiro", "list.open item=1")]
    [InlineData("abre o segundo arquivo", "list.open item=2")]
    [InlineData("abre ele", "list.open")]
    [InlineData("open the third one", "list.open item=3")]
    [InlineData("mostra o segundo na pasta", "list.reveal item=2")]
    public void Understands(string said, string expected) => Assert.Equal(expected, Read(said));

    [Theory]
    // O que já funcionava continua igual
    [InlineData("fecha os processos", "ui.remove panel=processes")]
    [InlineData("fecha tudo", "ui.clear")]
    [InlineData("para", "session.end")]
    [InlineData("cancela", "session.end")]
    [InlineData("encerra a conversa", "session.end")]
    [InlineData("mostra a temperatura", "system.temperature")]
    [InlineData("quais processos usam mais memória?", "system.processes sort=memory")]
    [InlineData("onde está o erro do Windows", "system.incidents")]
    [InlineData("mostra os discos", "system.disks")]
    [InlineData("mostra as horas", null)]
    public void DoesNotStealOlderRequests(string said, string? expected) => Assert.Equal(expected, Read(said));

    [Theory]
    
    [InlineData("não abre o Chrome")]
    [InlineData("apaga o arquivo de ontem")]
    [InlineData("acho que vai chover")]
    [InlineData("acha que ele vem hoje?")]
    [InlineData("encontrei meu primo ontem")]
    [InlineData("procura um restaurante na internet")]
    [InlineData("abre a porta")]
    [InlineData("passa o sal")]
    [InlineData("ele abriu a loja cedo")]
    [InlineData("o som da rua está alto")]
    [InlineData("vai para casa agora que está tarde e escuro lá fora")]
    public void EverydayTalkIsNotARequest(string said)
    {
        var read = Read(said);
        Assert.True(read is null || read.StartsWith("windows.focus", StringComparison.Ordinal), read);        // focar numa janela que não existe não faz nada
    }

    [Theory]
    [InlineData("quarenta e cinco", 45)] [InlineData("40", 40)] [InlineData("cem por cento", 100)] [InlineData("um pouco", null)] [InlineData("vinte", 20)] [InlineData("thirty two", 32)] [InlineData("300", null)] [InlineData("nada", null)]
    public void ReadsSpokenNumbers(string text, int? expected) => Assert.Equal(expected, SpokenNumber.In(text));

    [Fact]
    public void EveryPageComesFromTheClosedList()
    {
        Assert.Equal("network-wifi", SettingsPages.Find("wi fi")); Assert.Equal(SettingsPages.Home, SettingsPages.Find("rm rf"));
        Assert.All(SettingsPages.All, p => Assert.Matches("^[a-z-]+$", p));
    }
}
