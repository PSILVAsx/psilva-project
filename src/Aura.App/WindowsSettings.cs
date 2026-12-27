using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Aura.Core.Tuning;
using Microsoft.Win32;

namespace Aura.App;

/// <summary>Os ajustes do Windows, só do usuário atual: nada aqui precisa de administrador.</summary>
internal sealed partial class WindowsSettings : IPcSettings
{
    private const string Personal = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Explorer_ = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", Bar = @"Software\Microsoft\GameBar", Dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
    /// <summary>Ajustes que são um número no registro: onde, nome, valor ligado, valor desligado e o que vale quando nunca foi mexido.</summary>
    private static readonly Dictionary<string, (string Key, string Name, (string Said, int Value) A, (string Said, int Value) B, string Default)> Values = new()
    {
        ["transparency"] = (Personal, "EnableTransparency", ("on", 1), ("off", 0), "on"), ["game.mode"] = (Bar, "AutoGameModeEnabled", ("on", 1), ("off", 0), "on"),
        ["game.recording"] = (Dvr, "HistoricalCaptureEnabled", ("on", 1), ("off", 0), "off"), ["extensions"] = (Explorer_, "HideFileExt", ("on", 0), ("off", 1), "off"), ["hidden"] = (Explorer_, "Hidden", ("on", 1), ("off", 2), "off"), ["taskbar"] = (Explorer_, "TaskbarAl", ("left", 0), ("center", 1), "center"),
    };
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99"), ScreenOff = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), Sleeping = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), Standby = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    private static readonly (string Said, Guid Plan)[] Plans = [("balanced", new("381b4222-f694-41f0-9685-ff5bb260df2e")), ("performance", new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")), ("saver", new("a1841308-3541-4fab-bc81-f71556f20b4a"))];

    public string? Read(string item)
    {
        if (item == "theme")
        {
            // Dá para ter os programas claros e o Windows escuro, ou o contrário: o misto também precisa voltar como era.
            using var k = Registry.CurrentUser.OpenSubKey(Personal); var apps = k?.GetValue("AppsUseLightTheme") is not 0; var system = k?.GetValue("SystemUsesLightTheme") is not 0;
            return apps == system ? apps ? "light" : "dark" : apps ? "light-dark" : "dark-light";
        }
        if (Values.TryGetValue(item, out var v)) { using var k = Registry.CurrentUser.OpenSubKey(v.Key); return k?.GetValue(v.Name) is int n ? n == v.A.Value ? v.A.Said : v.B.Said : v.Default; }
        switch (item)
        {
            case "refresh": return Mode(-1) is { } m && Rate(m) is > 1 and var hz ? hz.ToString(CultureInfo.InvariantCulture) : null;
            case "power": var plan = Plan(); return plan is null ? null : Plans.FirstOrDefault(p => p.Plan == plan).Said ?? plan.Value.ToString("D");
            case "screen.off" or "sleep": { var (g, s) = item == "sleep" ? (Sleeping, Standby) : (Video, ScreenOff); return Plan() is { } p && PowerReadACValueIndex(0, in p, in g, in s, out var seconds) == 0 ? (seconds / 60).ToString(CultureInfo.InvariantCulture) : null; }
            case "mouse.speed": return SystemParametersInfoW(0x70, 0, out int speed, 0) ? speed.ToString(CultureInfo.InvariantCulture) : null;
            case "mouse.acceleration": { var a = new int[3]; return SystemParametersInfoW(0x3, 0, a, 0) ? a[2] != 0 ? "on" : "off" : null; }
            case "animations": return SystemParametersInfoW(0x1042, 0, out int on, 0) ? on != 0 ? "on" : "off" : null;
            default: return null;
        }
    }

    public void Write(string item, string value)
    {
        static void Must(bool ok) { if (!ok) throw new PcSettingException($"erro {Marshal.GetLastPInvokeError()}"); } const uint keep = 3;            // guarda no perfil e avisa os programas
        if (item == "theme")
        {
            if (value is not ("dark" or "light" or "light-dark" or "dark-light")) throw new PcSettingException("valor fora da lista"); Put(Personal, ("AppsUseLightTheme", value.StartsWith("light", StringComparison.Ordinal) ? 1 : 0), ("SystemUsesLightTheme", value.EndsWith("light", StringComparison.Ordinal) ? 1 : 0)); return;
        }
        if (Values.TryGetValue(item, out var v))
        {
            var n = value == v.A.Said ? v.A.Value : value == v.B.Said ? v.B.Value : throw new PcSettingException("valor fora da lista");
            Put(v.Key, (v.Name, n)); return;
        }
        switch (item)
        {
            case "refresh": Apply(int.Parse(value, CultureInfo.InvariantCulture), 1); break;
            case "power": { var plan = Plans.FirstOrDefault(p => p.Said == value) is { Said: not null } known ? known.Plan : Guid.TryParse(value, out var own) ? own : throw new PcSettingException("plano fora da lista"); if (PowerSetActiveScheme(0, in plan) != 0) throw new PcSettingException("este computador não tem esse plano"); break; }
            case "screen.off" or "sleep":
                {
                    var (g, s) = item == "sleep" ? (Sleeping, Standby) : (Video, ScreenOff); var plan = Plan() ?? throw new PcSettingException("sem plano ativo"); var seconds = uint.Parse(value, CultureInfo.InvariantCulture) * 60;
                    if (PowerWriteACValueIndex(0, in plan, in g, in s, seconds) != 0 || PowerSetActiveScheme(0, in plan) != 0) throw new PcSettingException("a energia é controlada pela empresa ou pelo fabricante"); break;
                }
            case "mouse.speed": Must(SystemParametersInfoW(0x71, 0, nint.Parse(value, CultureInfo.InvariantCulture), keep)); break;
            case "mouse.acceleration": Must(SystemParametersInfoW(0x4, 0, value == "on" ? [6, 10, 1] : [0, 0, 0], keep)); break;
            case "animations": Must(SystemParametersInfoW(0x1043, 0, value == "on" ? 1 : 0, keep)); break;
            default: throw new PcSettingException("ajuste fora da lista");
        }
    }

    private static void Put(string key, params (string Name, int Value)[] all)
    {
        try { using var k = Registry.CurrentUser.CreateSubKey(key); foreach (var (name, n) in all) k.SetValue(name, n, RegistryValueKind.DWord); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { throw new PcSettingException("o registro está protegido"); }
        SendMessageTimeoutW(0xffff, 0x1A, 0, key == Personal ? "ImmersiveColorSet" : "TraySettings", 2, 1000, out _); if (key == Explorer_) SHChangeNotify(0x8000000, 0, 0, 0);
    }

    private static Guid? Plan() { if (PowerGetActiveScheme(0, out var p) != 0) return null; try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); } }

    // DEVMODEW: tamanho na posição 68, campos em 72, cor 168, largura 172, altura 176, taxa 184.
    private const int ModeSize = 220; private static uint At(byte[] m, int i) => BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(i)); private static int Rate(byte[] m) => (int)At(m, 184);
    private static byte[]? Mode(int index) { var m = new byte[ModeSize]; BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(68), ModeSize); return EnumDisplaySettingsExW(null, index, m, 0) ? m : null; }
    public IReadOnlyList<int> Rates()
    {
        if (Mode(-1) is not { } now) return []; var all = new SortedSet<int>();
        for (var i = 0; Mode(i) is { } m; i++) if (At(m, 168) == At(now, 168) && At(m, 172) == At(now, 172) && At(m, 176) == At(now, 176) && Rate(m) > 1) all.Add(Rate(m)); return [.. all];
    }
    public void TryRate(int hertz) => Apply(hertz, 0);
    private void Apply(int hertz, uint how)
    {
        if (!Rates().Contains(hertz) || Mode(-1) is not { } m) throw new PcSettingException("a tela não aceita essa taxa"); BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(72), 0x400000 | 0x80000 | 0x100000 | 0x40000); BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(184), (uint)hertz);
        if (ChangeDisplaySettingsExW(null, m, 0, 2, 0) != 0 || ChangeDisplaySettingsExW(null, m, 0, how, 0) != 0) throw new PcSettingException("a tela recusou a taxa");            // primeiro só testa
    }

    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SystemParametersInfoW(uint what, uint n, out int value, uint how);
    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SystemParametersInfoW(uint what, uint n, nint value, uint how);
    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SystemParametersInfoW(uint what, uint n, [In, Out] int[] value, uint how);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumDisplaySettingsExW(string? device, int index, [In, Out] byte[] mode, uint flags);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int ChangeDisplaySettingsExW(string? device, [In] byte[] mode, nint window, uint how, nint extra);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint SendMessageTimeoutW(nint window, uint message, nint w, string l, uint how, uint wait, out nint result);
    [LibraryImport("shell32.dll")] private static partial void SHChangeNotify(int what, uint flags, nint a, nint b);
    [LibraryImport("powrprof.dll")] private static partial uint PowerGetActiveScheme(nint root, out nint plan);
    [LibraryImport("powrprof.dll")] private static partial uint PowerSetActiveScheme(nint root, in Guid plan);
    [LibraryImport("powrprof.dll")] private static partial uint PowerReadACValueIndex(nint root, in Guid plan, in Guid group, in Guid setting, out uint value);
    [LibraryImport("powrprof.dll")] private static partial uint PowerWriteACValueIndex(nint root, in Guid plan, in Guid group, in Guid setting, uint value);
    [LibraryImport("kernel32.dll")] private static partial nint LocalFree(nint p);
}
