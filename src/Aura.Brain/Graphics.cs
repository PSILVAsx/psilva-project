using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Aura.Brain;

/// <summary>O que está na tela: nada em tela cheia, algo em tela cheia (vídeo, apresentação, jogo sem borda) ou um jogo.</summary>
public enum FullScreen { None, Something, Game }

/// <summary>Decide quanto da placa de vídeo o cérebro pode usar agora, sem atrapalhar jogos.</summary>
public static partial class Graphics
{
    /// <summary>Escolher sozinho a cada abertura. É o padrão.</summary>
    public const int Automatic = -1;
    // O modelo inteiro pede uns 5,4 GB de vídeo; dividido, uns 3 GB. O resto é folga para o Windows e os outros programas.
    internal const int RoomForAll = 6100, RoomForPart = 3700;

    /// <param name="freeMegabytes">Memória de vídeo livre, ou nulo se não houver placa utilizável.</param>
    internal static int Plan(int wanted, FullScreen screen, int? freeMegabytes) =>
        wanted >= 0 ? wanted
        : screen == FullScreen.Game || freeMegabytes is not { } free ? 0
        : free >= RoomForAll ? LlamaServer.AllLayers
        : free >= RoomForPart && screen == FullScreen.None ? LlamaServer.SharedLayers
        : 0;

    /// <summary>Pergunta ao próprio motor, que vê a placa do mesmo jeito que vai usá-la.</summary>
    public static int? FreeMegabytes(string program)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(program, "--list-devices") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(program)! })!;
            var said = p.StandardOutput.ReadToEndAsync(); var also = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(8000)) { p.Kill(true); return null; }
            return Read(said.Result + also.Result);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException) { return null; }
    }

    internal static int? Read(string devices) => Free().Matches(devices).Select(m => (int?)int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Max();
    [GeneratedRegex(@"\(\d+ MiB, (\d+) MiB free\)")] private static partial Regex Free();
}
