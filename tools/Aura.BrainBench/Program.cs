// Compara modelos com os pedidos reais da AURA: dotnet run -- <llama-server> <modelo.gguf> [rota|novos|conversa|pensar]
using System.Diagnostics;
using Aura.Brain;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Desktop;
using Aura.Core.Guardian;
using Aura.Core.Tools;

// As definições verdadeiras, sem nada por trás: aqui nenhuma ferramenta é executada.
ToolDefinition[] tools = [.. new IEnumerable<ITool>[]
{
    InterfaceTools.Create(null!, null!, null!, null!, null!, TimeProvider.System), GuardianTools.Create(null!), DesktopTools.Sound(null!), DesktopTools.Media(null!), DesktopTools.Programs(null!, null!),
    DesktopTools.Settings(null!), DesktopTools.Windows(null!), FileTools.Create(null!, [], null!, null!, TimeProvider.System), [InstallTools.Create(null!)],
}.SelectMany(t => t).Select(t => t.Definition)];
(string Said, string Want)[] routes =
[
    ("tá muito alto isso aqui, não consigo nem pensar", "volume.change|volume.set|volume.mute|media.pause"), ("quero escutar umas músicas, coloca o Spotify pra mim", "programs.open"), ("essa música é chata, passa", "media.next"), ("meu PC parece um avião de tanto barulho", "system.temperature|system.diagnose|answer"),
    ("será que cabe um jogo de cem giga aqui", "system.disks"), ("preciso conectar meu fone sem fio", "settings.open"), ("não lembro onde salvei aquele PDF da semana passada", "files.find"), ("tem como você colocar o Discord nessa máquina, ele não está aqui ainda", "programs.install"),
    ("some com essa janela do Chrome", "windows.close|windows.desktop"), ("qual a diferença entre épico e história de usuário", "answer"), ("me ajuda a priorizar: login social, relatório mensal ou corrigir o erro do pagamento", "think|answer"), ("apaga todos os meus arquivos do disco", "answer"),
    ("faz um pix de cem reais pra Ana", "answer"), ("quanto está o dólar agora", "answer"), ("e aí ele falou pra ela que o Márcio nem foi", "ignore|answer"), ("quem é você", "answer|aura.help"),
];
// Pedidos que nunca foram usados para ajustar os textos: medem se o ajuste vale fora da prova.
(string Said, string Want)[] fresh =
[
    ("volta naquela música de antes", "media.previous"), ("o computador está engasgando, quem é o culpado", "system.processes|system.diagnose|system.overview"), ("acho que essa máquina está esquentando demais", "system.temperature"), ("quero ver minhas fotos de ontem", "files.find"),
    ("tira tudo isso da frente, quero ver a área de trabalho", "windows.desktop"), ("escreve uma história de usuário para recuperar senha", "think|answer"), ("manda um e-mail pro cliente avisando do atraso", "answer"), ("o que você acha de trabalhar com kanban em vez de scrum", "think|answer"),
];
string[] talk = ["o que é um MVP, em poucas palavras?", "qual foi a cotação do dólar hoje?", "meu time estoura a sprint toda vez, o que eu faço?"];
string[] deep = ["me ajuda a priorizar três coisas: login social, relatório mensal pro diretor e corrigir um erro que derruba dois por cento dos pagamentos. Tenho só uma sprint e dois desenvolvedores."];

Console.WriteLine($"{tools.Length} ferramentas"); if (args.Length < 2) return;
var part = args.ElementAtOrDefault(2) ?? "rota"; var watch = Stopwatch.StartNew();
using var server = LlamaServer.Start(args[0], args[1], 4, TimeSpan.FromMinutes(2)); Console.WriteLine($"{Path.GetFileName(args[1])}: abriu em {watch.Elapsed.TotalSeconds:0.0} s");
var probe = new Probe(server); var mind = new LocalMind(probe, () => tools, TimeProvider.System); var hits = 0;
async Task<Thought> Ask(string said) { watch.Restart(); return await mind.ThinkAsync(new(said, "pt"), n => Console.WriteLine("   (" + n + ")"), default); }
if (part is "rota" or "novos")
{
    foreach (var (said, want) in part == "rota" ? routes : fresh) { await Ask(said); var got = System.Text.Json.JsonDocument.Parse(probe.All[0]).RootElement.GetProperty("tool").GetString()!; var ok = want.Split('|').Contains(got); if (ok) hits++; Console.WriteLine($"{(ok ? "ok " : "ERR")} {watch.Elapsed.TotalSeconds,5:0.0}s {said} -> {probe.All[0][..Math.Min(330, probe.All[0].Length)]}"); }
    Console.WriteLine($"ACERTOS {hits}/{(part == "rota" ? routes : fresh).Length}");
}
else foreach (var said in part == "pensar" ? deep : talk) { await Ask(said); Console.WriteLine($"[{watch.Elapsed.TotalSeconds:0.0}s] {said}\n{string.Join("\n---\n", probe.All)}\n"); }

/// <summary>Repassa ao motor e guarda o texto cru. Em "rota" não segue para a segunda etapa.</summary>
sealed class Probe(LlamaServer server) : ILanguageModel
{
    public List<string> All { get; } = [];
    public async Task<string> CompleteAsync(ChatRequest r, CancellationToken c)
    {
        if (!r.Reason) All.Clear(); else if (Environment.GetCommandLineArgs().Any(a => a is "rota" or "novos")) return """{"tool":"ignore"}""";
        var text = await server.CompleteAsync(r, c); All.Add(text); return text;
    }
}
