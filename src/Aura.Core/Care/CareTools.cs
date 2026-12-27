using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Tools;

namespace Aura.Core.Care;

/// <summary>Limpar, desinstalar e procurar o que é suspeito. Mostrar é livre; apagar ou remover sempre pergunta, dizendo exatamente o quê.</summary>
/// <param name="tell">Fala alguma coisa quando um trabalho longo termina.</param>
public sealed class CareTools(ICaretaker pc, ISystemProbe probe, string windows, IReadOnlyList<string> temporary, Action<string, string> tell, TimeProvider clock)
{
    private const double Big = 300; private const long Little = 50L << 20; private static readonly TimeSpan Forgotten = TimeSpan.FromDays(90);
    private Task? _scan;

    public IEnumerable<ITool> Create()
    {
        yield return Confirmed("system.optimize", "otimizar o computador: achar o que ocupa espaço ou memória à toa e limpar; formatar ou apagar tudo não é isto: use answer e recuse", async (c, ct) =>
        {
            var junk = Find(ct); var programs = await pc.ProgramsAsync(ct); var use = await probe.ProcessesAsync(ct); var startup = pc.Startup(); var bin = pc.Bin(); var bytes = junk.Sum(j => j.Bytes);
            var rows = new List<Row>(); var tips = new List<string>();
            if (bin is { Items: > 0 } b) { rows.Add(new(c.Say("Lixeira", "Recycle bin"), Size(c, b.Bytes))); if (b.Bytes > 500L << 20) tips.Add(c.Say($"A lixeira tem {Spoken(c, b.Bytes)}.", $"The recycle bin holds {Spoken(c, b.Bytes)}.")); }
            var idle = Idle(programs).Take(3).ToArray(); rows.AddRange(idle.Select(p => new Row(p.Name, Size(c, (long)(p.SizeMb * 1048576)), Used(c, p))));
            if (idle.Length > 0) tips.Add(c.Say($"{idle[0].Name} ocupa {Spoken(c, (long)(idle[0].SizeMb * 1048576))} e não abre {Since(c, idle[0])}.", $"{idle[0].Name} takes {Spoken(c, (long)(idle[0].SizeMb * 1048576))} and hasn't been opened {Since(c, idle[0])}."));
            var hog = use.Where(p => !Ours(p.Name) && p.MemoryMb > 1024).MaxBy(p => p.MemoryMb); if (hog is not null) { rows.Add(new(c.Say($"Memória: {hog.Name}", $"Memory: {hog.Name}"), Size(c, (long)(hog.MemoryMb * 1048576)))); tips.Add(c.Say($"Na memória, quem mais pesa agora é {hog.Name}. Se não estiver usando, feche.", $"In memory, {hog.Name} weighs the most right now. Close it if you're not using it.")); }
            if (startup.Count > 0) rows.Add(new(c.Say("Abrem com o Windows", "Open with Windows"), startup.Count.ToString(Lang.Culture(c.Language)), string.Join(", ", startup.Take(5)))); if (startup.Count > 8) tips.Add(c.Say($"{startup.Count} programas abrem junto com o Windows e atrasam a partida.", $"{startup.Count} programs open with Windows and slow startup."));
            var panel = new Panel("care", c.Say("Otimização", "Tune-up"), [new RowsBlock(rows)]); var advice = tips.Count == 0 ? "" : string.Join(" ", tips.Take(2)) + " ";
            if (bytes < Little) return Prepared.Done(new(true, advice + c.Say(tips.Count == 0 ? "Olhei tudo e não há nada que valha a pena limpar agora." : "De arquivos inúteis, não há quase nada.", tips.Count == 0 ? "I looked at everything and there's nothing worth cleaning now." : "There's almost nothing useless to delete.")) { Panel = panel });
            return Prepared.Ask(Clean(c, junk, advice, panel));
        });

        yield return Confirmed("system.cleanup", "apagar arquivos inúteis: temporários antigos, cache de navegador e relatórios de erro; nunca fotos, documentos ou outros arquivos da pessoa; se ela pediu para apagar tudo ou os arquivos dela, use answer e recuse", (c, ct) =>
        {
            var junk = Find(ct); if (junk.Sum(j => j.Bytes) < 1 << 20) return Task.FromResult(Prepared.Done(new(true, c.Say("Já está limpo. Não achei arquivo inútil que valha a pena apagar.", "It's already clean. I found nothing worth deleting."))));
            return Task.FromResult(Prepared.Ask(Clean(c, junk, "", null)));
        });

        yield return Confirmed("system.emptyBin", "esvaziar a lixeira do Windows", (c, _) => Task.FromResult(pc.Bin() switch
        {
            null => Prepared.Done(new(false, c.Say("Não consegui olhar a lixeira.", "I couldn't look at the recycle bin."))),
            { Items: 0 } => Prepared.Done(new(true, c.Say("A lixeira já está vazia.", "The recycle bin is already empty."))),
            { } b => Prepared.Ask(new(c.Say($"A lixeira tem {(b.Items == 1 ? "um item" : $"{b.Items} itens")}, {Spoken(c, b.Bytes)}. Depois de esvaziar, não dá para recuperar. Esvazio?", $"The recycle bin has {b.Items} item{(b.Items == 1 ? "" : "s")}, {Spoken(c, b.Bytes)}. Once emptied, they can't be recovered. Empty it?"),
                _ => Task.FromResult(pc.EmptyBin() ? new ToolResult(true, c.Say("Lixeira vazia.", "Recycle bin emptied.")) : new(false, c.Say("O Windows não deixou esvaziar a lixeira.", "Windows didn't let me empty the recycle bin."))))),
        }));

        yield return new DelegateTool(new("programs.review", "mostrar os programas instalados que mais ocupam espaço e os que não são usados", Risk.ReadOnly) { Timeout = TimeSpan.FromSeconds(30) }, async (c, ct) =>
        {
            var all = (await pc.ProgramsAsync(ct)).Where(p => !Judgement.Needed(p)).ToArray(); if (all.Length == 0) return new(false, c.Say("Não consegui ler a lista de programas.", "I couldn't read the program list."));
            var idle = Idle(all).ToArray(); var shown = idle.Concat(all.OrderByDescending(p => p.SizeMb)).DistinctBy(p => p.Code).Take(8).ToArray(); var heavy = all.MaxBy(p => p.SizeMb)!;
            var speech = idle.Length > 0 ? c.Say($"{(idle.Length == 1 ? "Um programa grande está parado" : $"{idle.Length} programas grandes estão parados")} há mais de três meses. O maior é {idle[0].Name}, com {Spoken(c, Bytes(idle[0]))}. Para remover, diga: desinstala {Short(idle[0].Name)}.", $"{(idle.Length == 1 ? "One large program has" : $"{idle.Length} large programs have")} sat unused for over three months. The largest is {idle[0].Name}, {Spoken(c, Bytes(idle[0]))}. To remove it, say: uninstall {Short(idle[0].Name)}.")
                : c.Say($"O que mais ocupa é {heavy.Name}, com {Spoken(c, Bytes(heavy))}. Não achei nenhum programa grande abandonado.", $"{heavy.Name} takes the most, {Spoken(c, Bytes(heavy))}. I found no large abandoned program.");
            return new(true, speech) { Panel = new("care", c.Say("Programas", "Programs"), [new RowsBlock([.. shown.Select(p => new Row(p.Name, p.SizeMb > 0 ? Size(c, Bytes(p)) : "?", Used(c, p)))])]) { Source = c.Say("Tamanho informado por cada instalador", "Size reported by each installer") } };
        });

        yield return new ConfirmedTool(new("programs.uninstall", "desinstalar um programa", Risk.Sensitive) { Parameters = [new("name", "programa") { Required = true, MaxLength = 60 }], PrepareTimeout = TimeSpan.FromSeconds(30), Timeout = TimeSpan.FromMinutes(10) }, async (c, ct) =>
        {
            var said = c.Text("name")!; var ranked = NameMatcher.Rank(said, await pc.ProgramsAsync(ct), p => p.Name);
            if (ranked.Count == 0) return Prepared.Done(new(false, c.Say($"Não achei {said} entre os programas instalados.", $"I couldn't find {said} among the installed programs.")) { AskMind = c.Heard });
            var close = ranked[0].Score == 1 ? [ranked[0].Item] : ranked.TakeWhile(r => ranked[0].Score - r.Score < NameMatcher.Clear).Select(r => r.Item).DistinctBy(p => p.Name).Take(5).ToArray();
            if (close.Length > 1) return Prepared.Done(new(false, c.Say($"Achei mais de um: {string.Join(", ", close.Select(p => p.Name))}. Diga o nome mais completo.", $"I found more than one: {string.Join(", ", close.Select(p => p.Name))}. Say the fuller name.")));
            var one = close[0]; if (Judgement.Needed(one)) return Prepared.Done(new(false, c.Say($"{one.Name} é uma peça de que outros programas dependem. Prefiro não remover.", $"{one.Name} is a part other programs depend on. I'd rather not remove it.")));
            return Prepared.Ask(new(c.Say($"Vou desinstalar {one.Name}{(one.Publisher is { } by ? $", de {by}" : "")}{(one.SizeMb >= 1 ? $", que ocupa {Spoken(c, Bytes(one))}" : "")}. Configurações dele podem se perder. Desinstalo?", $"I'll uninstall {one.Name}{(one.Publisher is { } maker ? $", by {maker}" : "")}{(one.SizeMb >= 1 ? $", which takes {Spoken(c, Bytes(one))}" : "")}. Its settings may be lost. Uninstall it?"),
                async run => await pc.UninstallAsync(one, run) ? new(true, c.Say($"{one.Name} foi removido.", $"{one.Name} was removed.")) : new(false, c.Say($"{one.Name} ainda aparece instalado. Veja se o desinstalador dele abriu uma janela pedindo algo.", $"{one.Name} still shows as installed. Check whether its uninstaller opened a window.")))
            {
                Started = c.Say("Certo, removendo. O Windows pode pedir sua permissão na tela.", "All right, removing. Windows may ask for permission on screen."),
                Panel = new("care", c.Say("Confirmar remoção", "Confirm removal"), [new RowsBlock([new(c.Say("Programa", "Program"), one.Name), new(c.Say("Publicador", "Publisher"), one.Publisher ?? "?"), new(c.Say("Tamanho", "Size"), one.SizeMb > 0 ? Size(c, Bytes(one)) : "?"), new(c.Say("Uso", "Use"), Used(c, one))])]),
            });
        });

        yield return new DelegateTool(new("system.security", "procurar programas nocivos ou suspeitos e ver se o antivírus está ativo", Risk.ReadOnly) { Timeout = TimeSpan.FromMinutes(2) }, async (c, ct) =>
        {
            var state = await pc.SecurityAsync(ct); var doubts = (await pc.RunningAsync(ct)).Select(p => (Program: p, Why: Judgement.Of(p, windows, temporary))).Where(x => x.Why != Judgement.Doubt.None).DistinctBy(x => x.Program.Path).OrderByDescending(x => x.Why).Take(5).ToArray();
            var rows = new List<Row>(); var threats = new List<string>();
            rows.Add(new(state.Antivirus ?? c.Say("Antivírus", "Antivirus"), state.Active switch { true => c.Say("ativo", "active"), false => c.Say("desligado", "off"), _ => c.Say("sem leitura", "no reading") }, state.DefinitionsAgeDays is { } age ? c.Say($"atualizado há {age} dia{(age == 1 ? "" : "s")}", $"updated {age} day{(age == 1 ? "" : "s")} ago") : null, state.Active switch { true => Level.Ok, false => Level.Critical, _ => null }));
            foreach (var (p, why) in doubts)
            {
                var threat = await pc.IsThreatAsync(p.Path, ct); if (threat == true) threats.Add(p.Name);
                rows.Add(new(p.Name, threat switch { true => c.Say("ameaça", "threat"), false => c.Say("sem ameaça conhecida", "no known threat"), _ => c.Say("não conferido", "not checked") }, Reason(c, why) + ". " + p.Path, threat == true ? Level.Critical : Level.Warn));
            }
            var guard = state.Active switch { true => c.Say($"{state.Antivirus} está ativo", $"{state.Antivirus} is active") + (state.DefinitionsAgeDays > 7 ? c.Say(", mas desatualizado", ", but out of date") : "") + ". ", false => c.Say("Atenção: o antivírus está desligado. ", "Warning: the antivirus is off. "), _ => c.Say("Não consegui ler o estado do antivírus. ", "I couldn't read the antivirus state. ") };
            var speech = threats.Count > 0 ? c.Say($"O antivírus reconhece {string.Join(" e ", threats)} como ameaça. Abra a Segurança do Windows e mande remover. ", $"The antivirus flags {string.Join(" and ", threats)} as a threat. Open Windows Security and remove it. ")
                : doubts.Length > 0 ? c.Say($"{(doubts.Length == 1 ? "Um programa merece" : $"{doubts.Length} programas merecem")} um olhar: {string.Join(", ", doubts.Take(3).Select(d => d.Program.Name))}. {Reason(c, doubts[0].Why)}. Isso não prova que é vírus. ", $"{(doubts.Length == 1 ? "One program deserves" : $"{doubts.Length} programs deserve")} a look: {string.Join(", ", doubts.Take(3).Select(d => d.Program.Name))}. {Reason(c, doubts[0].Why)}. That doesn't prove it's a virus. ")
                : c.Say("Nada suspeito entre os programas abertos que consegui examinar. ", "Nothing suspicious among the running programs I could examine. ");
            return new(true, guard + speech + c.Say("Para uma verificação do computador, diga: procura vírus.", "For a full check, say: scan for viruses.")) { Panel = new("security", c.Say("Segurança", "Security"), [new RowsBlock(rows)]) { Source = "Windows" } };
        });

        yield return new DelegateTool(new("system.scan", "rodar a verificação de vírus do Windows no computador", Risk.Reversible), c =>
        {
            if (_scan is { IsCompleted: false }) return new(true, c.Say("Já estou verificando. Aviso quando terminar.", "I'm already scanning. I'll tell you when it's done."));
            var language = c.Language; _scan = Task.Run(async () =>
            {
                bool? found; try { using var limit = new CancellationTokenSource(TimeSpan.FromHours(1), clock); found = await pc.QuickScanAsync(limit.Token); } catch (Exception) { found = null; }
                tell(Lang.Pick(language, found switch { true => "A verificação de vírus terminou e achou uma ameaça. Abra a Segurança do Windows para ver e remover.", false => "A verificação de vírus terminou. Nenhuma ameaça encontrada.", _ => "A verificação de vírus não rodou. Se você usa outro antivírus, faça por ele." },
                    found switch { true => "The virus scan finished and found a threat. Open Windows Security to see and remove it.", false => "The virus scan finished. No threats found.", _ => "The virus scan didn't run. If you use another antivirus, run it from there." }), language);
            });
            return new(true, c.Say("Começando a verificação rápida do Windows. Pode continuar usando; aviso quando terminar.", "Starting Windows' quick scan. Keep working; I'll tell you when it's done."));
        });
    }

    private static ConfirmedTool Confirmed(string name, string description, Func<ToolContext, CancellationToken, Task<Prepared>> prepare) => new(new(name, description, Risk.Sensitive) { PrepareTimeout = TimeSpan.FromSeconds(60), Timeout = TimeSpan.FromMinutes(5) }, prepare);

    private IReadOnlyList<Junk> Find(CancellationToken ct) => JunkSweeper.Find(pc.Places().Where(p => p.BusyIf is null || !pc.Running(p.BusyIf)), clock.GetUtcNow().UtcDateTime, ct);

    private static Proposal Clean(ToolContext c, IReadOnlyList<Junk> junk, string advice, Panel? panel)
    {
        var groups = junk.GroupBy(j => j.Place.Name).Select(g => (Name: g.Key, Bytes: g.Sum(j => j.Bytes), Files: g.Sum(j => j.Files.Count))).OrderByDescending(g => g.Bytes).ToArray(); var total = junk.Sum(j => j.Bytes);
        return new(advice + c.Say($"Achei {Spoken(c, total)} sem necessidade: {string.Join(", ", groups.Take(3).Select(g => g.Name))}. Nenhum documento seu entra nisso. Apago?", $"I found {Spoken(c, total)} you don't need: {string.Join(", ", groups.Take(3).Select(g => g.Name))}. None of your documents are included. Delete it?"), ct =>
        {
            var (freed, kept) = JunkSweeper.Delete(junk, ct);
            return Task.FromResult(new ToolResult(true, c.Say($"Pronto, liberei {Spoken(c, freed)}.", $"Done, I freed {Spoken(c, freed)}.") + (kept > 0 ? c.Say($" {(kept == 1 ? "Um arquivo ficou" : $"{kept} arquivos ficaram")} porque algum programa está usando.", $" {kept} file{(kept == 1 ? "" : "s")} stayed because a program is using {(kept == 1 ? "it" : "them")}.") : "")));
        })
        { Panel = new("care", panel?.Title ?? c.Say("O que vai ser apagado", "What will be deleted"), [new RowsBlock([.. groups.Select(g => new Row(char.ToUpper(g.Name[0], Lang.Culture(c.Language)) + g.Name[1..], Size(c, g.Bytes), c.Say($"{g.Files} arquivos", $"{g.Files} files")))]), .. panel?.Blocks ?? []]) };
    }

    /// <summary>Grandes e sem abrir há três meses. Sem registro de uso não entra: não dá para afirmar.</summary>
    private IEnumerable<InstalledProgram> Idle(IEnumerable<InstalledProgram> all) => all.Where(p => p.SizeMb >= Big && !Judgement.Needed(p) && p.LastUse is { } t && clock.GetLocalNow().DateTime - t > Forgotten).OrderByDescending(p => p.SizeMb);
    private static bool Ours(string process) => process.ToLowerInvariant() is "aura" or "llama-server" or "msedgewebview2" or "explorer" or "dwm" or "svchost" or "memory compression" or "memcompression" or "registry" or "system" or "msmpeng" or "searchhost" or "vmmem";
    private static string Reason(ToolContext c, Judgement.Doubt why) => why switch
    {
        Judgement.Doubt.Impostor => c.Say("Usa o nome de uma peça do Windows, mas roda fora da pasta do Windows", "It uses a Windows component's name but runs outside the Windows folder"),
        Judgement.Doubt.Temporary => c.Say("Roda de uma pasta temporária e não tem assinatura de fabricante", "It runs from a temporary folder and has no publisher signature"), _ => c.Say("Abre com o Windows e não tem assinatura de fabricante", "It starts with Windows and has no publisher signature"),
    };
    private static long Bytes(InstalledProgram p) => (long)(p.SizeMb * 1048576);
    private static string Short(string name) => string.Join(' ', name.Split(' ').TakeWhile((w, i) => i == 0 || !char.IsDigit(w[0]) && w[0] != '(').Take(3));
    private string Used(ToolContext c, InstalledProgram p) => p.LastUse is null ? c.Say("sem registro de uso", "no record of use") : c.Say("aberto ", "opened ") + Since(c, p, true);
    private string Since(ToolContext c, InstalledProgram p, bool ago = false)
    {
        var days = Math.Max(0, (int)(clock.GetLocalNow().DateTime - p.LastUse!.Value).TotalDays); if (days < 1) return c.Say("hoje", "today"); var months = days / 30;
        return c.Say("há ", ago ? "" : "in ") + (days < 60 ? c.Say(days == 1 ? "um dia" : $"{days} dias", days == 1 ? "one day" : $"{days} days") : c.Say($"{months} meses", $"{months} months")) + (ago ? c.Say("", " ago") : "");
    }
    private static string Size(ToolContext c, long bytes) => bytes >= 1L << 30 ? (bytes / 1073741824.0).ToString("0.0", Lang.Culture(c.Language)) + " GB" : Math.Round(bytes / 1048576.0) + " MB";
    private static string Spoken(ToolContext c, long bytes) => bytes >= 1L << 30 ? (bytes / 1073741824.0).ToString("0.#", Lang.Culture(c.Language)) + " gigabytes" : Math.Max(1, Math.Round(bytes / 1048576.0)) + " megabytes";
}
