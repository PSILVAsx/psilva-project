using System.Globalization;
using System.Text.Json;
using Aura.Core.Intents;

namespace Aura.Core.World;

/// <param name="Bounds">Oeste, sul, leste, norte; nulo para um ponto.</param>
public sealed record Place(string Name, string Area, double Lat, double Lon, string Kind, double[]? Bounds = null)
{
    public string Full => Area.Length == 0 ? Name : $"{Name}, {Area}";
    public double DistanceTo(Place o)
    {
        static double R(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(R(o.Lat - Lat) / 2), 2) + Math.Cos(R(Lat)) * Math.Cos(R(o.Lat)) * Math.Pow(Math.Sin(R(o.Lon - Lon) / 2), 2);
        return 12742 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
public sealed record Route(double Kilometers, TimeSpan Time, IReadOnlyList<double[]> Line);
public sealed record Quake(double Magnitude, string Where, DateTimeOffset At, double Lat, double Lon);
public sealed record Day(DateOnly Date, int Code, double Max, double Min, int Rain);
public sealed record Weather(double Now, double Feels, int Code, double Wind, int Humidity, IReadOnlyList<Day> Days);

/// <summary>Lugares, rotas, tempo e terremotos, de fontes abertas e gratuitas, sem chave nem cadastro.</summary>
public sealed class Atlas(IWeb web)
{
    private static string N(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

    /// <summary>Procura pelo nome. Com um ponto de referência, prefere o que está por perto, sem esconder o que é famoso.</summary>
    public async Task<IReadOnlyList<Place>> FindAsync(string name, Place? around, string language, CancellationToken cancellation, double? within = null)
    {
        var path = $"/api?q={Uri.EscapeDataString(name)}&limit=8";
        if (around is not null) path += $"&lat={N(around.Lat)}&lon={N(around.Lon)}" + (within is null ? "&zoom=6&location_bias_scale=0.7" : "&zoom=14&location_bias_scale=0.1");
        if (around is not null && within is { } km)
        {
            var (y, x) = (km / 111, km / (111 * Math.Max(.1, Math.Cos(around.Lat * Math.PI / 180))));
            path += $"&bbox={N(around.Lon - x)},{N(around.Lat - y)},{N(around.Lon + x)},{N(around.Lat + y)}";
        }
        return await AskAsync(path, language, cancellation);
    }

    /// <summary>O que há de um tipo (farmácia, posto) em volta de um ponto, do mais perto para o mais longe.</summary>
    public async Task<IReadOnlyList<Place>> NearAsync(string tag, Place around, string language, CancellationToken cancellation)
    {
        return await AskAsync($"/reverse?lat={N(around.Lat)}&lon={N(around.Lon)}&radius=10&limit=8&osm_tag={Uri.EscapeDataString(tag)}", language, cancellation);
    }

    // O serviço não fala português. Em português vale o nome do próprio lugar ("Cristo Redentor", "Lisboa");
    // se ele vier em outro alfabeto, como o de Tóquio, a versão em inglês é a que dá para ler em voz alta.
    private async Task<IReadOnlyList<Place>> AskAsync(string path, string language, CancellationToken cancellation)
    {
        if (language != Lang.English)
        {
            using var local = await web.GetAsync(Sites.Places, path + "&lang=default", cancellation);
            if (Places(local, language) is var found && (found.Count == 0 || Readable(found[0].Full))) return found;
        }
        using var json = await web.GetAsync(Sites.Places, path + "&lang=en", cancellation); return Places(json, language);
    }
    private static bool Readable(string s) => !s.Any(c => char.IsLetter(c) && c > '\u024F' && c is not (>= '\u1E00' and <= '\u1EFF'));

    /// <summary>De carro. O serviço não conhece o trânsito.</summary>
    public async Task<Route?> RouteAsync(Place from, Place to, CancellationToken cancellation)
    {
        using var json = await web.GetAsync(Sites.Routes, $"/route/v1/driving/{N(from.Lon)},{N(from.Lat)};{N(to.Lon)},{N(to.Lat)}?overview=simplified&geometries=geojson", cancellation);
        if (!json.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0) return null;
        var r = routes[0];
        return new(r.GetProperty("distance").GetDouble() / 1000, TimeSpan.FromSeconds(r.GetProperty("duration").GetDouble()), [.. r.GetProperty("geometry").GetProperty("coordinates").EnumerateArray().Select(p => new[] { p[0].GetDouble(), p[1].GetDouble() })]);
    }

    public async Task<IReadOnlyList<Quake>> QuakesAsync(CancellationToken cancellation)
    {
        using var json = await web.GetAsync(Sites.Quakes, "/earthquakes/feed/v1.0/summary/4.5_day.geojson", cancellation);
        return [.. json.RootElement.GetProperty("features").EnumerateArray().Where(f => f.GetProperty("properties").GetProperty("mag").ValueKind == JsonValueKind.Number).Select(f =>
        {
            var p = f.GetProperty("properties"); var c = f.GetProperty("geometry").GetProperty("coordinates");
            return new Quake(p.GetProperty("mag").GetDouble(), p.GetProperty("place").GetString() ?? "", DateTimeOffset.FromUnixTimeMilliseconds(p.GetProperty("time").GetInt64()), c[1].GetDouble(), c[0].GetDouble());
        }).OrderByDescending(q => q.Magnitude)];
    }

    /// <summary>Diferença para o horário universal naquele lugar, hoje, com horário de verão se houver.</summary>
    public async Task<TimeSpan> OffsetAsync(Place at, CancellationToken cancellation)
    {
        static string Rough(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        using var json = await web.GetAsync(Sites.Weather, $"/v1/forecast?latitude={Rough(at.Lat)}&longitude={Rough(at.Lon)}&current=is_day&timezone=auto&forecast_days=1", cancellation);
        return TimeSpan.FromSeconds(json.RootElement.GetProperty("utc_offset_seconds").GetInt32());
    }

    // Duas casas decimais bastam para o tempo e não entregam o endereço exato.
    public async Task<Weather> WeatherAsync(Place at, CancellationToken cancellation)
    {
        static string Rough(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        using var json = await web.GetAsync(Sites.Weather, $"/v1/forecast?latitude={Rough(at.Lat)}&longitude={Rough(at.Lon)}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=7", cancellation);
        var now = json.RootElement.GetProperty("current"); var d = json.RootElement.GetProperty("daily");
        double D(string name, int i) => d.GetProperty(name)[i] is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : 0;
        return new(now.GetProperty("temperature_2m").GetDouble(), now.GetProperty("apparent_temperature").GetDouble(), (int)now.GetProperty("weather_code").GetDouble(), now.GetProperty("wind_speed_10m").GetDouble(), (int)now.GetProperty("relative_humidity_2m").GetDouble(),
            [.. d.GetProperty("time").EnumerateArray().Select((t, i) => new Day(DateOnly.Parse(t.GetString()!, CultureInfo.InvariantCulture), (int)D("weather_code", i), D("temperature_2m_max", i), D("temperature_2m_min", i), (int)D("precipitation_probability_max", i)))]);
    }

    internal static IReadOnlyList<Place> Places(JsonDocument json, string language)
    {
        var found = new List<Place>();
        foreach (var f in json.RootElement.GetProperty("features").EnumerateArray())
        {
            var p = f.GetProperty("properties"); var at = f.GetProperty("geometry").GetProperty("coordinates");
            string T(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var street = T("housenumber") is { Length: > 0 } number && T("street").Length > 0 ? $"{T("street")}, {number}" : T("street");
            var name = T("name") is { Length: > 0 } n ? n : street; if (name.Length == 0) continue;
            string[] parts = [street, T("district"), T("city"), T("state"), Country(T("countrycode"), T("country"), language)];
            var area = string.Join(", ", parts.Where(x => x.Length > 0 && x != name).Distinct().TakeLast(street.Length > 0 && street != name ? 4 : 3));
            var bounds = p.TryGetProperty("extent", out var e) && e.GetArrayLength() == 4 ? new[] { e[0].GetDouble(), Math.Min(e[1].GetDouble(), e[3].GetDouble()), e[2].GetDouble(), Math.Max(e[1].GetDouble(), e[3].GetDouble()) } : null;
            found.Add(new(name, area, at[1].GetDouble(), at[0].GetDouble(), T("type"), bounds));
        }
        return found;
    }

    // O serviço responde em inglês; os países mais falados saem em português, os outros como vieram.
    private const string Portuguese = "AF Afeganistão|ZA África do Sul|AL Albânia|DE Alemanha|AO Angola|SA Arábia Saudita|DZ Argélia|AR Argentina|AM Armênia|AU Austrália|AT Áustria|BE Bélgica|BY Bielorrússia|BO Bolívia|BA Bósnia e Herzegovina|BR Brasil|BG Bulgária|CV Cabo Verde|CM Camarões|KH Camboja|CA Canadá|QA Catar|KZ Cazaquistão|CL Chile|CN China|CY Chipre|CO Colômbia|KP Coreia do Norte|KR Coreia do Sul|CI Costa do Marfim|CR Costa Rica|HR Croácia|CU Cuba|DK Dinamarca|EG Egito|SV El Salvador|AE Emirados Árabes Unidos|EC Equador|SK Eslováquia|SI Eslovênia|ES Espanha|US Estados Unidos|EE Estônia|ET Etiópia|PH Filipinas|FI Finlândia|FR França|GE Geórgia|GH Gana|GR Grécia|GT Guatemala|GF Guiana Francesa|HT Haiti|HN Honduras|HU Hungria|YE Iêmen|IN Índia|ID Indonésia|IQ Iraque|IR Irã|IE Irlanda|IS Islândia|IL Israel|IT Itália|JM Jamaica|JP Japão|JO Jordânia|KE Quênia|LV Letônia|LB Líbano|LY Líbia|LT Lituânia|LU Luxemburgo|MY Malásia|MA Marrocos|MX México|MZ Moçambique|MN Mongólia|NP Nepal|NI Nicarágua|NG Nigéria|NO Noruega|NZ Nova Zelândia|NL Países Baixos|PS Palestina|PA Panamá|PK Paquistão|PY Paraguai|PE Peru|PL Polônia|PT Portugal|GB Reino Unido|DO República Dominicana|CZ República Tcheca|RO Romênia|RU Rússia|SN Senegal|RS Sérvia|SG Singapura|SY Síria|SD Sudão|SE Suécia|CH Suíça|SR Suriname|TH Tailândia|TW Taiwan|TZ Tanzânia|TN Tunísia|TR Turquia|UA Ucrânia|UY Uruguai|VE Venezuela|VN Vietnã|ZW Zimbábue";
    private static Dictionary<string, string>? _countries;
    private static string Country(string code, string fallback, string language) =>
        language != Lang.English && (_countries ??= Portuguese.Split('|').ToDictionary(x => x[..2], x => x[3..])).TryGetValue(code.ToUpperInvariant(), out var name) ? name : fallback;

    // Palavra falada, já sem acento → etiqueta do OpenStreetMap.
    private static readonly (string Words, string Tag)[] Kinds =
    [
        ("farmacia|drogaria|pharmacy|drugstore", "amenity:pharmacy"), ("hospital|hospitais", "amenity:hospital"), ("posto|posto de gasolina|posto de combustivel|gas station|petrol station", "amenity:fuel"),
        ("posto de saude|ubs|clinica|clinic", "amenity:clinic"), ("mercado|supermercado|supermarket|market", "shop:supermarket"), ("padaria|bakery|bakerie", "shop:bakery"), ("restaurante|restaurant|lugar para comer|lugar pra comer", "amenity:restaurant"),
        ("lanchonete|hamburgueria|fast food", "amenity:fast_food"), ("cafe|cafeteria|coffee shop", "amenity:cafe"), ("bar|bares|boteco", "amenity:bar"), ("banco|bank", "amenity:bank"), ("caixa eletronico|atm", "amenity:atm"),
        ("hotel|hoteis", "tourism:hotel"), ("academia|gym", "leisure:fitness_centre"), ("parque|park", "leisure:park"), ("escola|school", "amenity:school"), ("faculdade|universidade|university|universitie", "amenity:university"), ("cinema|movie theater", "amenity:cinema"),
        ("shopping|shopping center|mall", "shop:mall"), ("delegacia|policia|police station", "amenity:police"), ("dentista|dentist", "amenity:dentist"), ("veterinario|petshop|pet shop|vet", "amenity:veterinary"), ("igreja|church|churche", "amenity:place_of_worship"),
        ("biblioteca|library|librarie", "amenity:library"), ("museu|museum", "tourism:museum"), ("estacionamento|parking", "amenity:parking"), ("correio|post office", "amenity:post_office"), ("oficina|oficina mecanica|mecanico|mechanic", "shop:car_repair"), ("aeroporto|airport", "aeroway:aerodrome"),
        ("estacao de metro|metro|estacao de trem|subway station|train station", "railway:station"),
    ];
    internal static string? Tag(string spoken)
    {
        var s = IntentRouter.Normalize(spoken);
        foreach (var (words, tag) in Kinds) if (words.Split('|').Any(w => s == w || s == w + "s" || s == w + "es" || s == w.Replace(" ", "s ", StringComparison.Ordinal))) return tag;
        return null;
    }
}
