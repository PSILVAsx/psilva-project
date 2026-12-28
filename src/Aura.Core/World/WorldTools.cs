using System.Globalization;
using System.Text.Json;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;

namespace Aura.Core.World;

/// <summary>O lugar de referência da pessoa. Fica só no computador e só existe se ela contar.</summary>
public interface IHome { Place? Current { get; } void Save(Place place); void Forget(); }

/// <summary>O mapa e o mundo por voz: achar lugares, o que há por perto, rotas, tempo e terremotos. Só leitura.</summary>
public sealed partial class WorldTools(Atlas atlas, IDisplay display, IHome home, Choices choices, TimeProvider clock)
{
    private Place? _here;                 // o último lugar mostrado: é o "aqui" e o "daí"
    private IReadOnlyList<Place> _listed = [];

    private static readonly string[] Home = ["casa", "minha casa", "mim", "home", "my home", "my house", "me", "mi casa"];
    private static readonly string[] Here = ["aqui", "daqui", "aqui perto", "la", "dai", "ali", "esse lugar", "this place", "here", "there", "that place"];

    public IEnumerable<ITool> Create()
    {
        yield return Net("map.show", "mostrar um lugar no mapa ou o globo inteiro; use quando perguntarem onde fica algo", [Sites.Places], [new("place", "nome do lugar ou endereço, com a cidade se souber; sem ele, o globo") { MaxLength = 120 }], async (c, ct) =>
        {
            if (c.Text("place") is not { } said)
            {
                display.Send(new MapMessage("show") { View = "satellite" }); return new(true, c.Say("Aqui está o mundo. Diga um lugar.", "Here's the world. Name a place."));
            }
            if (await Resolve(said, c, ct) is not { } p) return Unknown(c, said);
            Show(p); return new(true, p.Area.Length > 0 ? c.Say($"{p.Name} fica em {p.Area}.", $"{p.Name} is in {p.Area}.") : p.Name + ".");
        });

        yield return Net("map.near", "achar farmácia, mercado, restaurante, posto ou outro lugar por perto", [Sites.Places], [new("what", "o que procurar") { Required = true, MaxLength = 60 }, new("place", "perto de onde; sem ele, perto da casa da pessoa") { MaxLength = 120 }], async (c, ct) =>
        {
            var what = c.Text("what")!; var near = c.Text("place") ?? (home.Current is null && _here is not null ? "aqui" : "casa");
            if (await Resolve(near, c, ct) is not { } center) return Unknown(c, near);
            var tag = Atlas.Tag(what); var found = tag is not null ? await atlas.NearAsync(tag, center, c.Language, ct) : [];
            if (found.Count == 0) found = await atlas.FindAsync(what, center, c.Language, ct, within: 15);
            found = [.. found.Where(p => p.DistanceTo(center) < 30).OrderBy(p => p.DistanceTo(center)).DistinctBy(p => (p.Name, Math.Round(p.DistanceTo(center), 1))).Take(6)];
            if (found.Count == 0) return new(false, c.Say($"Não achei {what} perto de {Short(center, c)} no mapa aberto. Pode existir e ainda não estar cadastrado.", $"I found no {what} near {Short(center, c)} on the open map. It may exist but not be registered yet."));
            _listed = found; _here = center;
            choices.Offer([.. found.Select(p => new Choices.Item(p.Name, x => { Show(p); return new(true, x.Say($"{p.Name}, a {Far(center.DistanceTo(p), "pt")}.", $"{p.Name}, {Far(center.DistanceTo(p), "en")} away.")); }))]);
            display.Send(new MapMessage("show") { Center = [center.Lon, center.Lat], View = "streets", Pins = [new(0, Short(center, c), center.Lon, center.Lat), .. found.Select((p, i) => new MapPin(i + 1, p.Name, p.Lon, p.Lat))] });
            var first = found[0];
            return new(true, found.Count == 1 ? c.Say($"Achei {first.Name}, a {Far(center.DistanceTo(first), "pt")}.", $"I found {first.Name}, {Far(center.DistanceTo(first), "en")} away.")
                : c.Say($"Achei {found.Count}. O mais perto é {first.Name}, a {Far(center.DistanceTo(first), "pt")}. Se quiser a rota, diga: rota até o primeiro.", $"I found {found.Count}. The closest is {first.Name}, {Far(center.DistanceTo(first), "en")} away. For directions, say: route to the first one."))
            {
                Panel = new("places", c.Say($"{Title(what)} perto de {Short(center, c)}", $"{Title(what)} near {Short(center, c)}"), [new RowsBlock([.. found.Select((p, i) => new Row($"{i + 1}. {p.Name}", Far(center.DistanceTo(p), c.Language), p.Area))])])
                { Source = c.Say("OpenStreetMap, em linha reta", "OpenStreetMap, straight line"), Updated = Now(c) },
            };
        });

        yield return Net("map.route", "traçar a rota de carro até um lugar, com distância e tempo", [Sites.Places, Sites.Routes], [new("to", "destino") { Required = true, MaxLength = 120 }, new("from", "saída; sem ele, a casa da pessoa") { MaxLength = 120 }], async (c, ct) =>
        {
            var to = await Resolve(c.Text("to")!, c, ct); if (to is null) return Unknown(c, c.Text("to")!);
            var start = c.Text("from") ?? "casa"; var from = await Resolve(start, c, ct); if (from is null) return Unknown(c, start);
            if (await atlas.RouteAsync(from, to, ct) is not { } r) return new(false, c.Say($"Não achei caminho de carro até {to.Name}.", $"I couldn't find a way to drive to {to.Name}."));
            _here = to;
            display.Send(new MapMessage("show") { View = "streets", Route = r.Line, Pins = [new(0, Short(from, c), from.Lon, from.Lat), new(1, to.Name, to.Lon, to.Lat)] });
            return new(true, c.Say($"São {Far(r.Kilometers, "pt")} até {to.Name}, cerca de {Lasts(r.Time, "pt")} de carro, sem contar o trânsito.", $"It's {Far(r.Kilometers, "en")} to {to.Name}, about {Lasts(r.Time, "en")} by car, not counting traffic."))
            {
                Panel = new("route", c.Say($"Até {to.Name}", $"To {to.Name}"), [new NumberBlock(Lasts(r.Time, c.Language), c.Say("de carro, sem trânsito", "by car, no traffic")), new RowsBlock([new(c.Say("Distância", "Distance"), Far(r.Kilometers, c.Language)), new(c.Say("Saída", "From"), Short(from, c)), new(c.Say("Chegada", "To"), Detail: to.Full)])])
                { Source = "OpenStreetMap, OSRM", Updated = Now(c) },
            };
        });

        yield return Net("map.quakes", "mostrar no globo os terremotos das últimas 24 horas", [Sites.Quakes], [], async (c, ct) =>
        {
            var all = await atlas.QuakesAsync(ct); if (all.Count == 0) return new(true, c.Say("Nenhum terremoto de magnitude quatro e meio ou mais nas últimas 24 horas.", "No earthquakes of magnitude 4.5 or higher in the last 24 hours."));
            display.Send(new MapMessage("show") { View = "satellite", Center = [all[0].Lon, all[0].Lat], Quakes = [.. all.Take(60).Select(q => new[] { q.Lon, q.Lat, q.Magnitude })] });
            var strong = all[0]; var culture = Lang.Culture(c.Language);
            return new(true, c.Say($"Foram {all.Count} nas últimas 24 horas, de magnitude quatro e meio para cima. O mais forte teve magnitude {strong.Magnitude.ToString("0.0", culture)}.", $"There were {all.Count} in the last 24 hours, magnitude 4.5 and up. The strongest was {strong.Magnitude.ToString("0.0", culture)}."))
            {
                Panel = new("quakes", c.Say("Terremotos em 24 horas", "Earthquakes in 24 hours"), [new RowsBlock([.. all.Take(6).Select(q => new Row(q.Where, q.Magnitude.ToString("0.0", culture), q.At.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture), q.Magnitude >= 6 ? Level.Critical : q.Magnitude >= 5 ? Level.Warn : null))])]) { Source = "USGS", Updated = Now(c) },
            };
        });

        yield return Net("weather.now", "dizer a previsão do tempo, quando falarem de chuva, sol, frio ou calor", [Sites.Places, Sites.Weather], [new("place", "cidade; sem ele, a da pessoa") { MaxLength = 120 }, new("day", "qual dia") { Allowed = ["today", "tomorrow", "after", "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"] }], async (c, ct) =>
        {
            var said = c.Text("place") ?? "casa"; if (await Resolve(said, c, ct) is not { } p) return Unknown(c, said);
            var w = await atlas.WeatherAsync(p, ct); var at = c.Text("day") switch { null or "today" => 0, "tomorrow" => 1, "after" => 2, var name => w.Days.ToList().FindIndex(x => x.Date.DayOfWeek.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)) };
            if (at < 0 || at >= w.Days.Count) return new(false, c.Say("Só vejo a previsão dos próximos sete dias.", "I can only see the next seven days.")); var tomorrow = at > 0; var d = w.Days[at]; var culture = Lang.Culture(c.Language); var place = Short(p, c);
            var rain = d.Rain >= 50 ? c.Say($" Leve guarda-chuva: a chance de chuva é de {d.Rain}%.", $" Take an umbrella: there's a {d.Rain}% chance of rain.") : d.Rain >= 20 ? c.Say($" Chance de chuva de {d.Rain}%.", $" {d.Rain}% chance of rain.") : c.Say(" Quase sem chance de chuva.", " Almost no chance of rain.");
            return new(true, (tomorrow ? c.Say($"{(at == 1 ? "Amanhã" : Title(d.Date.ToString("dddd", culture)))} em {place}, {Sky.Say(d.Code, "pt")}, entre {d.Min:0} e {d.Max:0} graus.", $"{(at == 1 ? "Tomorrow" : d.Date.ToString("dddd", culture))} in {place}, {Sky.Say(d.Code, "en")}, between {d.Min:0} and {d.Max:0} degrees.")
                : c.Say($"Em {place} faz {w.Now:0} graus agora, com {Sky.Say(w.Code, "pt")}. Hoje vai de {d.Min:0} a {d.Max:0}.", $"It's {w.Now:0} degrees in {place} right now, {Sky.Say(w.Code, "en")}. Today ranges from {d.Min:0} to {d.Max:0}.")) + rain)
            {
                Panel = new("weather", c.Say($"Tempo em {place}", $"Weather in {place}"), [new NumberBlock($"{w.Now:0}°", c.Say($"{Sky.Say(w.Code, "pt")}, sensação de {w.Feels:0}°", $"{Sky.Say(w.Code, "en")}, feels like {w.Feels:0}°")),
                    new WeekBlock([.. w.Days.Select(x => new WeekDay(x.Date.ToString("dddd", culture), x.Min, x.Max, x.Rain, Sky.Kind(x.Code), c.Say($"{Sky.Say(x.Code, "pt")}, chuva {x.Rain}%", $"{Sky.Say(x.Code, "en")}, rain {x.Rain}%")))])]) { Source = "Open-Meteo", Updated = Now(c) },
            };
        });

        yield return Net("world.time", "dizer que horas são agora em outra cidade ou país, inclusive para saber se é tarde para ligar para lá", [Sites.Places, Sites.Weather], [new("place", "cidade ou país") { Required = true, MaxLength = 120 }], async (c, ct) =>
        {
            var said = c.Text("place")!; if (await Resolve(said, c, ct) is not { } p) return Unknown(c, said);
            var here = clock.GetLocalNow(); var there = clock.GetUtcNow().ToOffset(await atlas.OffsetAsync(p, ct)); var culture = Lang.Culture(c.Language); var gap = there.Offset - here.Offset; var hours = Math.Abs(gap.TotalHours).ToString("0.#", culture);
            var date = there.Date == here.Date ? "" : there.Date > here.Date ? c.Say(" de amanhã", " tomorrow") : c.Say(" de ontem", " yesterday"); var one = Math.Abs(gap.TotalHours) == 1;
            return new(true, c.Say($"Em {p.Name} {(there.Hour == 1 ? "é" : "são")} {there:HH:mm}{date}" + (gap == TimeSpan.Zero ? ", a mesma hora daqui." : $", {hours} hora{(one ? "" : "s")} {(gap > TimeSpan.Zero ? "à frente" : "atrás")}."), $"In {p.Name} it's {there.ToString("h:mm tt", culture)}{date}" + (gap == TimeSpan.Zero ? ", same as here." : $", {hours} hour{(one ? "" : "s")} {(gap > TimeSpan.Zero ? "ahead" : "behind")}.")))
            { Panel = new("clock", p.Name, [new NumberBlock(there.ToString(c.Say("HH:mm", "h:mm tt"), culture), there.ToString(c.Say("dddd, d 'de' MMMM", "dddd, MMMM d"), culture))]) { Source = "Open-Meteo", Updated = Now(c) } };
        });

        yield return new DelegateTool(new("map.view", "trocar entre satélite e ruas", Risk.Reversible) { Parameters = [new("view", "vista") { Required = true, Allowed = ["satellite", "streets"] }] }, c => { display.Send(new MapMessage("view") { View = c.Text("view") }); return new(true, "") { Chime = true }; });
        yield return new DelegateTool(new("map.zoom", "aproximar ou afastar o mapa", Risk.Reversible) { Parameters = [new("by", "passos", ParameterKind.Number) { Required = true, Min = -4, Max = 4 }] }, c => { display.Send(new MapMessage("zoom") { By = c.Number("by") }); return new(true, ""); });
        yield return new DelegateTool(new("map.close", "fechar o mapa", Risk.Reversible), _ => { display.Send(new MapMessage("close")); return new(true, ""); });
        yield return Net("map.home", "guardar onde a pessoa mora", [Sites.Places], [new("place", "endereço ou bairro e cidade") { Required = true, MaxLength = 120 }], async (c, ct) =>
        {
            var said = c.Text("place")!; if ((await atlas.FindAsync(said, null, c.Language, ct)).FirstOrDefault() is not { } p) return Unknown(c, said);
            home.Save(p); Show(p);
            return new(true, c.Say($"Guardei como sua casa: {p.Full}. Fica só neste computador. Se não for aí, diga de novo com o bairro e a cidade.", $"Saved as your home: {p.Full}. It stays on this computer. If that's wrong, say it again with the neighborhood and city."));
        });
        yield return new DelegateTool(new("map.forgetHome", "esquecer onde a pessoa mora", Risk.Reversible), c => { home.Forget(); return new(true, c.Say("Esqueci o seu endereço.", "I forgot your address.")) { ForgetsTalk = true }; });
    }

    /// <summary>O mapa com as câmeras públicas.</summary>
    public IEnumerable<ITool> Create(LiveCameras cameras, IOpener opener, Action connect, Action forget) => Create().Concat(Watching(cameras, opener, connect, forget));

    private static DelegateTool Net(string name, string description, string[] hosts, ToolParameter[] parameters, Func<ToolContext, CancellationToken, Task<ToolResult>> work) =>
        new(new(name, description, Risk.Network) { Hosts = hosts, Parameters = parameters, Timeout = TimeSpan.FromSeconds(30) }, async (c, ct) => await Online(c, () => work(c, ct), ct));

    /// <summary>Falha de rede vira uma frase clara, e nunca um dado inventado.</summary>
    internal static async Task<ToolResult> Online(ToolContext c, Func<Task<ToolResult>> work, CancellationToken cancellation)
    {
        try { return await work(); }
        catch (Exception e) when (!cancellation.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        { return new(false, c.Say("O serviço na internet não respondeu. Confira a conexão e tente de novo daqui a pouco.", "The online service didn't respond. Check the connection and try again shortly.")); }
    }

    private void Show(Place p) { _here = p; display.Send(new MapMessage("show") { Center = [p.Lon, p.Lat], Bounds = p.Bounds, Pins = [new(0, p.Name, p.Lon, p.Lat)] }); }

    private async Task<Place?> Resolve(string said, ToolContext c, CancellationToken ct)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(IntentRouter.Normalize(said), "^(?:(?:perto|proximo) )?(?:de|da|do|near) (?=.)", "");
        if (Home.Contains(s)) return home.Current;
        if (Here.Contains(s)) return _here ?? home.Current;
        // "o segundo", só logo depois de uma lista na tela.
        if (_listed.Count > 0 && SpokenNumber.Ordinal(s) is { } n) return n == -1 ? _listed[^1] : n <= _listed.Count ? _listed[n - 1] : null;
        return (await atlas.FindAsync(said, _here ?? home.Current, c.Language, ct)).FirstOrDefault();
    }

    private static ToolResult Unknown(ToolContext c, string said) => Home.Contains(IntentRouter.Normalize(said))
        ? new(false, c.Say("Ainda não sei onde você está. Diga: minha casa fica em, e o bairro com a cidade. Guardo só neste computador.", "I don't know where you are yet. Say: my home is in, then the neighborhood and city. I keep it on this computer only."))
        : new(false, c.Say($"Não achei {said} no mapa. Tente com a cidade junto.", $"I couldn't find {said} on the map. Try adding the city.")) { AskMind = c.Heard };

    private string Short(Place p, ToolContext c) => p == home.Current ? c.Say("casa", "home") : p.Name;
    private static string Title(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.InvariantCulture) + s[1..];
    private string Now(ToolContext c) => clock.GetLocalNow().ToString("HH:mm", Lang.Culture(c.Language));
    internal static string Far(double km, string language) => km < .95 ? $"{Math.Max(10, Math.Round(km * 100) * 10):0} m" : km.ToString(km < 10 ? "0.0" : "#,0", Lang.Culture(language)) + " km";
    internal static string Lasts(TimeSpan t, string language)
    {
        var m = Math.Max(1, (int)Math.Round(t.TotalMinutes)); var (h, r) = (m / 60, m % 60);
        return h == 0 ? Lang.Pick(language, $"{m} min", $"{m} min") : r == 0 ? $"{h} h" : $"{h} h {r} min";
    }
}
