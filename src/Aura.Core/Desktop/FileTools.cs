using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;

namespace Aura.Core.Desktop;

/// <summary>Uma pasta pessoal conhecida, com os nomes pelos quais costuma ser chamada.</summary>
public sealed record KnownFolder(string Path, string Portuguese, string English, string Words);

/// <summary>Procurar e abrir arquivos e pastas pessoais. Nada aqui move, renomeia ou apaga.</summary>
public static class FileTools
{
    public static IEnumerable<ITool> Create(FileFinder finder, IReadOnlyList<KnownFolder> folders, IOpener opener, Choices choices, TimeProvider clock)
    {
        var hinted = false;
        string Place(ToolContext c, string path)
        {
            var parent = Path.GetDirectoryName(path) ?? path;
            var home = folders.Where(f => parent.Equals(f.Path, StringComparison.OrdinalIgnoreCase) || parent.StartsWith(f.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Path.Length);
            if (home is null) return Path.GetFileName(parent);
            var inside = Path.GetRelativePath(home.Path, parent);
            return c.Say(home.Portuguese, home.English) + (inside == "." ? "" : " › " + inside.Replace(Path.DirectorySeparatorChar.ToString(), " › "));
        }
        string Day(ToolContext c, DateTime when)
        {
            var today = clock.GetLocalNow().Date;
            return (today - when.Date).Days switch { 0 => c.Say("hoje", "today"), 1 => c.Say("ontem", "yesterday"), _ => when.ToString(when.Year == today.Year ? c.Say("d 'de' MMMM", "MMMM d") : c.Say("d 'de' MMMM 'de' yyyy", "MMMM d, yyyy"), Lang.Culture(c.Language)) };
        }
        ToolResult Reveal(ToolContext c, FoundFile f) { opener.Reveal(f.Path); return new(true, c.Say("Aqui está a pasta.", "Here's the folder.")); }
        ToolResult Open(ToolContext c, FoundFile f)
        {
            if (f.IsFolder) { opener.OpenFolder(f.Path); return new(true, c.Say($"Abrindo a pasta {f.Name}.", $"Opening the {f.Name} folder.")); }
            if (FileFinder.CanOpen(f.Path)) { opener.OpenFile(f.Path); return new(true, c.Say($"Abrindo {f.Name}.", $"Opening {f.Name}.")); }
            opener.Reveal(f.Path);
            return new(true, c.Say("Esse tipo de arquivo eu não abro por segurança. Mostrei onde ele está.", "I don't open that kind of file, for safety. I've shown you where it is."));
        }
        ToolResult List(ToolContext c, IReadOnlyList<FoundFile> found, string title)
        {
            choices.Offer([.. found.Select(f => new Choices.Item(f.Name, x => Open(x, f), x => Reveal(x, f)))]);
            var first = found[0]; var hint = hinted ? "" : c.Say(" Para abrir, diga: abre o primeiro.", " To open it, say: open the first one."); hinted = true;
            var speech = found.Count == 1 ? c.Say($"Achei {first.Name}, em {Place(c, first.Path).Replace(" › ", ", ")}, de {Day(c, first.Modified)}.", $"I found {first.Name}, in {Place(c, first.Path).Replace(" › ", ", ")}, from {Day(c, first.Modified)}.")
                : c.Say($"Achei {found.Count}. O primeiro é {first.Name}, em {Place(c, first.Path).Replace(" › ", ", ")}, de {Day(c, first.Modified)}.", $"I found {found.Count}. The first is {first.Name}, in {Place(c, first.Path).Replace(" › ", ", ")}, from {Day(c, first.Modified)}.");
            return new(true, speech + hint) { Panel = new("files", title, [new RowsBlock([.. found.Select((f, i) => new Row($"{i + 1}. {DesktopTools.Shorten(Path.GetFileName(f.Path), 48)}", Day(c, f.Modified), Place(c, f.Path)))])]) { Source = c.Say("Suas pastas pessoais", "Your personal folders") } };
        }

        yield return new DelegateTool(new("files.find", "procurar arquivos nas pastas pessoais", Risk.Reversible)
        {
            Parameters = [new("name", "palavra do nome do arquivo, só se a pessoa disse uma; nunca o tipo") { MaxLength = 60 }, new("kind", "tipo") { Allowed = FileFinder.AllKinds }, new("when", "época") { Allowed = FileFinder.AllTimes }, new("open", "abrir o arquivo, só se a pessoa pediu para abrir", ParameterKind.Flag)],
            Timeout = TimeSpan.FromSeconds(25),
        }, (c, ct) =>
        {
            string? name = c.Text("name"), kind = c.Text("kind");
            if (name is not null && IntentRouter.KindOnly(name) is { } only) (name, kind) = (null, kind ?? (only == "any" ? null : only));
            var found = finder.Find(new(name, kind, c.Text("when")), 8, ct);
            if (found.Count == 0) return Task.FromResult(new ToolResult(false, name is not null ? c.Say($"Não achei nada com o nome {name} nas suas pastas.", $"I found nothing called {name} in your folders.") : c.Say("Não achei nada assim nas suas pastas.", "I found nothing like that in your folders.")));
            return Task.FromResult(c.Flag("open") && found.Count == 1 ? Open(c, found[0]) : List(c, found, name is not null ? c.Say($"Busca: {name}", $"Search: {name}") : c.Say("Arquivos", "Files")));
        });

        yield return new DelegateTool(new("folders.open", "abrir uma pasta pessoal", Risk.Reversible) { Parameters = [new("name", "pasta") { Required = true, MaxLength = 60 }], Timeout = TimeSpan.FromSeconds(25) }, (c, ct) =>
        {
            var said = c.Text("name")!;
            if (folders.FirstOrDefault(f => f.Words.Split('|').Any(w => NameMatcher.Similarity(said, w) >= .85)) is { } known) { opener.OpenFolder(known.Path); return Task.FromResult(new ToolResult(true, c.Say($"Abrindo {known.Portuguese}.", $"Opening {known.English}."))); }
            var found = finder.Find(new(said, "folder", null), 8, ct);
            return Task.FromResult(found.Count switch { 0 => new(false, c.Say($"Não achei uma pasta chamada {said}.", $"I couldn't find a folder called {said}.")), 1 => Open(c, found[0]), _ => List(c, found, c.Say($"Pastas: {said}", $"Folders: {said}")) });
        });
    }
}

/// <summary>Instalação pelo WinGet. Único caminho: procurar no repositório oficial, ler tudo em voz alta, ouvir um "sim" e instalar aquele pacote.</summary>
public static class InstallTools
{
    public static ITool Create(IPackageManager packages) => new ConfirmedTool(new("programs.install", "instalar, baixar ou colocar no computador um programa que ainda não está nele", Risk.Sensitive)
    {
        Parameters = [new("name", "programa") { Required = true, MaxLength = 60 }], Hosts = ["cdn.winget.microsoft.com"],
        PrepareTimeout = TimeSpan.FromSeconds(60), Timeout = TimeSpan.FromMinutes(20),
    }, async (c, ct) =>
    {
        static Prepared Say(bool ok, string text) => Prepared.Done(new(ok, text));
        if (!packages.Available) return Say(false, c.Say("O WinGet não está neste Windows. Ele vem com o Instalador de Aplicativo, da Microsoft Store.", "WinGet isn't on this PC. It comes with App Installer, from the Microsoft Store."));
        // O nome ouvido pode vir torto; um nome muito conhecido corrige a grafia antes da busca.
        var said = c.Text("name")!; var search = NameMatcher.Rank(said, PopularPrograms.Names, n => n) is [{ Score: >= .85 } known, ..] ? known.Item : said;
        var results = await packages.SearchAsync(search, ct);
        // Ordem do winget desempata: ele põe o mais relevante primeiro.
        var best = results.Select((p, i) => (Package: p, Order: i, Score: Math.Max(NameMatcher.Score(search, p.Name), NameMatcher.Score(search, p.Id.Split('.')[^1])))).Where(r => r.Score >= NameMatcher.Enough).OrderByDescending(r => Math.Round(r.Score, 2)).ThenBy(r => r.Order).FirstOrDefault();
        if (best.Package is null) return Say(false, c.Say($"Não encontrei {search} no repositório oficial do WinGet.", $"I couldn't find {search} in the official WinGet repository."));
        if (await packages.IsInstalledAsync(best.Package.Id, ct)) return Say(true, c.Say($"{best.Package.Name} já está instalado. Para abrir, diga: abre {search}.", $"{best.Package.Name} is already installed. To open it, say: open {search}."));
        if (await packages.DescribeAsync(best.Package.Id, ct) is not { } d) return Say(false, c.Say("Não consegui confirmar de quem é esse pacote, então não vou instalar.", "I couldn't confirm who publishes that package, so I won't install it."));
        // Sem publicador ou sem origem não há o que confirmar.
        if (d.Publisher is null || d.InstallerHost is null) return Say(false, c.Say($"O pacote {d.Name} não informa o publicador ou a origem, então não vou instalar.", $"The {d.Name} package doesn't state its publisher or source, so I won't install it."));
        return Prepared.Ask(new(c.Say($"Encontrei {d.Name}, publicado por {d.Publisher}. Vem do repositório oficial do WinGet, baixado de {d.InstallerHost}. Se confirmar, você aceita a licença dele. Instalo?",
                                      $"I found {d.Name}, published by {d.Publisher}. It comes from the official WinGet repository, downloaded from {d.InstallerHost}. By confirming, you accept its license. Install it?"),
            async run => await packages.InstallAsync(d.Id, run)
                ? new(true, c.Say($"{d.Name} instalado.", $"{d.Name} is installed.")) { Chime = true }
                : new(false, c.Say($"A instalação de {d.Name} não terminou. Nada garante que ele funcione; o detalhe está no registro.", $"{d.Name} didn't finish installing. The detail is in the log.")))
        {
            Started = c.Say("Certo, instalando. O Windows pode pedir sua permissão na tela. Aviso quando terminar.", "All right, installing. Windows may ask for permission on screen. I'll tell you when it's done."),
            Panel = new("install", c.Say("Confirmar instalação", "Confirm installation"), [new RowsBlock([new(c.Say("Programa", "Program"), d.Name), new(c.Say("Publicador", "Publisher"), d.Publisher), new(c.Say("Identificador", "Identifier"), d.Id), new(c.Say("Versão", "Version"), d.Version ?? "?"), new(c.Say("Baixado de", "Downloaded from"), d.InstallerHost)])]) { Source = c.Say("Repositório oficial do WinGet", "Official WinGet repository") },
        });
    });
}
