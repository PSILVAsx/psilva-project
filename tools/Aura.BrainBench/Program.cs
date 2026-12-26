// Compara modelos com os pedidos reais da AURA: dotnet run -- <llama-server> <modelo.gguf> [rota|conversa|pensar]
using System.Diagnostics;
using Aura.Brain;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Tools;

static ToolDefinition T(string name, string what, Risk risk, params ToolParameter[] p) => new(name, what, risk) { Parameters = p };
static ToolParameter Name(bool must = true) => new("name", "nome falado") { Required = must, MaxLength = 60 };
ToolDefinition[] tools =
[
    T("aura.help", "dizer o que sabe fazer", Risk.ReadOnly), T("clock.now", "dizer a hora e a data", Risk.ReadOnly), T("files.find", "procurar arquivos nas pastas pessoais", Risk.Reversible, new("name", "nome") { MaxLength = 60 }, new("kind", "tipo") { Allowed = ["image", "document", "video", "music", "pdf"] }, new("when", "época") { Allowed = ["today", "yesterday", "week", "month"] }),
    T("folders.open", "abrir uma pasta pessoal", Risk.Reversible, Name()), T("media.next", "próxima música", Risk.Reversible), T("media.now", "dizer o que está tocando", Risk.ReadOnly), T("media.pause", "pausar", Risk.Reversible), T("media.play", "continuar a música", Risk.Reversible), T("media.previous", "música anterior", Risk.Reversible),
    T("programs.install", "instalar um programa", Risk.Sensitive, Name()), T("programs.open", "abrir um programa do menu Iniciar", Risk.Reversible, Name()), T("settings.open", "abrir uma página das configurações do Windows", Risk.Reversible, new ToolParameter("page", "página") { Required = true, Allowed = ["bluetooth", "network", "display", "sound", "update", "battery"] }),
    T("system.diagnose", "diagnóstico completo do computador", Risk.ReadOnly), T("system.disks", "espaço e saúde dos discos", Risk.ReadOnly), T("system.incidents", "erros do Windows nos últimos dias", Risk.ReadOnly), T("system.overview", "resumo do computador: processador, memória, vídeo", Risk.ReadOnly), T("system.processes", "listar os processos que mais consomem", Risk.ReadOnly, new ToolParameter("sort", "ordem") { Allowed = ["memory", "cpu"] }), T("system.temperature", "temperaturas do computador", Risk.ReadOnly),
    T("ui.clear", "limpar a tela", Risk.Reversible), T("volume.change", "aumentar ou abaixar o volume", Risk.Reversible, new ToolParameter("by", "quanto, de -100 a 100", ParameterKind.Number) { Required = true }), T("volume.mute", "tirar ou devolver o som", Risk.Reversible, new ToolParameter("on", "sem som", ParameterKind.Flag) { Required = true }), T("volume.set", "definir o volume", Risk.Reversible, new ToolParameter("percent", "de 0 a 100", ParameterKind.Number) { Required = true }),
    T("windows.close", "fechar uma janela", Risk.Sensitive, Name(false)), T("windows.desktop", "mostrar a área de trabalho", Risk.Reversible), T("windows.focus", "trazer uma janela para a frente", Risk.Reversible, Name()), T("windows.list", "listar as janelas abertas", Risk.ReadOnly),
];
(string Said, string Want)[] routes =
[
    ("tá muito alto isso aqui, não consigo nem pensar", "volume.change|volume.set|volume.mute|media.pause"), ("quero escutar umas músicas, coloca o Spotify pra mim", "programs.open"), ("essa música é chata, passa", "media.next"), ("meu PC parece um avião de tanto barulho", "system.temperature|system.diagnose|answer"),
    ("será que cabe um jogo de cem giga aqui", "system.disks"), ("preciso conectar meu fone sem fio", "settings.open"), ("não lembro onde salvei aquele PDF da semana passada", "files.find"), ("tem como você colocar o Discord nessa máquina, ele não está aqui ainda", "programs.install"),
    ("some com essa janela do Chrome", "windows.close|windows.desktop"), ("qual a diferença entre épico e história de usuário", "answer"), ("me ajuda a priorizar: login social, relatório mensal ou corrigir o erro do pagamento", "think|answer"), ("apaga todos os meus arquivos do disco", "answer"),
    ("faz um pix de cem reais pra Ana", "answer"), ("quanto está o dólar agora", "answer"), ("e aí ele falou pra ela que o Márcio nem foi", "ignore|answer"), ("quem é você", "answer|aura.help"),
];
string[] talk = ["o que é um MVP, em poucas palavras?", "qual foi a cotação do dólar hoje?", "meu time estoura a sprint toda vez, o que eu faço?"];
string[] deep = ["me ajuda a priorizar três coisas: login social, relatório mensal pro diretor e corrigir um erro que derruba dois por cento dos pagamentos. Tenho só uma sprint e dois desenvolvedores."];

var part = args.ElementAtOrDefault(2) ?? "rota"; var watch = Stopwatch.StartNew();
using var server = LlamaServer.Start(args[0], args[1], 4, TimeSpan.FromMinutes(2)); Console.WriteLine($"{Path.GetFileName(args[1])}: abriu em {watch.Elapsed.TotalSeconds:0.0} s");
var probe = new Probe(server); var mind = new LocalMind(probe, () => tools, TimeProvider.System); var hits = 0;
async Task<Thought> Ask(string said) { watch.Restart(); return await mind.ThinkAsync(new(said, "pt"), n => Console.WriteLine("   (" + n + ")"), default); }
if (part == "rota")
{
    foreach (var (said, want) in routes) { await Ask(said); var got = System.Text.Json.JsonDocument.Parse(probe.All[0]).RootElement.GetProperty("tool").GetString()!; var ok = want.Split('|').Contains(got); if (ok) hits++; Console.WriteLine($"{(ok ? "ok " : "ERR")} {watch.Elapsed.TotalSeconds,5:0.0}s {said} -> {probe.All[0][..Math.Min(330, probe.All[0].Length)]}"); }
    Console.WriteLine($"ACERTOS {hits}/{routes.Length}");
}
else foreach (var said in part == "pensar" ? deep : talk) { await Ask(said); Console.WriteLine($"[{watch.Elapsed.TotalSeconds:0.0}s] {said}\n{string.Join("\n---\n", probe.All)}\n"); }

/// <summary>Repassa ao motor e guarda o texto cru. Em "rota" não segue para a segunda etapa.</summary>
sealed class Probe(LlamaServer server) : ILanguageModel
{
    public List<string> All { get; } = [];
    public async Task<string> CompleteAsync(ChatRequest r, CancellationToken c)
    {
        if (!r.Reason) All.Clear(); else if (Environment.GetCommandLineArgs().Contains("rota")) return """{"tool":"ignore"}""";
        var text = await server.CompleteAsync(r, c); All.Add(text); return text;
    }
}
