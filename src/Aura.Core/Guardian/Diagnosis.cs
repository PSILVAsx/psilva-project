using Aura.Core.Display;

namespace Aura.Core.Guardian;

public sealed record Finding(string Level, string Title, string Evidence, string Advice);

/// <summary>
/// Regras de diagnóstico. Cada achado traz a evidência medida e uma recomendação;
/// nenhum deles executa reparo. Limites conferidos em docs/06-monitoramento.md.
/// </summary>
public static class Diagnosis
{
    // Ryzen 7 5700X3D limita em 90 °C; a RTX 3070 reduz o clock a partir de 83 °C.
    public const double CpuWarn = 82, CpuCritical = 90, GpuWarn = 80, GpuCritical = 88, RamWarn = 85, RamCritical = 94, VolumeWarn = 88, VolumeCritical = 95;

    public static string? Grade(double? value, double warn, double critical) =>
        value is not { } v ? null : v >= critical ? Level.Critical : v >= warn ? Level.Warn : null;

    public static IReadOnlyList<Finding> Analyze(string lang, SystemSnapshot s, IReadOnlyList<ProcessUsage> processes, IReadOnlyList<DiskHealth> disks, IReadOnlyList<Incident> incidents)
    {
        var found = new List<Finding>();
        string T(string pt, string en) => Lang.Pick(lang, pt, en);
        var culture = Lang.Culture(lang);
        string N(double v, string f = "0") => v.ToString(f, culture);
        void Add(string? level, string title, string evidence, string advice) { if (level is not null) found.Add(new(level, title, evidence, advice)); }

        if (s.CpuTemperature is { } ct) Add(Grade(ct, CpuWarn, CpuCritical), T("Processador quente", "Processor running hot"), T($"{N(ct)} °C agora", $"{N(ct)} °C now"),
            T("Confira se a ventoinha do cooler gira, limpe a poeira e veja a pasta térmica.", "Check that the cooler fan spins, clean the dust and inspect the thermal paste."));
        if (s.GpuTemperature is { } gt) Add(Grade(gt, GpuWarn, GpuCritical), T("Placa de vídeo quente", "Graphics card running hot"), T($"{N(gt)} °C agora", $"{N(gt)} °C now"),
            T("Melhore o fluxo de ar do gabinete e confira a curva das ventoinhas.", "Improve case airflow and check the fan curve."));

        if (s.RamPercent is { } ram)
        {
            var top = processes.OrderByDescending(p => p.MemoryMb).FirstOrDefault();
            Add(Grade(ram, RamWarn, RamCritical), T("Memória quase cheia", "Memory almost full"),
                T($"{N(ram)}% em uso", $"{N(ram)}% in use") + (top is null ? "" : T($"; {top.Name} ocupa {N(top.MemoryMb / 1024, "0.0")} GB", $"; {top.Name} takes {N(top.MemoryMb / 1024, "0.0")} GB")),
                T("Feche o que não estiver usando. É uma causa comum de travamentos curtos.", "Close what you are not using. This is a common cause of short freezes."));
        }
        foreach (var v in s.Volumes)
            Add(Grade(v.UsedPercent, VolumeWarn, VolumeCritical), T($"Pouco espaço em {v.Name}", $"Low space on {v.Name}"), T($"{N(v.FreeGb)} GB livres de {N(v.TotalGb)} GB", $"{N(v.FreeGb)} GB free of {N(v.TotalGb)} GB"),
                T("Libere espaço. Com o disco do sistema cheio, o Windows perde memória virtual e atualizações falham.", "Free up space. With a full system drive, Windows loses virtual memory and updates fail."));
        foreach (var d in disks.Where(d => d.Healthy == false || d.LifePercent is < 10))
            Add(Level.Critical, T($"Disco com sinal de falha: {d.Name}", $"Disk showing signs of failure: {d.Name}"),
                d.LifePercent is { } life ? T($"{N(life)}% de vida útil restante", $"{N(life)}% life remaining") : T("O próprio disco relata falha (SMART)", "The disk itself reports failure (SMART)"),
                T("Faça backup dos seus arquivos hoje e planeje a troca.", "Back up your files today and plan a replacement."));
        foreach (var p in processes.Where(p => !p.Responding))
            Add(Level.Warn, T($"{p.Name} não está respondendo", $"{p.Name} is not responding"), T("A janela parou de responder", "Its window stopped responding"),
                T("Espere um minuto. Se continuar, feche o programa.", "Give it a minute. If it stays that way, close the program."));

        foreach (var i in incidents.OrderBy(i => i.Kind).ThenByDescending(i => i.Count))
        {
            var evidence = T($"{Times(i.Count, lang)}, última em {i.Last.ToString("d/M HH:mm", culture)}", $"{Times(i.Count, lang)}, last on {i.Last.ToString("MMM d, h:mm tt", culture)}");
            var (level, advice) = Advice(i, lang);
            Add(level, Describe(i, lang), evidence, advice);
        }
        return [.. found.OrderBy(f => f.Level == Level.Critical ? 0 : 1)];
    }

    public static string Times(int n, string lang) => lang == Lang.English ? n == 1 ? "once" : $"{n} times" : n == 1 ? "1 vez" : $"{n} vezes";

    public static string Describe(Incident i, string lang)
    {
        string T(string pt, string en) => Lang.Pick(lang, pt, en);
        return i.Kind switch
        {
            IncidentKind.UnexpectedShutdown => T("Desligamento inesperado", "Unexpected shutdown"),
            IncidentKind.BlueScreen => T("Tela azul", "Blue screen"),
            IncidentKind.DiskError => T("Erro de leitura ou gravação em disco", "Disk read or write error"),
            IncidentKind.HardwareError => T("Erro de hardware relatado pelo Windows", "Hardware error reported by Windows"),
            IncidentKind.DisplayDriverReset => T("Driver de vídeo reiniciou", "Display driver restarted"),
            IncidentKind.DriverFailure => T($"Driver falhou: {i.Subject}", $"Driver failed: {i.Subject}"),
            IncidentKind.AppCrash => T($"{i.Subject} fechou sozinho", $"{i.Subject} crashed"),
            IncidentKind.AppHang => T($"{i.Subject} travou", $"{i.Subject} froze"),
            IncidentKind.ServiceFailure => T($"Serviço falhou: {i.Subject}", $"Service failed: {i.Subject}"),
            IncidentKind.UpdateFailure => T("Atualização do Windows falhou", "Windows update failed"),
            _ => i.Subject,
        };
    }

    // Um evento isolado raramente é problema; o nível sobe com a gravidade ou a repetição.
    private static (string? Level, string Advice) Advice(Incident i, string lang)
    {
        string T(string pt, string en) => Lang.Pick(lang, pt, en);
        return i.Kind switch
        {
            IncidentKind.DiskError => (Level.Critical, T("Faça backup e verifique cabo e saúde do disco.", "Back up and check the cable and disk health.")),
            IncidentKind.HardwareError => (Level.Critical, T("Se houver overclock ou XMP, volte ao padrão e teste a memória RAM.", "If overclocked or using XMP, go back to defaults and test the RAM.")),
            IncidentKind.BlueScreen => (Level.Critical, T("Atualize os drivers. Se repetir, teste a memória RAM.", "Update your drivers. If it repeats, test the RAM.")),
            IncidentKind.UnexpectedShutdown => (i.Count > 1 ? Level.Critical : Level.Warn, T("Se não foi queda de luz nem botão, suspeite de fonte ou temperatura.", "If it wasn't a power cut or the button, suspect the power supply or heat.")),
            IncidentKind.DisplayDriverReset => (Level.Warn, T("Reinstale o driver da placa de vídeo.", "Reinstall the graphics driver.")),
            IncidentKind.DriverFailure => (Level.Warn, T("Atualize ou reinstale esse driver.", "Update or reinstall that driver.")),
            IncidentKind.AppCrash or IncidentKind.AppHang when i.Count >= 3 => (Level.Warn, T("Atualize ou reinstale o programa.", "Update or reinstall the program.")),
            IncidentKind.ServiceFailure when i.Count >= 5 => (Level.Warn, T("Veja se o programa dono desse serviço está atualizado.", "Check that the program that owns this service is up to date.")),
            IncidentKind.UpdateFailure when i.Count >= 2 => (Level.Warn, T("Tente de novo pelo Windows Update e confira o espaço em disco.", "Try Windows Update again and check disk space.")),
            _ => (null, ""),
        };
    }
}
