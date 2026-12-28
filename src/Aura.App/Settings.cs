using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Aura.App;

/// <summary>Preferências em config.json, na pasta de dados. Nada disso sai do computador.</summary>
public sealed record Settings
{
    /// <summary>Minutos sem uso até descarregar os modelos de fala da memória.</summary>
    public double UnloadAfterMinutes { get; init; } = 3;
    /// <summary>Minutos sem conversa até o cérebro sair da memória. Era 1, e cada retomada esperava ele abrir de novo; um jogo em tela cheia continua tirando-o na hora.</summary>
    public double BrainStayMinutes { get; init; } = 5;
    /// <summary>Camadas do cérebro na placa de vídeo. -1: decide sozinho, pela memória livre e se há jogo aberto; 0: só o processador; 16: dividido; 99: tudo na placa.</summary>
    public int BrainLayers { get; init; } = Aura.Brain.Graphics.Automatic;
    /// <summary>Ao ser desativada, guarda se iniciava com o Windows, para voltar igual quando for aberta de novo.</summary>
    public bool RestoreStartup { get; init; }
    /// <summary>Onde a pessoa mora, só se ela contar. Nunca vai para o cérebro nem para o registro.</summary>
    public Aura.Core.World.Place? Home { get; init; }
    /// <summary>O último quadro usado, para não precisar repetir o nome.</summary>
    public Aura.Core.Work.WorkPlace? Board { get; init; }
    /// <summary>Avisar sozinha de calor, memória, disco ou erro grave. "Para de vigiar o computador" desliga e guarda aqui.</summary>
    public bool GuardPc { get; init; } = true;
    /// <summary>Assuntos de notícia que a pessoa pediu para acompanhar.</summary>
    public string[] NewsTopics { get; init; } = [];
    public int VoiceThreads { get; init; } = 4;
    /// <summary>Como ela chama você na saudação. Vazio: não usa nome.</summary>
    public string UserName { get; init; } = "";
    /// <summary>Texto do que foi dito. Desligado: a conversa é só por voz. "Liga as legendas" mostra.</summary>
    public bool Captions { get; init; }
    /// <summary>Qual voz ela usa: 0 é a original; 1, 2 e 3 são as novas; 4 é a William, pela internet. "Usa a voz dois" muda e guarda aqui.</summary>
    public int Voice { get; init; }
    /// <summary>Com a voz da internet, deixar que ela também leia e-mails, conversas e agenda. Desligado: esses textos são falados pela voz do computador.</summary>
    public bool OnlineVoiceForPrivate { get; init; }
    /// <summary>Com a janela escondida, mostrar o rosto no canto quando ela for chamada.</summary>
    public bool ShowOnWake { get; init; } = true;

    /// <summary>Como eram os ajustes do Windows que ela mudou, para "volta o Windows como era".</summary>
    public string? PcBefore { get; init; }

    /// <summary>Como a janela estava: full, window ou compact.</summary>
    public string View { get; init; } = "window";
    /// <summary>Esquerda, topo, largura e altura da janela comum; e esquerda e topo do pop-up.</summary>
    public int[]? WindowAt { get; init; }
    public int[]? PopupAt { get; init; }
    /// <summary>Microfone escolhido. Vazio: o padrão do Windows.</summary>
    public string Microphone { get; init; } = "";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
    /// <summary>Decidida ao abrir, antes de qualquer arquivo (<see cref="DataFolder"/>).</summary>
    public static string Folder { get; } = DataFolder.Current;
    private static string File_ => Path.Combine(Folder, "config.json");

    /// <summary>Muda uma preferência no arquivo, preservando as outras.</summary>
    public static void Change(Func<Settings, Settings> change) { lock (Gate) Save(change(Load())); }
    private static readonly Lock Gate = new();
    // Escreve ao lado e troca: se a luz cair no meio, o arquivo de antes continua inteiro.
    private static void Save(Settings s) { File.WriteAllText(File_ + ".novo", JsonSerializer.Serialize(s, Json)); File.Move(File_ + ".novo", File_, true); }

    public static Settings Load()
    {
        lock (Gate) return Read();
    }
    private static Settings Read()
    {
        Directory.CreateDirectory(Folder);
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_), Json) ?? new(); }
        catch (JsonException e) { Log.Write("config.json inválido, usando o padrão: " + e.Message); File.Copy(File_, File_ + ".estragado", true); return new(); }
        var fresh = new Settings(); Save(fresh); return fresh;
    }
}

/// <summary>Registro de diagnóstico limitado a 1 MB. Não grava o que foi dito.</summary>
public static class Log
{
    private static readonly Lock Gate = new();
    public static string Path { get; } = System.IO.Path.Combine(Settings.Folder, "aura.log");
    public static void Write(string text)
    {
        lock (Gate)
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (new FileInfo(Path) is { Exists: true, Length: > 1_000_000 }) File.Move(Path, Path + ".antigo", true);
                File.AppendAllText(Path, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* registro nunca derruba o aplicativo */ }
    }
}

/// <summary>Início com o Windows, só para o usuário atual e sem privilégio de administrador.</summary>
public static class Startup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Aura";
    public static bool Enabled
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) is not null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (value) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --background"); else k.DeleteValue(Name, false);
        }
    }
}

public static class WindowsVersion
{
    public static string Describe()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var build = Environment.OSVersion.Version.Build;       // o registro ainda diz "Windows 10" no 11
        return $"Windows {(build >= 22000 ? "11" : "10")} {k?.GetValue("DisplayVersion")} (compilação {build}.{k?.GetValue("UBR")}), {k?.GetValue("EditionID")}";
    }
}
