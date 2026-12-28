namespace Aura.Core.World;

/// <summary>Os códigos de tempo da Organização Meteorológica Mundial, em palavras.</summary>
public static class Sky
{
    public static string Say(int code, string language) => code switch
    {
        0 => Lang.Pick(language, "céu limpo", "clear sky"), 1 or 2 => Lang.Pick(language, "poucas nuvens", "a few clouds"), 3 => Lang.Pick(language, "céu nublado", "overcast"),
        45 or 48 => Lang.Pick(language, "neblina", "fog"), >= 51 and <= 57 => Lang.Pick(language, "garoa", "drizzle"), 61 or 80 => Lang.Pick(language, "chuva fraca", "light rain"),
        65 or 82 => Lang.Pick(language, "chuva forte", "heavy rain"), >= 62 and <= 67 or 81 => Lang.Pick(language, "chuva", "rain"), >= 71 and <= 77 or 85 or 86 => Lang.Pick(language, "neve", "snow"),
        >= 95 => Lang.Pick(language, "tempestade", "thunderstorms"), _ => Lang.Pick(language, "tempo indefinido", "mixed weather"),
    };

    /// <summary>O desenho que a tela usa.</summary>
    public static string Kind(int code) => code switch { 0 or 1 or 2 => "clear", 45 or 48 => "fog", >= 51 and <= 67 or (>= 80 and <= 82) => "rain", (>= 71 and <= 77) or 85 or 86 => "snow", >= 95 => "storm", _ => "cloud" };
}
