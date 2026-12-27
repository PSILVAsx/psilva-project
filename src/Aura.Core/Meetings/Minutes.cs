using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Meetings;

public sealed record MinutesTask(string What, string Who, string When);
/// <summary>O que o cérebro tirou da conversa. Só o que foi dito; o que faltar fica vazio.</summary>
public sealed record MinutesNotes(string Summary, IReadOnlyList<string> Decisions, IReadOnlyList<MinutesTask> Tasks, IReadOnlyList<string> Risks, IReadOnlyList<string> Open);

/// <summary>Organiza a transcrição. Nulo: o cérebro não está instalado ou não respondeu.</summary>
public interface IMinutesWriter { Task<MinutesNotes?> DigestAsync(string transcript, string language, CancellationToken cancellation); }

/// <summary>Enquanto existe, a conversa vira anotação: cada fala é guardada, e nada é executado.</summary>
public interface IDictation
{
    void Add(string text, string language);
    /// <summary>O que aparece na tela enquanto anota.</summary>
    Panel Panel(string language);
    Task<ToolResult> FinishAsync(string language, CancellationToken cancellation);
}

/// <summary>
/// Ata por voz. Só começa a pedido e termina a pedido. O som nunca é gravado: cada fala vira texto e o áudio some.
/// O texto vai para o arquivo na hora, para uma queda de luz não levar a reunião.
/// </summary>
public sealed partial class MinutesTools(string folder, IMinutesWriter writer, IOpener opener, TimeProvider clock)
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("minutes.start", "começar a ata: anotar tudo o que for dito em uma reunião, até a pessoa mandar encerrar", Risk.Reversible) { Parameters = [new("title", "assunto da reunião") { MaxLength = 80 }] }, c =>
        {
            var dictation = new Dictation(folder, c.Text("title")?.Trim() ?? "", writer, clock);
            return new(true, c.Say("Ata começada. Avise quem estiver na conversa. Para terminar, diga: Aura, encerra a ata.", "Taking minutes. Let everyone know. To finish, say: Aura, end the minutes.")) { Dictation = dictation };
        });
        yield return new DelegateTool(new("minutes.open", "abrir a última ata", Risk.Reversible), c =>
        {
            var last = Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("Ata *.md").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            if (last is null) return new(false, c.Say("Ainda não há nenhuma ata.", "There are no minutes yet."));
            opener.OpenFile(last.FullName); return new(true, c.Say("Abri a última ata.", "Opened the latest minutes."));
        });
        yield return new DelegateTool(new("minutes.stop", "encerrar a ata", Risk.ReadOnly), c => new(false, c.Say("Não há nenhuma ata em andamento.", "No minutes are being taken.")));
    }

    /// <summary>"Aura, encerra a ata" no fim da fala. O que veio antes, na mesma respiração, ainda é da reunião. Sem o nome dela, só vale se a frase for só isso.</summary>
    public static bool Ends(string said, out string before)
    {
        before = ""; if (End().Match(said) is not { Success: true } m) return false;
        before = said[..m.Index].Trim().TrimEnd(',', '-').Trim(); return true;
    }
    [GeneratedRegex(@"(?:^\W*|\b(?:aura|laura|áurea|ora|hora)\b\W*)(?:(?:pode|por favor|e|ok|então)\W+)*(?:encerr|termin|finaliz|fech|par|conclu|end|stop|finish)\w*(?:\W+de\W+anotar)?\W+(?:(?:a|essa|esta|o|the)\W+)?(?:ata|ato|anotação|anotações|gravação|reunião|minutes|meeting)\b(?:\W+por favor)?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex End();

    internal static string Render(string title, DateTime start, DateTime end, MinutesNotes? notes, IEnumerable<(DateTime At, string Text)> lines)
    {
        var s = new StringBuilder(); s.Append(CultureInfo.InvariantCulture, $"# Ata{(title.Length > 0 ? ": " + title : "")}\n\n{start.ToString("d 'de' MMMM 'de' yyyy, HH:mm", Portuguese)} às {end:HH:mm}\n");
        void List(string name, IEnumerable<string> items) { var all = items.ToArray(); if (all.Length == 0) return; s.Append("\n## ").Append(name).Append("\n\n"); foreach (var i in all) s.Append("- ").Append(i).Append('\n'); }
        if (notes is not null)
        {
            s.Append("\n## Resumo\n\n").Append(notes.Summary).Append('\n'); List("Decisões", notes.Decisions);
            List("Tarefas", notes.Tasks.Select(t => "[ ] " + t.What + (t.Who.Length > 0 ? $", com {t.Who}" : ", sem responsável") + (t.When.Length > 0 ? $", {t.When}" : ""))); List("Riscos", notes.Risks); List("Em aberto", notes.Open);
            s.Append("\nEscrito pela AURA a partir da transcrição abaixo. Confira antes de enviar.\n");
        }
        s.Append("\n## Transcrição\n\n"); foreach (var (at, text) in lines) s.Append(CultureInfo.InvariantCulture, $"{at:HH:mm}  {text}\n\n");
        return s.ToString();
    }

    internal sealed class Dictation : IDictation
    {
        private string _file; private MinutesNotes? _notes; private readonly string _title; private readonly IMinutesWriter _writer; private readonly TimeProvider _clock; private readonly DateTime _start; private readonly List<(DateTime At, string Text)> _lines = [];
        public Dictation(string folder, string title, IMinutesWriter writer, TimeProvider clock)
        {
            (_title, _writer, _clock) = (title, writer, clock); _start = clock.GetLocalNow().DateTime; Directory.CreateDirectory(folder);
            var name = $"Ata {_start:yyyy-MM-dd HH'h'mm}" + (title.Length > 0 ? " " + string.Concat(title.Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' ? ch : ' ')).Trim() : ""); _file = Path.Combine(folder, name + ".md");
            for (var i = 2; File.Exists(_file); i++) _file = Path.Combine(folder, $"{name} ({i}).md");
            File.WriteAllText(_file, Render(title, _start, _start, null, []));
        }

        public void Add(string text, string language)
        {
            // Senha dita em voz alta numa reunião não vai para o arquivo.
            text = Secrets.In(text) ? "[trecho com cara de senha ou documento, não anotado]" : text.Trim(); if (text.Length == 0) return;
            var at = _clock.GetLocalNow().DateTime; _lines.Add((at, text));
            // Arquivo aberto em outro programa ou disco cheio não derruba a reunião: o fim grava tudo de novo.
            try { File.AppendAllText(_file, $"{at:HH:mm}  {text}\n\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        public Panel Panel(string language) => new("minutes", Lang.Pick(language, "Ata em andamento", "Taking minutes"),
            [new RowsBlock([.. _lines.TakeLast(5).Select(l => new Row(l.Text.Length <= 110 ? l.Text : "…" + l.Text[^110..], $"{l.At:HH:mm}"))]), new TextBlock(Lang.Pick(language, "Para terminar: “Aura, encerra a ata”.", "To finish: “Aura, end the minutes”."))])
        { Source = Lang.Pick(language, "Só o texto é guardado, neste computador", "Only text is kept, on this computer") };

        public async Task<ToolResult> FinishAsync(string language, CancellationToken cancellation)
        {
            string Say(string pt, string en) => Lang.Pick(language, pt, en); string Spare() { var other = Path.ChangeExtension(_file, null) + " completa.md"; File.WriteAllText(other, Render(_title, _start, _clock.GetLocalNow().DateTime, _notes, _lines)); return other; }
            if (_lines.Count == 0) { File.Delete(_file); return new(true, Say("Ata encerrada. Não ouvi nada para anotar.", "Minutes ended. I heard nothing to write down.")); }
            var end = _clock.GetLocalNow().DateTime; var notes = await _writer.DigestAsync(string.Join("\n", _lines.Select(l => l.Text)), language, cancellation); _notes = notes;
            try { File.WriteAllText(_file + ".novo", Render(_title, _start, end, notes, _lines)); File.Move(_file + ".novo", _file, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _file = Spare(); }
            if (notes is null) return new(true, Say("Ata encerrada. Guardei a conversa inteira, mas sem o meu cérebro não consigo resumir.", "Minutes ended. I kept the whole conversation, but without my brain I can't summarize it.")) { Panel = Where(Say, []) };
            string Count(int n, string one, string many) => n == 0 ? "" : n == 1 ? one : $"{n} {many}";
            var counts = new[] { Count(notes.Decisions.Count, Say("uma decisão", "one decision"), Say("decisões", "decisions")), Count(notes.Tasks.Count, Say("uma tarefa", "one task"), Say("tarefas", "tasks")), Count(notes.Risks.Count, Say("um risco", "one risk"), Say("riscos", "risks")) }.Where(x => x.Length > 0).ToArray();
            var found = counts.Length == 0 ? "" : counts.Length == 1 ? counts[0] : string.Join(", ", counts[..^1]) + Say(" e ", " and ") + counts[^1];
            var rows = new List<Row>(); rows.AddRange(notes.Decisions.Select(d => new Row(d, Say("decisão", "decision")))); rows.AddRange(notes.Tasks.Select(t => new Row(t.What, t.Who.Length > 0 ? t.Who : Say("sem dono", "unassigned"), t.When.Length > 0 ? t.When : null, t.Who.Length == 0 ? Level.Warn : null)));
            rows.AddRange(notes.Risks.Select(r => new Row(r, Say("risco", "risk"), null, Level.Warn))); rows.AddRange(notes.Open.Select(o => new Row(o, Say("em aberto", "open"))));
            var recall = notes.Summary + "\n" + string.Join("\n", rows.Select(r => $"- {r.Value}: {r.Label}{(r.Detail is null ? "" : ", " + r.Detail)}"));
            return new(true, Say("Ata pronta. ", "The minutes are ready. ") + notes.Summary + (found.Length > 0 ? Say($" Anotei {found}.", $" I noted {found}.") : "")) { Panel = Where(Say, rows), Recall = recall };
        }

        private Panel Where(Func<string, string, string> say, IReadOnlyList<Row> rows) => new("minutes", say("Ata", "Minutes") + (_title.Length > 0 ? ": " + _title : ""), [new RowsBlock([.. rows.Take(12)]), new TextBlock(say("Confira antes de enviar. Para ver tudo: “abre a ata”.", "Check before sending. To see it all: “open the minutes”."))]) { Source = _file, Updated = $"{_clock.GetLocalNow():HH:mm}" };
    }
}
