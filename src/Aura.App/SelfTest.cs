using Aura.Core.Storage;
using Aura.Core.Reminders;
using Aura.Core.Diagrams;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Aura.Brain;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Tools;
using Aura.Core.World;
using Aura.Voice;

namespace Aura.App;

/// <summary>
/// `Aura.exe --selftest pasta [--modelos] [--controle] [--instalar]`: prova cada peça neste computador e grava um relatório.
/// Usado na verificação automática em Windows e útil para diagnosticar um PC específico.
/// </summary>
internal static class SelfTest
{
    private static readonly StringBuilder Report = new();
    private static int _failures; private static string _folder = "";

    public static int Run(string[] args)
    {
        var folder = Path.GetFullPath(args.SkipWhile(a => a != "--selftest").Skip(1).FirstOrDefault(a => !a.StartsWith('-')) ?? "."); Directory.CreateDirectory(folder); _folder = folder;
        ApplicationConfiguration.Initialize();
        Say("Windows", WindowsVersion.Describe());
        Step("Memória inicial", () => Megabytes());
        Step("Detector do nome", () =>
        {
            using var detector = new WakeWordDetector(Composition.Listening, Path.Combine(Composition.Listening, "aura.nome"));
            var noise = new Random(1); var frame = new float[AudioFormat.Frame]; var watch = Stopwatch.StartNew(); var hits = 0;
            for (var i = 0; i < 250; i++) { for (var j = 0; j < frame.Length; j++) frame[j] = (float)(noise.NextDouble() - .5) * .2f; if (detector.Process(frame) != WakeSignal.None) hits++; }
            if (hits > 0) throw new InvalidOperationException($"disparou {hits} vezes com ruído");
            return $"20 s de ruído em {watch.ElapsedMilliseconds} ms, sem disparo; {Megabytes()}";
        });
        using (var probe = new WindowsProbe())
        {
            foreach (var tool in GuardianTools.Create(probe))
                Step(tool.Definition.Name, () => { var w = Stopwatch.StartNew(); var r = tool.ExecuteAsync(new ToolContext("pt", new Dictionary<string, object>()), default).GetAwaiter().GetResult(); return $"[{w.ElapsedMilliseconds} ms] {r.Speech}"; }, required: tool.Definition.Name != "system.temperature");
        }
        if (args.Contains("--modelos"))
        {
            Composition.Models.RemoveReplaced();
            foreach (var pack in Composition.Packs) Step("Pacote " + pack.Id, () => { Composition.Models.InstallAsync(pack, null, default).GetAwaiter().GetResult(); return "instalado"; });
            Say("Disco usado pelos modelos", $"{Composition.Models.InstalledBytes / 1_000_000} MB");
            // O caso comum com a voz da internet: só a escuta em português aberta.
            Step("Só a escuta em português", () => { using var ears = new Recognizers(Composition.Models, TimeSpan.FromMinutes(1), 4); ears.TranscribeAsync(new float[16000], "pt", default).GetAwaiter().GetResult(); return Megabytes(); });
            Step("Falar e ouvir", () =>
            {
                using var recognizers = new Recognizers(Composition.Models, TimeSpan.FromMinutes(1), 4); using var speaker = new Recorder(); using var mouth = new Mouth(speaker, Composition.Models, Composition.Sounds, _ => { }, TimeSpan.FromMinutes(1), 4);
                var lines = new List<string>();
                foreach (var (text, language) in new[] { ("Quais processos estão consumindo mais memória?", "pt"), ("What is the temperature of my computer?", "en") })
                {
                    var w = Stopwatch.StartNew(); mouth.SpeakAsync(text, language, _ => { }, default).GetAwaiter().GetResult(); var speak = w.ElapsedMilliseconds;
                    w.Restart(); var heard = recognizers.TranscribeAsync(speaker.Resampled(), language, default).GetAwaiter().GetResult();
                    lines.Add($"\"{heard}\" (falar {speak} ms, ouvir {w.ElapsedMilliseconds} ms)");
                }
                return string.Join("; ", lines) + "; " + Megabytes();
            });
            Step("Vozes", () =>
            {
                using var recognizers = new Recognizers(Composition.Models, TimeSpan.FromMinutes(1), 4, () => PopularPrograms.Names); using var speaker = new Recorder(); using var mouth = new Mouth(speaker, Composition.Models, Composition.Sounds, _ => { }, TimeSpan.FromMinutes(1), 4);
                return string.Join("; ", VoiceStyle.All.Select((v, i) =>
                {
                    mouth.Style = i; mouth.SpeakAsync("Abrindo o Excel. Volume em 40%.", "pt", _ => { }, default).GetAwaiter().GetResult();
                    var heard = recognizers.TranscribeAsync(speaker.Resampled(), "pt", default).GetAwaiter().GetResult();
                    return heard.Contains("quarenta", StringComparison.OrdinalIgnoreCase) ? $"{i} {v.Portuguese}: \"{heard}\"" : throw new InvalidOperationException($"voz {i} saiu \"{heard}\"");
                }));
            });
        }
        if (args.Contains("--mundo"))
        {
            using var web = new WebReader(new HttpClientHandler { AllowAutoRedirect = false }, TimeProvider.System); var home = new Nowhere(); var maps = new Maps();
            ITool[] world = [.. new WorldTools(new(web), maps, home, new(TimeProvider.System), TimeProvider.System).Create(), .. KnowledgeTools.Create(web, TimeProvider.System)];
            // Serviço de terceiros fora do ar não reprova a AURA; por isso só avisa.
            foreach (var (tool, given) in new (string, Dictionary<string, object>)[] { ("map.home", new() { ["place"] = "Praça da Sé, São Paulo" }), ("map.show", new() { ["place"] = "Cristo Redentor, Rio de Janeiro" }), ("map.near", new() { ["what"] = "farmácia", ["place"] = "casa" }), ("map.route", new() { ["to"] = "o primeiro" }), ("map.route", new() { ["to"] = "Campinas", ["from"] = "casa" }), ("weather.now", new() { ["place"] = "Recife" }), ("map.quakes", []), ("web.lookup", new() { ["query"] = "Marie Curie" }) })
                Step("Mundo, " + tool, () => { var w = Stopwatch.StartNew(); var r = world.First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", given), default).GetAwaiter().GetResult(); return r.Ok ? $"[{w.ElapsedMilliseconds} ms] {r.Speech}" : throw new InvalidOperationException(r.Speech); }, required: false);
            // Cada fonte sozinha: se um site mudar de endereço, aparece aqui.
            foreach (var (host, path) in new[] { (Sites.G1, "/rss/g1/"), (Sites.G1, "/rss/g1/economia/"), (Sites.G1, "/rss/g1/politica/"), (Sites.G1, "/rss/g1/mundo/"), (Sites.G1, "/rss/g1/tecnologia/"), (Sites.G1, "/rss/g1/ciencia/"), (Sites.G1, "/rss/g1/saude/"), (Sites.Agencia, "/rss/ultimasnoticias/feed.xml"), (Sites.Agencia, "/rss/economia/feed.xml"), (Sites.Agencia, "/rss/politica/feed.xml"), (Sites.Agencia, "/rss/internacional/feed.xml"), (Sites.Agencia, "/rss/saude/feed.xml"), (Sites.Bbc, "/portuguese/rss.xml"), (Sites.Bbc, "/news/rss.xml"), (Sites.Search, "/rss?hl=pt-BR&gl=BR&ceid=BR:pt-419"), (Sites.Search, "/rss/search?q=tecnologia%20when%3A1d&hl=pt-BR&gl=BR&ceid=BR:pt-419") })
                Step($"Fonte {host}{path.Split('?')[0]}", () => { var all = Rss.Read(web.ReadAsync(host, path, default).GetAwaiter().GetResult(), host); return all.Count > 0 ? $"{all.Count} notícias, {all.Count(s => s.Link is not null)} com endereço, {all.Count(s => s.Text.Length > 0)} com texto, a mais nova {all.Max(s => s.At):dd/MM HH:mm}: {all[0].Title}" : throw new InvalidDataException("vazia"); }, required: false);
            var news = new NewsTools(web, new Explorer(), new(TimeProvider.System), TimeProvider.System).Create().ToArray();
            foreach (var (tool, given) in new (string, Dictionary<string, object>)[] { ("news.today", []), ("news.more", new() { ["which"] = "segunda" }), ("news.today", new() { ["topic"] = "economia" }), ("news.today", new() { ["topic"] = "inteligência artificial" }) })
                Step($"Notícias, {tool} {string.Join(" ", given.Values)}", () => { var w = Stopwatch.StartNew(); var r = news.First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", given), default).GetAwaiter().GetResult(); return r.Ok ? $"[{w.ElapsedMilliseconds} ms] {r.Speech}" : throw new InvalidOperationException(r.Speech); }, required: false);
            var jobs = new Aura.Core.Career.JobTools(web, new Explorer(), new(TimeProvider.System), TimeProvider.System).Create().ToArray();
            foreach (var (tool, given) in new (string, Dictionary<string, object>)[] { ("jobs.search", new() { ["role"] = "project manager", ["province"] = "ON" }), ("jobs.more", new() { ["which"] = "primeira" }), ("jobs.search", new() { ["role"] = "product owner", ["also"] = "product manager" }) })
                Step($"Vagas, {tool} {string.Join(" ", given.Values)}", () => { var w = Stopwatch.StartNew(); var r = jobs.First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", given), default).GetAwaiter().GetResult(); return r.Ok ? $"[{w.ElapsedMilliseconds} ms] {r.Speech}" : throw new InvalidOperationException(r.Speech); }, required: false);
            Maps.Seen = maps.Sent; WorkTest.Run(Step);
        }
        if (args.Contains("--controle")) new ControlTest(Step, args.Contains("--instalar")).Run();
        if (args.Contains("--cerebro"))
        {
            Step("Baixar o cérebro", () => { var w = Stopwatch.StartNew(); Composition.BrainFiles.InstallAsync(default).GetAwaiter().GetResult(); return $"{Composition.BrainFiles.Bytes / 1e9:0.0} GB conferidos em {w.Elapsed.TotalSeconds:0} s"; });
            Step("Pensar", () =>
            {
                ToolDefinition[] known = [new("volume.set", "definir o volume", Risk.Reversible) { Parameters = [new("percent", "de 0 a 100", ParameterKind.Number) { Required = true, Min = 0, Max = 100 }] }];
                using var brain = new LocalBrain(Composition.BrainFiles, () => known, TimeProvider.System, TimeSpan.FromMinutes(5), Environment.ProcessorCount, Aura.Brain.Graphics.Automatic, t => Say("Registro", t), ChildProcesses.Adopt, screen: WindowsScreen.Now);
                var w = Stopwatch.StartNew(); var use = brain.ThinkAsync(new("deixa o som pela metade", "pt"), _ => { }, default).GetAwaiter().GetResult(); var first = w.Elapsed.TotalSeconds;
                if (use.Call?.Tool != "volume.set") throw new InvalidOperationException("não escolheu o volume: " + use.Answer?.Speech);
                w.Restart(); var talk = brain.ThinkAsync(new("o que é uma sprint?", "pt"), _ => { }, default).GetAwaiter().GetResult();
                var begun = w.Elapsed.TotalSeconds; var said = talk.Answer?.Speech;
                if (talk.Answer?.Flow is { } flow) while (flow.NextAsync(default).GetAwaiter().GetResult() is { } part) said += (said!.Length > 0 ? " " : "") + part;
                if (said is not { Length: > 20 }) throw new InvalidOperationException("não respondeu");
                foreach (var mode in new[] { "fast", "auto" })
                    Say("Trocar de modo", ((DelegateTool)brain.Tools().Single(t => t.Definition.Name == "brain.mode")).ExecuteAsync(new("pt", new Dictionary<string, object> { ["mode"] = mode }), default).GetAwaiter().GetResult() is { Ok: true } r ? r.Speech : throw new InvalidOperationException("não trocou de modo"));
                return $"volume {use.Call.Arguments["percent"]} em {first:0} s; começou a responder em {begun:0} s e terminou em {w.Elapsed.TotalSeconds:0} s: \"{said}\"";
            });
            Step("Cérebro fora da memória", () => { var left = Process.GetProcessesByName("llama-server").Length; return left == 0 ? "nenhum processo sobrou" : throw new InvalidOperationException($"{left} processo(s) sobraram"); });
        }
        if (args.Contains("--modelos") || args.Contains("--cerebro"))
            Step("Medição", () =>
            {
                if (!Composition.Models.IsInstalled(ModelStore.HearPortuguese)) Composition.Models.InstallAsync(ModelStore.HearPortuguese, null, default).GetAwaiter().GetResult();
                using var aura = new Composition(new Settings(), new Maps(), new Silent()); var report = Task.Run(() => new Exam(aura, _ => { }).RunAsync(listen: false, default)).GetAwaiter().GetResult();
                if (report.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("o relatório leva o nome da pessoa");
                if (args.Contains("--cerebro") && !report.Contains("volume.set", StringComparison.Ordinal)) throw new InvalidDataException(report);
                return report;
            });
        Step("Microfone", () => { using var m = new WasapiMicrophone(); using var limit = new CancellationTokenSource(4000); return $"bloco de {m.ReadAsync(limit.Token).AsTask().GetAwaiter().GetResult().Length} amostras"; }, required: false);
        // Por último: abrir uma janela muda como as esperas funcionam nesta linha de execução e travaria os testes acima.
        Step("Lembrete", () =>
        {
            // O caminho inteiro, com o relógio de verdade: marcar pela frase, esperar e tocar.
            var file = Path.Combine(Path.GetTempPath(), $"aura-lembrete-{Guid.NewGuid():N}.db"); var toast = "";
            try
            {
                using var store = new AuraDatabase(file); var book = new ReminderBook(store, TimeProvider.System, (_, t) => toast = t); using var limit = new CancellationTokenSource(20_000);
                var said = "me lembra de ligar para o João amanhã às nove"; var set = new ReminderTools(book, () => true, TimeProvider.System).Create().First(t => t.Definition.Name == "reminder.add").ExecuteAsync(new ToolContext("pt", new Dictionary<string, object>()) { Said = said }, default).GetAwaiter().GetResult();
                if (set.Speech != "Marcado amanhã às nove da manhã: ligar para o João.") throw new InvalidDataException(set.Speech);
                var at = DateTime.Now.AddSeconds(2); book.Change(book.All[0] with { At = at }); book.DueAsync(limit.Token).GetAwaiter().GetResult(); var late = DateTime.Now - at;
                return book.Take() is { } alert && toast.Length > 0 && late < TimeSpan.FromSeconds(2) ? $"\"{alert.Speech}\", {late.TotalMilliseconds:0} ms depois da hora" : throw new InvalidDataException($"não tocou direito ({late})");
            }
            finally { File.Delete(file); }
        });
        Step("Atalho para reativar", () =>
        {
            var file = Path.Combine(folder, "AURA.lnk"); Shortcut.Ensure(file, Environment.ProcessPath!);
            return Shortcut.Target(file) == Environment.ProcessPath ? $"abre a AURA com {Shortcut.Keys}" : throw new InvalidOperationException("o atalho aponta para " + Shortcut.Target(file));
        });
        Step("Som pelo caminho da placa", () =>
        {
            // O mesmo conversor que a placa de som usa, sem precisar de uma. Foi aqui que a primeira versão parou em um PC de verdade.
            var wave = Enumerable.Range(0, 6000).Select(i => i / 6000f).ToArray(); var bytes = new byte[wave.Length * 4]; var read = new NAudio.Wave.SampleProviders.SampleToWaveProvider(new WasapiSpeaker.Samples(wave, 24000, null)).Read(bytes, 0, bytes.Length);
            return read == bytes.Length && wave.Select((v, i) => BitConverter.ToSingle(bytes, i * 4) == v).All(same => same) ? $"{read} bytes iguais" : throw new InvalidDataException("o som saiu diferente");
        });
        Step("Liberar a pasta", () =>
        {
            // Uma pasta em que nem o dono grava, como as criadas por um administrador.
            var locked = Directory.CreateTempSubdirectory("aura-presa-").FullName;
            try
            {
                var rules = new System.Security.AccessControl.DirectorySecurity(); rules.SetAccessRuleProtection(true, false);
                rules.AddAccessRule(new(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null), System.Security.AccessControl.FileSystemRights.ReadAndExecute, System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, 0, 0));
                new DirectoryInfo(locked).SetAccessControl(rules); if (DataFolder.CanWrite(locked)) throw new InvalidDataException("a pasta do teste não ficou presa");
                DataFolder.Grant(locked); return DataFolder.CanWrite(locked) ? "presa, depois liberada" : throw new InvalidDataException("continuou presa");
            }
            finally { try { Directory.Delete(locked, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        }, required: Environment.GetEnvironmentVariable("CI") is not null);
        Step("Copiar, colar e ler", () =>
        {
            // Lê o que estava copiado antes e devolve no fim: o teste também roda no computador da pessoa.
            var paper = new WindowsClipboard(); var before = paper.Read(); paper.Write("ação de teste"); var back = paper.Read(); if (before is not null) paper.Write(before);
            if (back != "ação de teste") throw new InvalidOperationException($"Voltou '{back}'.");
            var file = Path.Combine(folder, "documento.pdf"); var b = new UglyToad.PdfPig.Writer.PdfDocumentBuilder(); b.AddPage(595, 842).AddText("Entrega em 20 de janeiro", 12, new(50, 700), b.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica)); File.WriteAllBytes(file, b.Build());
            return Aura.Core.Documents.DocumentReader.Read(file, default).Text;
        });
        Step("Ler imagem, tela e PDF escaneado", () =>
        {
            var eyes = new WindowsEyes(); if (!eyes.Ready) return "sem leitor para o idioma deste Windows";
            var photo = Path.Combine(folder, "foto.png"); using (var b = new Bitmap(900, 220)) { using (var g = System.Drawing.Graphics.FromImage(b)) using (var font = new Font("Segoe UI", 32)) { g.Clear(Color.White); g.DrawString("Invoice total 4500\nDue date January 20", font, Brushes.Black, 20, 20); } b.Save(photo); }
            var read = eyes.ReadFileAsync(photo, default).GetAwaiter().GetResult(); if (!read.Contains("4500") || !read.Contains("January")) throw new InvalidOperationException("Imagem: " + read);
            var scan = Path.Combine(folder, "escaneado.pdf"); var pdf = new UglyToad.PdfPig.Writer.PdfDocumentBuilder(); pdf.AddPage(595, 842).AddPng(File.ReadAllBytes(photo), new(40, 600, 540, 722)); File.WriteAllBytes(scan, pdf.Build());
            if (Aura.Core.Documents.DocumentReader.Read(scan, default).Text.Length > 0) throw new InvalidOperationException("O PDF de teste tem texto.");
            var (paper, pages) = eyes.ReadPdfAsync(scan, 5, default).GetAwaiter().GetResult(); if (pages != 1 || !paper.Contains("4500")) throw new InvalidOperationException($"PDF ({pages}): {paper}");
            var window = eyes.ReadWindowAsync(default).GetAwaiter().GetResult();
            return $"{read.Trim().ReplaceLineEndings(" / ")}; PDF: {paper.Trim().ReplaceLineEndings(" / ")}; janela: {window?.Title ?? "nenhuma"} ({window?.Text.Length ?? 0} letras)";
        });
        // Uma carteira desenhada como nos sites: colunas afastadas, preço médio e preço atual. Não é o site de verdade.
        Step("Ler uma carteira na tela", () =>
        {
            if (!new WindowsEyes().Ready) return "sem leitor para o idioma deste Windows"; string[][] rows = [["Ativo", "Quantidade", "Preço médio", "Preço atual", "Variação", "Saldo"], ["PETR4", "100", "R$ 30,00", "R$ 38,50", "28,33%", "R$ 3.850,00"], ["MXRF11", "250", "R$ 10,20", "R$ 9,80", "-3,92%", "R$ 2.450,00"], ["ITUB4", "80", "R$ 28,10", "R$ 34,25", "21,89%", "R$ 2.740,00"], ["WEGE3", "45", "R$ 36,00", "R$ 52,40", "45,56%", "R$ 2.358,00"]];
            using var b = new Bitmap(1400, 420); using (var g = System.Drawing.Graphics.FromImage(b)) using (var font = new Font("Segoe UI", 13)) { g.Clear(Color.White); for (var r = 0; r < rows.Length; r++) for (var i = 0; i < 6; i++) g.DrawString(rows[r][i], font, Brushes.Black, 30 + i * 225, 30 + r * 70); }
            var read = WindowsEyes.ReadRows(b, default); var all = Aura.Core.Wealth.Holdings.Read(read, out var unsure); var said = $"{all.Count} de 4 conferidos, soma {all.Sum(h => h.Value)}, em dúvida: {string.Join(", ", unsure)}; lido: {read.ReplaceLineEndings(" / ")}";
            return all.Count >= 3 && all.All(h => h.Value is 3850 or 2450 or 2740 or 2358) ? said : throw new InvalidOperationException(said);
        });
        Step("Compactar o programa", () => { var w = Stopwatch.StartNew(); var before = SpaceTools.SizeOf(Composition.Resources); var mark = Path.Combine(folder, "compacto.txt"); var saved = Compactor.Run(mark, default, Composition.Resources); return $"{before / 1_000_000} MB para {SpaceTools.SizeOf(Composition.Resources) / 1_000_000} MB, menos {saved / 1_000_000} MB, em {w.Elapsed.TotalSeconds:0} s; de novo: {Compactor.Run(mark, default, Composition.Resources)}. Disco {new DriveInfo(Path.GetPathRoot(Composition.Resources)!).DriveFormat}. Windows: {Compactor.Said}"; });
        foreach (var place in new[] { Path.GetTempPath(), Path.GetFullPath(Path.Combine(Composition.Resources, "..")) }) Step("Compactar uma cópia em " + Path.GetPathRoot(place), () =>
        {
            var there = Directory.CreateDirectory(Path.Combine(place, "aura-compacto-" + Guid.NewGuid().ToString("N"))).FullName; try { foreach (var f in new[] { "System.Private.CoreLib.dll", "onnxruntime.dll" }) File.Copy(Path.Combine(Composition.Resources, f), Path.Combine(there, f)); var before = SpaceTools.SizeOf(there); var w = Stopwatch.StartNew(); Compactor.Run(Path.Combine(folder, Guid.NewGuid().ToString("N") + ".txt"), default, there); return $"{before / 1_000_000} MB para {SpaceTools.SizeOf(there) / 1_000_000} MB em {w.Elapsed.TotalSeconds:0.0} s. Disco {new DriveInfo(Path.GetPathRoot(there)!).DriveFormat}. Windows: {Compactor.Said}"; } finally { Directory.Delete(there, true); }
        });
        Say("Espaço da AURA", string.Join("; ", Composition.Parts.Select(p => $"{p.Portuguese}: {p.Bytes / 1_000_000} MB")));
        Step("Testar microfones", () => { using var form = new MicrophoneForm(""); form.Show(); Application.DoEvents(); using var picture = new Bitmap(form.Width, form.Height); form.DrawToBitmap(picture, new(Point.Empty, form.Size)); picture.Save(Path.Combine(folder, "tela-microfones.png")); return $"{form.Width}x{form.Height}, {WasapiMicrophone.Devices().Count} aparelhos"; });
        Step("Botões do pop-up", () => string.Join(", ", new[] { "day", "news", "pc" }.Select(b => new Aura.Core.Intents.IntentRouter().Interpret(AuraContext.Phrase(b), Lang.Portuguese)?.Tool ?? throw new InvalidDataException(b))));
        Step("Provedores de IA", () =>
        {
            var key = new Aura.Brain.Credential("prova", "prova"); ProviderKeys.Save("prova", key, "segredo-de-prova"); var read = ProviderKeys.Load("prova", key.Id); ProviderKeys.Delete("prova", key.Id); if (read != "segredo-de-prova" || ProviderKeys.Load("prova", key.Id) is not null) throw new InvalidOperationException("a chave lida não é a guardada");
            using var form = new ProvidersForm(new(new HttpClient(), (_, _) => null, TimeProvider.System, _ => { })); form.Show(); Application.DoEvents(); 
            void Snap(Form f, string file) { using (f) { f.Show(); Application.DoEvents(); using var shot = new Bitmap(f.Width, f.Height); f.DrawToBitmap(shot, new(Point.Empty, f.Size)); shot.Save(Path.Combine(folder, file)); f.Hide(); } }
            // Dados inventados, numa pasta que some: só para ver as janelas cheias.
            var there = Directory.CreateTempSubdirectory().FullName; var day = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); var used = new Aura.Brain.Usage(day) { Asked = 41, Answered = 39, Limited = 1, Failed = 1, TokensIn = 52000, TokensOut = 18400, Seconds = 50, LastUsed = DateTimeOffset.Now };
            File.WriteAllText(Path.Combine(there, "provedores-uso.json"), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, Aura.Brain.Usage> { ["groq"] = used with { Asked = 82 }, ["groq#openai/gpt-oss-120b"] = used with { Asked = 82 }, ["groq/a"] = used, ["groq/b"] = used, ["sempre:groq/a"] = used with { Day = "sempre", Asked = 310, Answered = 301 }, ["sempre:groq/b"] = used with { Day = "sempre", Asked = 288, Answered = 280 } }));
            File.WriteAllText(Path.Combine(there, "provedores-estado.json"), """{"groq":{"Rest":"0001-01-01T00:00:00+00:00","Falls":0,"Tired":{},"Refused":{},"Limits":{"openai/gpt-oss-120b":{"Requests":100,"Tokens":8000}}}}""");
            File.WriteAllLines(Path.Combine(there, "provedores-historico.jsonl"), Enumerable.Range(0, 12).Select(n => System.Text.Json.JsonSerializer.Serialize(new Aura.Brain.Event(DateTimeOffset.Now.AddMinutes(n - 12), "Groq", n % 2 == 0 ? "principal" : "segunda", "openai/gpt-oss-120b", n == 7 ? "erro 429" : "respondeu", 1.1 + n % 3 * .2, n == 7 ? 0 : 1400 + n * 20))));
            var sample = new Aura.Brain.Switchboard(new HttpClient(), (_, _) => "x", TimeProvider.System, _ => { }, there); sample.Save(sample.Plan.With(sample.Plan.Providers[0] with { Enabled = true, Keys = [new("a", "principal") { Organization = "minha", Added = DateTimeOffset.Now }, new("b", "segunda") { Organization = "minha", Added = DateTimeOffset.Now }, new("c", "reserva") { Organization = "empresa", Added = DateTimeOffset.Now }] }));
            Snap(new CredentialsForm(sample, "groq"), "tela-credenciais.png"); Snap(new HistoryForm(sample), "tela-historico.png"); Snap(new ProvidersForm(sample), "tela-provedores.png"); Directory.Delete(there, true); return $"{form.Width}x{form.Height}; a chave é guardada, lida e apagada";
        });
        Step("Cofre da chave da voz", () =>
        {
            using (var form = new SpeechKeyForm()) { form.Show(); using var picture = new Bitmap(form.Width, form.Height); form.DrawToBitmap(picture, new(Point.Empty, form.Size)); picture.Save(Path.Combine(folder, "tela-chave.png")); form.Hide(); }
            if (SpeechKey.Load() is not null) return "já existe uma chave; não mexi nela";
            var sample = new SpeechAccount(new string('x', 32), "brazilsouth"); SpeechKey.Save(sample); var read = SpeechKey.Load(); SpeechKey.Delete();
            return read == sample && SpeechKey.Load() is null ? "guarda, lê e apaga" : throw new InvalidOperationException("a chave lida não é a guardada");
        });
        Step("Janelas do Trello, do Jira e da agenda", () =>
        {
            foreach (var (name, form) in new (string, Form)[] { ("trello", new TrelloForm()), ("obs", new ObsForm()), ("jira", new JiraForm()), ("agenda", new CalendarForm()), ("empresa", new MicrosoftForm()), ("Gmail", new GmailForm()) })
                using (form) { form.Show(); using var picture = new Bitmap(form.Width, form.Height); form.DrawToBitmap(picture, new(Point.Empty, form.Size)); picture.Save(Path.Combine(folder, $"tela-{name}.png")); form.Hide(); }
            if (WorkKeys.Trello() is not null || WorkKeys.Jira() is not null) return "já existe uma chave; não mexi nela";
            var t = new Aura.Core.Work.TrelloAccount(new string('a', 32), new string('b', 64)); var j = new Aura.Core.Work.JiraAccount("teste.atlassian.net", "teste@example.com", new string('c', 192), null, "eu"); WorkKeys.Save(t); WorkKeys.Save(j);
            try { if (WorkKeys.Trello() != t || WorkKeys.Jira() != j) throw new InvalidOperationException("a chave lida não é a guardada"); } finally { WorkKeys.Delete("trello"); WorkKeys.Delete("jira"); }
            return WorkKeys.Trello() is null && WorkKeys.Jira() is null ? "guarda, lê e apaga" : throw new InvalidOperationException("a chave não foi apagada");
        });
        Step("Ajustes do Windows", () =>
        {
            var pc = new WindowsSettings(); var read = Aura.Core.Tuning.PcTuning.Items.Select(i => (i, Now: pc.Read(i.Id))).ToArray(); var said = string.Join(", ", read.Select(x => $"{x.i.Id}={x.Now ?? "?"}")) + $"; taxas: {string.Join("/", pc.Rates())}";
            if (Environment.GetEnvironmentVariable("CI") is null) return said;            // no PC de verdade, só lê
            var wrong = new List<string>(); var other = new Dictionary<string, string> { ["screen.off"] = "17", ["sleep"] = "45", ["mouse.speed"] = "13" };
            foreach (var (i, now) in read)
            {
                if (now is null || i.Id == "refresh") continue; var next = other.GetValueOrDefault(i.Id) ?? i.Values.First(v => v != now);
                try { pc.Write(i.Id, next); if (pc.Read(i.Id) != next) wrong.Add($"{i.Id} não mudou para {next}"); pc.Write(i.Id, now); if (pc.Read(i.Id) != now) wrong.Add($"{i.Id} não voltou"); } catch (Aura.Core.Tuning.PcSettingException e) { wrong.Add($"{i.Id}: {e.Message}"); }
            }
            return wrong.Count == 0 ? "muda e volta todos; " + said : throw new InvalidOperationException(string.Join("; ", wrong) + " | " + said);
        });
        Step("Endereço da agenda no cofre", () =>
        {
            if (WorkKeys.Calendars().Count > 0) return "já existe uma agenda; não mexi nela";
            var a = Aura.Core.Calendars.CalendarAccount.Of("https://calendar.google.com/calendar/ical/teste%40example.com/private-" + new string('a', 32) + "/basic.ics")!; WorkKeys.Save(a);
            try { if (WorkKeys.Calendars() is not [var read] || read != a) throw new InvalidOperationException("o endereço lido não é o guardado"); } finally { WorkKeys.Delete("google"); }
            return WorkKeys.Calendars().Count == 0 ? "guarda, lê e apaga" : throw new InvalidOperationException("o endereço não foi apagado");
        });
        Step("Chave da Microsoft no cofre", () =>
        {
            if (WorkKeys.Microsoft() is not null) return "já existe uma conta; não mexi nela";
            var k = new Aura.Core.Mail.MicrosoftKey(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), "Teste", true, string.Concat(Enumerable.Range(0, 5000).Select(i => (char)('a' + i % 26)))); WorkKeys.Save(k);
            try { if (WorkKeys.Microsoft() != k) throw new InvalidOperationException("a chave lida não é a guardada"); } finally { WorkKeys.DeleteMicrosoft(); }
            return WorkKeys.Microsoft() is null ? "guarda em pedaços, lê e apaga" : throw new InvalidOperationException("a chave não foi apagada");
        });
        Step("Janela da medição", () => { using var form = new ExamForm((_, _) => Task.FromResult("")); form.Show(); using var picture = new Bitmap(form.Width, form.Height); form.DrawToBitmap(picture, new(Point.Empty, form.Size)); picture.Save(Path.Combine(folder, "tela-medir.png")); form.Hide(); return $"{form.Width}x{form.Height}"; });
        Window(folder);
        File.WriteAllText(Path.Combine(folder, "relatorio.txt"), Report.ToString());
        return _failures == 0 ? 0 : 1;
    }

    private sealed class Silent : IShell { public void SetMode(string mode) { } }
    private sealed class Nowhere : IHome { public Place? Current { get; private set; } public void Save(Place p) => Current = p; public void Forget() => Current = null; }
    private sealed class Maps : IDisplay { public static List<MapMessage> Seen = []; public List<MapMessage> Sent { get; } = []; public void Send(UiMessage m) { if (m is MapMessage x) Sent.Add(x); } }

    private static void Window(string folder)
    {
        using var window = new AuraWindow(false); Exception? failure = null; var frames = 0; double[] place = [];
        async Task Drive()
        {
            try
            {
                await window.LoadAsync(Path.Combine(Composition.Resources, "ui"));
                var opening = System.Diagnostics.Stopwatch.StartNew(); while (!window.IsReady && opening.Elapsed.TotalSeconds < 30) await Task.Delay(100);
                Say("Abertura da página", $"{opening.Elapsed.TotalSeconds:0.0} s");
                if (!window.IsReady) throw new TimeoutException("a página não respondeu");
                await Task.Delay(1500); await window.CaptureAsync(Path.Combine(folder, "tela-rosto.png"));
                window.Send(new CaptionsMessage(true)); window.Send(new StateMessage(AssistantState.Speaking));
                window.Send(new PanelMessage(new("system", "Computador", [new GaugesBlock([new("Processador", 23, "23%"), new("Memória", 54, "54%")])]) { Source = "Teste" }));
                window.Send(new CaptionMessage("aura", "Processador em 23 por cento.", 400));
                await Task.Delay(2500); await window.CaptureAsync(Path.Combine(folder, "tela-painel.png"));
                var shot = 0;
                foreach (var map in Maps.Seen.Skip(1))
                {
                    window.Send(map); await Task.Delay(2500); var state = "";
                    for (var i = 0; i < 40; i++) { state = await window.AskAsync("JSON.stringify(aura.mapa())"); if (state.Contains("carregado\\\":true") && state.Contains("parado\\\":true")) break; await Task.Delay(500); }
                    await Task.Delay(1800); await window.CaptureAsync(Path.Combine(folder, $"tela-mapa-{++shot}.png")); Step($"Mapa {shot}", () =>
                    {
                        using var picture = new Bitmap(Path.Combine(folder, $"tela-mapa-{shot}.png")); var lit = Share(picture, .3, .7, .1, .6, 45);
                        return lit > .01 ? $"{lit:P0} da área com imagem; {state}" : throw new InvalidDataException($"o mapa não apareceu ({lit:P1}); {state}");
                    }, required: false);
                }
                // O mesmo caminho da voz, com um diagrama pronto no lugar do que o cérebro escreveria.
                var board = new Board(window); board.Put(new(DiagramKind.Flow, "Compra de material", [new(1, "Abrir pedido", "Solicitante"), new(2, "Dentro do limite?", "Financeiro", true), new(3, "Enviar ao fornecedor", "Compras")], [new(1, 2), new(2, 3, "Sim"), new(2, 1, "Não"), new(3, 0)]));
                await Task.Delay(1800); await window.CaptureAsync(Path.Combine(folder, "tela-diagrama.png")); var drawing = await window.AskAsync("JSON.stringify(aura.diagrama())");
                Step("Diagrama", () =>
                {
                    using var picture = new Bitmap(Path.Combine(folder, "tela-diagrama.png")); var lit = Share(picture, .05, .95, .05, .6, 90); var files = Path.Combine(folder, "diagramas"); Directory.CreateDirectory(files);
                    foreach (var f in Export.All.Where(f => Export.Fits(board.Current!, f))) File.WriteAllText(Path.Combine(files, "compra." + Export.Extension(f)), Export.Write(board.Current!, f, Lang.Portuguese));
                    return lit > .005 && drawing.Contains("aberto\\\":true") ? $"{lit:P1} da área com traços; {drawing}" : throw new InvalidDataException($"o diagrama não apareceu ({lit:P1}); {drawing}");
                });
                board.Hide(); await Task.Delay(900);
                // Os tamanhos da janela e um botão, clicado de dentro da página como a pessoa faria.
                window.Send(new ControlsMessage(false)); var pressed = ""; window.Pressed += what => pressed = what; var looks = new List<string>();
                foreach (var mode in new[] { "compact", "window", "full", "compact" })
                {
                    window.SetMode(mode); await Task.Delay(1500); await window.CaptureAsync(Path.Combine(folder, $"tela-{mode}.png"));
                    looks.Add($"{mode} {window.Width}x{window.Height} {window.FormBorderStyle} {await window.AskAsync("document.body.dataset.modo + ' ' + [...document.querySelectorAll('#barra button')].filter(b => getComputedStyle(b).display !== 'none').length")}");
                }
                await window.AskAsync("document.querySelector('[data-faz=talk]').click()"); await Task.Delay(400); var talk = pressed;
                await window.AskAsync("document.querySelector('#barra [data-faz=window]').click()"); await Task.Delay(700); var sized = window.FormBorderStyle == FormBorderStyle.Sizable && window.OnScreen;
                window.Close(); await Task.Delay(300); var closed = pressed; window.SetMode("full"); await Task.Delay(700);
                Step("Janela, pop-up e botões", () => talk == "talk" && sized && closed == "quit" && looks[0].Contains("None \"compact 6") && looks[1].Contains("Sizable \"window 6") && looks[2].Contains("None \"full 8") ? string.Join("; ", looks) : throw new InvalidDataException($"{string.Join("; ", looks)}; falar={talk}, janela={sized}, X={closed}"));
                if (Maps.Seen.Count > 0) { window.Send(new MapMessage("close")); await Task.Delay(1500); }
                frames = int.Parse(await window.AskAsync("aura.quadros()"));
                place = JsonSerializer.Deserialize<double[]>(await window.AskAsync("(() => { const r = document.querySelector('.painel').getBoundingClientRect(); return [r.left/innerWidth, r.right/innerWidth, r.top/innerHeight, r.bottom/innerHeight]; })()"))!;
            }
            catch (Exception e) { failure = e; }
            finally { window.Quit(); Application.ExitThread(); }
        }
        window.Shown += (_, _) => _ = Drive(); window.Show();
        Application.Run();
        Step("Tela", () =>
        {
            if (failure is not null) throw failure;
            using var core = new Bitmap(Path.Combine(folder, "tela-rosto.png")); using var panel = new Bitmap(Path.Combine(folder, "tela-painel.png"));
            // Sozinho: rosto aceso no meio e nenhum texto. Com painel: letras claras no lugar que a página diz ter usado (o azul dos arcos não passa de 150 no vermelho).
            double face = Share(core, .35, .65, .2, .75, 60), before = Share(core, place[0], place[1], place[2], place[3], 150), after = Share(panel, place[0], place[1], place[2], place[3], 150);
            var seen = $"{core.Width}x{core.Height}, {frames} quadros, rosto {face:P1}, texto antes {before:P2} e depois {after:P2}";
            return frames > 0 && face > .05 && after > before + .0015 ? seen : throw new InvalidDataException("a tela não saiu como esperado: " + seen);
        });
    }
    /// <summary>Parte da área com pontos acima do brilho dado, medido no canal mais escuro (texto) ou no mais claro (rosto).</summary>
    private static double Share(Bitmap image, double left, double right, double top, double bottom, int above)
    {
        int hits = 0, n = 0;
        for (var x = (int)(image.Width * left); x < image.Width * right; x++)
            for (var y = (int)(image.Height * top); y < Math.Min(image.Height, image.Height * bottom); y++)
            { var c = image.GetPixel(x, y); hits += (above > 100 ? Math.Min(c.R, Math.Min(c.G, c.B)) : Math.Max(c.R, Math.Max(c.G, c.B))) > above ? 1 : 0; n++; }
        return n == 0 ? 0 : (double)hits / n;
    }

    private static string Megabytes() { using var p = Process.GetCurrentProcess(); return $"{p.PrivateMemorySize64 / 1_000_000} MB de memória privada"; }
    /// <summary>Vai para o disco a cada passo: quando a prova trava, o que já passou diz onde ela parou.</summary>
    private static void Keep() { if (_folder.Length > 0) try { File.WriteAllText(Path.Combine(_folder, "relatorio.txt"), Report.ToString()); } catch (IOException) { /* o próximo passo grava */ } }
    private static void Say(string name, string text) { Report.AppendLine($"[ok]     {name}: {text}"); Keep(); }
    private static void Step(string name, Func<string> run, bool required = true)
    {
        try { Say(name, run()); }
        catch (Exception e) { if (required) _failures++; Report.AppendLine($"[{(required ? "FALHA" : "aviso")}]  {name}: {e.GetType().Name}: {e.Message}"); Keep(); }
    }

    private sealed class Recorder : ISpeaker
    {
        private float[] _samples = []; private int _rate = 1;
        public Task PlayAsync(float[] samples, int rate, Action<double>? level, CancellationToken cancellation) { (_samples, _rate) = (samples, rate); return Task.CompletedTask; }
        public void PlayFile(string path) { }
        public float[] Resampled() { var n = (int)((long)_samples.Length * AudioFormat.Rate / _rate); var y = new float[n]; for (var i = 0; i < n; i++) { var p = (double)i * _rate / AudioFormat.Rate; var k = (int)p; y[i] = (float)(_samples[k] + (p - k) * (_samples[Math.Min(k + 1, _samples.Length - 1)] - _samples[k])); } return y; }
        public void Dispose() { }
    }
}
