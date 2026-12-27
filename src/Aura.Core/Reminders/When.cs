using System.Text.RegularExpressions;
using Aura.Core.Diagrams;
using Aura.Core.Intents;

namespace Aura.Core.Reminders;

/// <summary>Em que dias se repete: dias da semana (um bit por dia, domingo é o primeiro), dias úteis, ou um dia do mês.</summary>
public sealed record Repeat(int Days = 0, bool Workdays = false, int MonthDay = 0)
{
    public string Code => Workdays ? "u" : MonthDay > 0 ? $"m{MonthDay}" : $"d{Days}";
    public static Repeat? Read(string? code) => code is not { Length: > 0 } ? null : code == "u" ? new(Workdays: true) : int.TryParse(code[1..], out var n) ? code[0] == 'm' ? new(MonthDay: n) : new(n) : null;

    /// <summary>A próxima vez depois de <paramref name="after"/>. Dia 31 vira o último dia nos meses curtos.</summary>
    public DateTime Next(TimeSpan clock, DateTime after)
    {
        for (var d = after.Date; ; d = d.AddDays(1))
            if (d + clock > after && (Workdays ? Diagrams.Workdays.Is(DateOnly.FromDateTime(d)) : MonthDay > 0 ? d.Day == Math.Min(MonthDay, DateTime.DaysInMonth(d.Year, d.Month)) : Days == 0 || (Days >> (int)d.DayOfWeek & 1) == 1)) return d + clock;
    }

    private static readonly string[] Week = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"], English = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    public string Spoken(string language)
    {
        if (Workdays) return Lang.Pick(language, "todo dia útil", "every workday"); if (MonthDay > 0) return Lang.Pick(language, $"todo dia {MonthDay}", $"every month on day {MonthDay}"); if (Days == 127) return Lang.Pick(language, "todo dia", "every day");
        var names = Enumerable.Range(0, 7).Where(i => (Days >> i & 1) == 1).Select(i => Lang.Pick(language, Week[i], English[i])).ToArray(); var list = names.Length == 1 ? names[0] : string.Join(", ", names[..^1]) + Lang.Pick(language, " e ", " and ") + names[^1];
        return Lang.Pick(language, Days is 1 or 64 or 65 ? "todo " : "toda ", "every ") + list;
    }
}

/// <summary>O que deu para entender de "me lembra de ligar para o João amanhã às três".</summary>
/// <param name="At">Nulo quando falta a hora, ou ela já passou.</param>
/// <param name="Clock">A hora dita, sem saber o dia. Serve para achar "o lembrete das nove".</param>
/// <param name="Sure">Falso se "às três" pode ser de manhã ou de tarde.</param>
public sealed record When(string Text, DateTime? At, Repeat? Every, TimeSpan? Clock, bool Sure, DateOnly? Day, bool Past, bool Unknown, TimeSpan? Length)
{
    /// <summary>Alguma coisa sobre tempo foi dita.</summary>
    public bool Timed => At is not null || Clock is not null || Day is not null || Every is not null || Past;
}

/// <summary>
/// Lê horário e dia falados, em português e inglês, e separa o assunto com as palavras da pessoa.
/// A conta é sempre feita aqui: o modelo de linguagem nunca escolhe o horário.
/// </summary>
public static partial class SpokenWhen
{
    private const string Unit = "(?:uma?|dois|duas|tres|quatro|cinco|seis|sete|oito|nove|one|two|three|four|five|six|seven|eight|nine)";
    private const string Teen = "(?:dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen)";
    private const string Tens = $"(?:(?:vinte|trinta|quarenta|cinquenta|sessenta|noventa)(?: e {Unit})?|(?:twenty|thirty|forty|fifty|sixty|ninety)(?: {Unit})?)";
    private const string Number = $@"(?:\d{{1,3}}|{Teen}|{Tens}|{Unit})", Minute = $@"(?:\d{{1,2}}|{Teen}|{Tens}|{Unit})", Hour = $@"(?:\d{{1,2}}|zero|vinte(?: e (?:uma|duas|tres))?|{Teen}|{Unit})";
    private const string Part = "(?: (?:da|de|a|in the|at) (?<p>manha|tarde|noite|madrugada|morning|afternoon|evening|night)| (?<p>am|pm|a m|p m))?";
    private const string Weekday = "(?:domingo|segunda|terca|quarta|quinta|sexta|sabado|sunday|monday|tuesday|wednesday|thursday|friday|saturday)";
    private const string Month = "(?:janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro|january|february|march|april|may|june|july|august|september|october|november|december)";
    private const string L = "(?<![^ ])", R = "(?![^ ])";
    internal const string Things = "(?:lembretes?|alarmes?|despertador(?:es)?|timers?|cronometros?|temporizador(?:es)?|avisos?|reminders?|alarms?)";
    internal const string Lead = $@"(?:me (?:lembr|avis|alert|acord)\w*|(?:lembr|avis|acord)\w* me|(?:cri|coloc|bot|marc|adicion|agend|faz|faca|poe|ponha|por|program|quero|lig|inici|set|start|create|add|make)\w* (?:(?:um|uma|o|a|an|novo|new|me|the) )*{Things}|remind me|wake me(?: up)?|nao (?:posso|quero|devo|me deixa|me deixe) (?:me )?esquecer|don t let me forget|^lembr[ae](?= (?:de|da|do|das|dos) )|^(?:(?:um|uma|a|an) )?{Things})(?: (?:ai|aqui|please|por favor))?";

    private static readonly HashSet<string> Before = ["de", "da", "do", "das", "dos", "que", "para", "pra", "pro", "e", "a", "o", "as", "os", "to", "about", "that", "of", "the", "for", "sobre", "and", "com", "ai", "no", "na", "em"], After = ["de", "da", "do", "das", "dos", "que", "para", "pra", "pro", "e", "a", "o", "as", "os", "to", "at", "on", "of", "no", "na", "em", "and", "la", "por", "favor", "please", "in"];

    public static When Read(string said, DateTime now)
    {
        var words = Regex.Matches(said, @"[\p{L}\p{M}\p{Nd}]+"); var t = words.Select(w => IntentRouter.Plain(w.Value)).ToArray(); if (t.Length > 0 && t[0] is "aura" or "jarvis") t[0] = "|";
        (int From, int To) Span(Match m) { var line = string.Join(' ', t); var from = line.AsSpan(0, m.Index).Count(' '); return (from, from + m.Value.AsSpan().Count(' ')); }
        void Used(Match m) { var (a, b) = Span(m); for (var i = a; i <= b; i++) t[i] = "|"; }
        Match? Find(Regex r) => r.Match(string.Join(' ', t)) is { Success: true } m ? m : null;

        var lead = Find(Leads()); var begins = 0; var timer = false; var wakes = false;
        if (lead is not null) { begins = Span(lead).To + 1; timer = lead.Value.Contains("timer") || lead.Value.Contains("cronometro") || lead.Value.Contains("temporizador"); wakes = lead.Value.Contains("acord") || lead.Value.Contains("wake") || lead.Value.Contains("despertador") || lead.Value.Contains("alarm"); Used(lead); }

        // Um jeito de repetir que ela não sabe não pode virar um aviso só.
        var unknown = Find(Cadence()) is not null;
        Repeat? every = null;
        if (Find(Monthly()) is { } month && SpokenNumber.In(month.Groups["n"].Value) is >= 1 and <= 31 and var on) { every = new(MonthDay: on); Used(month); }
        else if (Find(Working()) is { } working) { every = new(Workdays: true); Used(working); }
        else if (Find(Weekly()) is { } weekly) { every = new(Regex.Matches(weekly.Value, Weekday).Aggregate(0, (bits, w) => bits | 1 << WeekdayOf(w.Value))); Used(weekly); }
        else if (Find(Daily()) is { } daily) { every = new(127); Used(daily); }

        var early = 0; if (Find(Earlier()) is { } sooner) { early = Minutes(sooner); Used(sooner); }
        TimeSpan? wait = null; DateOnly? day = null; var today = DateOnly.FromDateTime(now);
        if (Find(timer ? Lasting() : Later()) is { } later)
        {
            if (Regex.IsMatch(later.Groups["u"].Value, "^(?:dia|day)")) day = today.AddDays(Count(later)); else if (Regex.IsMatch(later.Groups["u"].Value, "^(?:semana|week)")) day = today.AddDays(7 * Count(later)); else wait = later.Groups["u"].Value.StartsWith("seg", StringComparison.Ordinal) || later.Groups["u"].Value.StartsWith("sec", StringComparison.Ordinal) ? TimeSpan.FromSeconds(Count(later)) : TimeSpan.FromMinutes(Minutes(later));
            Used(later);
        }

        int? hour = null; var minute = 0; var part = ""; var plain = false;                 // plain: hora dita de um jeito que não deixa dúvida
        if (wait is null)
        {
            if (Find(To()) is { } to && Of(to.Groups["h"].Value) is { } next && SpokenNumber.In(to.Groups["m"].Value) is >= 1 and <= 59 and var missing) { hour = next == 0 ? 23 : next == 1 ? 12 : next - 1; minute = 60 - missing; part = to.Groups["p"].Value; Used(to); }
            else if (Find(Middle()) is { } middle) { hour = middle.Groups["n"].Success ? 12 : 0; plain = true; minute = MinuteOf(middle.Groups["m"].Value); Used(middle); }
            else
            {
                Match? best = null; var most = 0;
                for (var m = Clocks().Match(string.Join(' ', t)); m.Success; m = Clocks().Match(string.Join(' ', t), m.Index + 1))
                {
                    var (a, b) = Span(m); if (Of(m.Groups["h"].Value) is not { } h || h > 24 || MinuteOf(m.Groups["m"].Value) > 59) continue;
                    var word = m.Groups["l"].Value; var colon = m.Groups["c"].Success && said[words[b - (m.Groups["p"].Success ? m.Groups["p"].Value.Count(' ') + 1 : 0)].Index - 1] is ':';
                    if (m.Groups["c"].Success && !colon && word is "" or "a" && !m.Groups["g"].Success) continue;
                    if (word == "a" && h != 1) continue;
                    var clear = m.Groups["g"].Success || m.Groups["o"].Success || m.Groups["p"].Success || colon;
                    if (word.Length == 0 && (!clear || a > 0 && t[a - 1] is "de" or "por" or "em" or "durante" or "in" or "for" or "cada" or "of")) continue;
                    var score = 1 + (clear ? 3 : 0) + (word is "das" or "a" or "" ? 0 : 1) + (words[a].Value.StartsWith('à') || words[a].Value.StartsWith('À') ? 4 : 0); if (score >= most) { most = score; best = m; }
                }
                if (best is not null) { hour = Of(best.Groups["h"].Value) % 24; minute = MinuteOf(best.Groups["m"].Value); part = best.Groups["p"].Value; plain = best.Groups["h"].Value.StartsWith('0'); Used(best); }
            }
        }

        // "Às nove e às dezoito" são dois lembretes: marcar só um seria um engano calado.
        if (hour is not null && Find(Second()) is not null) unknown = true;

        if (day is null && every is null)
        {
            if (Slashed() is { } slash) day = slash;
            else if (Find(DayOf()) is { } date && SpokenDate.In(date.Value.Replace("tonight", "today"), today) is { } found) { day = found; if (date.Value.EndsWith("tonight", StringComparison.Ordinal)) part = "night"; Used(date); }
        }
        if (part.Length == 0 && Find(PartOfDay()) is { } when) { part = when.Groups["p"].Value; Used(when); }
        part = part.Replace(" ", "") switch { "manha" or "morning" or "am" => "m", "tarde" or "afternoon" => "t", "noite" or "evening" or "night" => "n", "madrugada" => "d", "pm" => "t", _ => "" };

        var text = Rest(begins, t.Length); if (text.Length == 0) text = Rest(0, begins); if (text.Length > 160) text = text[..160].TrimEnd();
        if (wait is { } length) return new(text, now + length - TimeSpan.FromMinutes(early), null, null, true, null, false, unknown, length);
        // "Amanhã de manhã", sem hora: uma hora comum, que ela sempre repete em voz alta.
        if (hour is null && part is "m" or "t" or "n" && (day is not null || every is not null)) { hour = part == "m" ? 9 : part == "t" ? 14 : 20; plain = true; }
        if (hour is not { } said24) return new(text, null, every, null, false, day, false, unknown, null);

        int[] options = part switch
        {
            "t" => [said24 is >= 1 and <= 11 ? said24 + 12 : said24], "n" => [said24 == 12 ? 0 : said24 is >= 1 and <= 11 ? said24 + 12 : said24], "m" or "d" => [said24 == 12 ? 0 : said24],
            _ => plain || said24 is 0 or >= 12 || wakes ? [said24] : said24 >= 7 ? [said24, said24 + 12] : [said24 + 12],
        };
        var clock = new TimeSpan(options[0], minute, 0); var sure = options.Length == 1 && (part.Length > 0 || plain || said24 is 0 or >= 12); var sooner_ = TimeSpan.FromMinutes(early);
        When Done(DateTime? at, bool past = false) => new(text, at, every, new(said24, minute, 0), sure, day, past, unknown, null);
        if (every is not null) { var before = clock - sooner_; return Done(every.Next(before < TimeSpan.Zero ? before + TimeSpan.FromDays(1) : before, now)); }
        if (day is { } fixedDay && fixedDay != today) return Done(fixedDay.ToDateTime(TimeOnly.MinValue) + clock - sooner_) is { At: { } far } ok && far > now ? ok : Done(null, true);
        foreach (var h in options) if (now.Date.AddHours(h).AddMinutes(minute) - sooner_ is var at && at > now) return Done(at);
        // Meia-noite "de hoje" é a que vem.
        if (day is null || said24 == 0 && part != "d") return Done(now.Date.AddDays(1) + clock - sooner_);
        return Done(null, true);

        int WeekdayOf(string w) => (int)SpokenDate.In(w, new DateOnly(2026, 12, 26))!.Value.DayOfWeek;
        DateOnly? Slashed()
        {
            for (var i = 0; i + 1 < words.Count; i++)
                if (t[i] != "|" && t[i + 1] != "|" && said[words[i].Index + words[i].Length] == '/' && int.TryParse(t[i], out var d) && int.TryParse(t[i + 1], out var m) && m is >= 1 and <= 12 && d >= 1)
                { var y = today.Year; if (d > DateTime.DaysInMonth(y, m)) return null; var date = new DateOnly(y, m, d); if (date < today) { if (d > DateTime.DaysInMonth(y + 1, m)) return null; date = new(y + 1, m, d); } t[i] = t[i + 1] = "|"; if (i > 0 && t[i - 1] == "dia") t[i - 1] = "|"; return date; }
            return null;
        }
        string Rest(int from, int to)
        {
            var keep = Enumerable.Range(from, Math.Max(0, to - from)).Where(i => t[i] != "|").ToList();
            while (keep.Count > 0 && Before.Contains(t[keep[0]])) keep.RemoveAt(0); while (keep.Count > 0 && After.Contains(t[keep[^1]])) keep.RemoveAt(keep.Count - 1);
            var s = ""; for (var k = 0; k < keep.Count; k++) { var w = words[keep[k]]; var end = k + 1 < keep.Count && keep[k + 1] == keep[k] + 1 ? words[keep[k + 1]].Index : w.Index + w.Length; s += said[w.Index..end]; if (end == w.Index + w.Length && k + 1 < keep.Count) s += " "; }
            return s.Trim();
        }
    }

    /// <summary>A frase é só um horário: "às nove", "amanhã às dez e meia", "daqui a uma hora".</summary>
    public static bool Only(string said) => Read(said, Any) is { Timed: true, Text: "", Unknown: false };
    public static bool Timed(string said) => Read(said, Any) is { Timed: true } or { Unknown: true };
    private static readonly DateTime Any = new(2026, 12, 26, 12, 0, 0);

    private static int? Of(string hour) => hour == "zero" ? 0 : SpokenNumber.In(hour);
    private static int MinuteOf(string m) => m.Length == 0 ? 0 : m == "meia" ? 30 : SpokenNumber.In(m) ?? 99;
    private static int Count(Match m) => m.Groups["n"].Value is "a" or "an" ? 1 : int.TryParse(m.Groups["n"].Value, out var n) ? n : SpokenNumber.In(m.Groups["n"].Value) ?? 1;
    private static int Minutes(Match m)
    {
        if (m.Groups["half"].Success) return 30; var hours = Regex.IsMatch(m.Groups["u"].Value, "^h"); var n = Count(m) * (hours ? 60 : 1);
        return hours && m.Groups["x"].Success ? n + MinuteOf(m.Groups["x"].Value) : n;
    }

    /// <summary>"amanhã às nove da manhã", "segunda-feira, dia 28, às três da tarde".</summary>
    public static string Spoken(DateTime at, DateTime now, string language, bool day = true)
    {
        if (language == Lang.English) { var en = System.Globalization.CultureInfo.InvariantCulture; return (day ? at.Date == now.Date ? "today " : at.Date == now.Date.AddDays(1) ? "tomorrow " : at.ToString("'on' dddd, MMMM d, ", en) : "") + "at " + at.ToString(at.Minute == 0 ? "h tt" : "h:mm tt", en); }
        string[] names = ["", "uma", "duas", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze"]; var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        var h = at.Hour; var twelve = h % 12 == 0 ? 12 : h % 12; var minutes = at.Minute == 0 ? "" : at.Minute == 30 ? " e meia" : $" e {at.Minute}";
        var clock = h == 12 && at.Minute is 0 or 30 ? "ao meio-dia" + minutes : h == 0 ? "à meia-noite" + minutes : (twelve == 1 ? "à " : "às ") + names[twelve] + minutes + (h < 5 ? " da madrugada" : h < 12 ? " da manhã" : h < 19 ? " da tarde" : " da noite");
        return (!day ? "" : at.Date == now.Date ? "hoje " : at.Date == now.Date.AddDays(1) ? "amanhã " : at.Date < now.Date.AddDays(7) && at.Date > now.Date ? at.ToString("dddd, 'dia' d, ", pt) : at.ToString("d 'de' MMMM", pt) + (at.Year == now.Year || at < now.AddMonths(6) ? "" : $" de {at.Year}") + ", ") + clock;
    }

    [GeneratedRegex(L + Lead + R)] private static partial Regex Leads();
    [GeneratedRegex($@"{L}(?:a cada|de hora em hora|de {Number} em {Number} (?:minutos|horas|dias|semanas)|every (?:{Number} )?(?:minutes?|hours?|other)|dia sim dia nao|toda hora|todo ano|todos os anos){R}")] private static partial Regex Cadence();
    [GeneratedRegex($@"{L}(?:todo (?:dia|mes(?: no)? dia)|todos os meses no dia) (?<n>{Minute}){R}(?! (?:horas?|h|da|de|e)\b)(?: (?:do|de cada) mes)?{R}")] private static partial Regex Monthly();
    [GeneratedRegex($@"{L}(?:(?:em |nos )?(?:todo dia util|todos os dias uteis|dias uteis)|(?:toda semana )?de segunda(?: feira)? a sexta(?: feira)?|(?:on |every )?(?:weekdays?|work ?days?)){R}")] private static partial Regex Working();
    [GeneratedRegex($@"{L}(?:(?:tod[ao]s?(?: [ao]s)?|every) {Weekday}s?(?: feiras?)?|(?:[an]s|aos|nos|on) (?:domingos|segundas|tercas|quartas|quintas|sextas|sabados|(?:sun|mon|tues|wednes|thurs|fri|satur)days)(?: feiras)?)(?:(?: e| and)?(?: (?:tod[ao]|[an]s|aos|nos|every))? {Weekday}s?(?: feiras?)?)*{R}")] private static partial Regex Weekly();
    [GeneratedRegex($@"{L}(?:tod(?:o|os os) dias?|diariamente|every ?day|tod(?:a|as as) (?<p>manhas?|tardes?|noites?)|every (?:morning|night)){R}")] private static partial Regex Daily();
    [GeneratedRegex($@"{L}(?:(?<half>meia hora|half an hour)|(?<n>{Number}) (?<u>minutos?|horas?|minutes?|hours?)) (?:antes|before){R}")] private static partial Regex Earlier();
    private const string Amount = $@"(?:(?<half>meia hora|half an hour)|(?<n>{Number}|an?) (?<u>segundos?|seconds?|minutos?|min|horas?|dias?|semanas?|minutes?|hours?|days?|weeks?)(?: e (?<x>meia|{Minute})(?: minutos?)?)?)";
    [GeneratedRegex($@"{L}(?:daqui (?:a |ha )?(?:uns |umas )?|dentro de |de aqui a |em |in |(?:por )?mais ){Amount}{R}")] private static partial Regex Later();
    [GeneratedRegex($@"{L}(?:daqui a |para |pra |de |em |in |for )?{Amount}{R}")] private static partial Regex Lasting();
    [GeneratedRegex($@"{L}(?:as |faltando )?(?<m>{Minute}) (?:minutos )?(?:pras|pra|para as|para a|to) (?<h>{Hour})(?: horas?)?{Part}{R}(?! (?:minut|dia))")] private static partial Regex To();
    [GeneratedRegex($@"{L}(?:ao |a |as |at |das? |do |pro |para o |para a )?(?:(?<n>meio dia|noon)|(?<z>meia noite|midnight))(?: e (?<m>meia|{Minute}))?{R}")] private static partial Regex Middle();
    [GeneratedRegex($@"{L}(?:(?:la )?(?<l>as|pras|pelas|por volta das|a partir das|para as|ate as|das|at|by|a) )?(?:(?<h>\d{{1,2}})(?<g>h)(?<m>\d{{2}})?|(?<h>{Hour}))(?<o> (?:horas?|h|hs|hrs|o clock))?(?: (?<c>)(?<m>[0-5]\d)| e (?<m>meia|{Minute})(?: minutos?)?)?(?: em ponto)?{Part}{R}(?! (?:minutos?|dias?|semanas?|minutes?|days?)(?![^ ]))")] private static partial Regex Clocks();
    [GeneratedRegex($@"(?:\| (?:e|and) (?:as|a|at) {Hour}|{L}(?:as|a|at) {Hour}(?: horas?)? (?:e|and) \|){R}")] private static partial Regex Second();
    [GeneratedRegex($@"{L}(?:(?:para |pra |de )?(?:depois de amanha|amanha|hoje|(?:the )?day after tomorrow|tomorrow|today|tonight)|(?:(?:n?a|n?o|n?est[ae]|proxim[ao]|on|next|this) )+{Weekday}(?: feira)?(?: que vem)?(?! (?:entrega|vez|etapa|fase|parte|sprint|versao|reuniao|rodada|via|semana|quinzena|opcao))|{Weekday} (?:feira(?: que vem)?|que vem)|{Weekday}(?= \||$)|(?:(?:no|em|on|the|para o|pro) )*dia {Minute}(?: de {Month}(?: de 20\d\d)?)?|(?:(?:em|on|no) )?{Minute}o? de {Month}(?: de 20\d\d)?|(?:on )?{Month} {Minute}){R}")] private static partial Regex DayOf();
    [GeneratedRegex($@"{L}(?:de|a|pela|nesta|esta|hoje a|in the|this|at) (?<p>manha|tarde|noite|madrugada|morning|afternoon|evening|night){R}")] private static partial Regex PartOfDay();
}
