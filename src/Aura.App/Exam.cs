using System.Diagnostics;
using System.Globalization;
using System.Text;
using Aura.Core.Assistant;
using Aura.Core.Intents;
using Aura.Voice;

namespace Aura.App;

/// <summary>
/// Mede a AURA neste computador, com as mesmas peças que ela usa: microfone, nome, transcrição, voz, cérebro e memória.
/// Nada do que o cérebro escolhe é executado. O relatório não leva respostas, memórias nem o nome da pessoa, e só sai daqui se ela copiar.
/// </summary>
internal sealed class Exam(Composition aura, Action<string> tell)
{
    // Uma ação, uma conversa, uma investigação e um pedido livre: os quatro caminhos do cérebro.
    private static readonly string[] Thoughts = ["deixa o som pela metade", "o que é uma sprint?", "por que meu computador está lento", "me situa aí, o que me espera hoje"];
    private static readonly string[] Phrases = ["como está o computador", "que horas são", "quais processos pesam mais"];
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private readonly StringBuilder _report = new();

    /// <param name="listen">Pede que a pessoa fale. Falso na verificação automática, que não tem microfone.</param>
    public async Task<string> RunAsync(bool listen, CancellationToken cancellation)
    {
        Line("Data", DateTime.Now.ToString("dd/MM/yyyy HH:mm", Portuguese)); Line("Windows", WindowsVersion.Describe());
        await StepAsync("Computador", async () =>
        {
            var s = await aura.Probe.SnapshotAsync(cancellation);
            return $"{s.CpuName ?? "processador não lido"}; {s.GpuName ?? "placa de vídeo não lida"}; memória {Number(s.RamUsedGb)} de {Number(s.RamTotalGb)} GB; vídeo {Number(s.VramUsedGb)} de {Number(s.VramTotalGb)} GB";
        });
        Line("Memória da AURA em espera", Megabytes("Aura"));
        if (listen) await ListenAsync(cancellation);
        await StepAsync("Voz", async () =>
        {
            tell("Agora ela vai falar uma frase."); var w = Stopwatch.StartNew(); long begun = -1;
            await aura.Mouth.SpeakAsync("Este é um teste da minha voz neste computador.", "pt", _ => { if (begun < 0) begun = w.ElapsedMilliseconds; }, cancellation);
            return $"voz {aura.Mouth.Style}, começou em {begun} ms e terminou em {Seconds(w)}";
        });
        await ThinkAsync(cancellation);
        Line("Memória depois de tudo", $"{Megabytes("Aura")}; motor do cérebro {Megabytes("llama-server")}");
        _report.AppendLine().AppendLine("Últimas linhas do registro:"); foreach (var l in Tail(40)) _report.AppendLine(l);
        return Scrub(_report.ToString());
    }

    private async Task ListenAsync(CancellationToken cancellation)
    {
        using var microphone = new WasapiMicrophone { Device = aura.Microphone.Device };
        if (!await StepAsync("Microfone", async () =>
        {
            tell("Fique em silêncio por três segundos."); var quiet = await LoudestAsync(microphone, 3, cancellation);
            tell("Agora conte de um a cinco, em voz normal."); var voice = await LoudestAsync(microphone, 4, cancellation);
            return $"silêncio {quiet:0.000}, fala {voice:0.000}" + (voice < quiet * 2 ? " (a fala quase não se destacou: no menu do ícone, use Testar microfones)" : "");
        })) return;

        using var detector = aura.Detector(); using var ears = aura.Ears(microphone, detector); var heardName = 0;
        for (var i = 0; i < Phrases.Length; i++)
        {
            var phrase = Phrases[i];
            await StepAsync($"Fala {i + 1}", async () =>
            {
                tell($"Fale: \"Aura, {phrase}\"."); using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(TimeSpan.FromSeconds(20)); var w = Stopwatch.StartNew();
                try { await ears.WaitForWakeWordAsync(limit.Token); } catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return "o nome não foi ouvido em 20 segundos"; }
                heardName++; var said = await ears.ListenAsync(TimeSpan.FromSeconds(8), cancellation);
                return said is null ? "ouviu o nome, mas não o pedido" : $"entendeu \"{said.Text}\" em {Seconds(w)} desde o aviso na tela" + (new IntentRouter().Interpret(said.Text, said.Language) is { } call ? $", ação {call.Tool}" : ", iria para o cérebro");
            });
        }
        Line("Nome ouvido", $"{heardName} de {Phrases.Length} vezes");
    }

    private static async Task<double> LoudestAsync(WasapiMicrophone microphone, double seconds, CancellationToken cancellation)
    {
        microphone.Discard(); var most = 0.0; var w = Stopwatch.StartNew(); using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(TimeSpan.FromSeconds(seconds + 6));
        while (w.Elapsed.TotalSeconds < seconds) most = Math.Max(most, AudioFormat.Loudness(await microphone.ReadAsync(limit.Token)));
        return most;
    }

    private async Task ThinkAsync(CancellationToken cancellation)
    {
        if (!Composition.BrainFiles.Installed) { Line("Cérebro", "não instalado. Feche esta janela, diga \"Aura, baixa o cérebro\" e meça de novo quando terminar"); return; }
        if (!await StepAsync("Cérebro", async () =>
        {
            tell("Abrindo o cérebro. A primeira vez pode levar um ou dois minutos."); var before = Aura.Brain.Graphics.FreeMegabytes(Composition.BrainFiles.ProgramPath); var w = Stopwatch.StartNew();
            var (layers, speed) = await aura.Brain.MeasureAsync(cancellation); var open = Seconds(w); var after = Aura.Brain.Graphics.FreeMegabytes(Composition.BrainFiles.ProgramPath);
            return $"pronto em {open}; {layers} camadas na placa de vídeo; {speed.ToString("0.0", Portuguese)} palavras por segundo; vídeo livre antes {before?.ToString(Portuguese) ?? "?"} MB, depois {after?.ToString(Portuguese) ?? "?"} MB";
        })) return;
        foreach (var said in Thoughts)
            await StepAsync($"\"{said}\"", async () =>
            {
                tell($"Pensando em: \"{said}\"..."); var w = Stopwatch.StartNew(); var thought = await aura.Brain.ThinkAsync(new Utterance(said, "pt"), _ => { }, cancellation); var first = Seconds(w);
                if (thought.Answer?.Flow is { } flow) while (await flow.NextAsync(cancellation) is not null) { }
                return (thought.Call?.Tool ?? (thought.Look.Count > 0 ? "consultaria " + string.Join(", ", thought.Look.Select(l => l.Tool)) : thought.Answer is { Ok: false } ? "não respondeu" : "resposta")) + $"; primeira reação em {first}, tudo em {Seconds(w)}";
            });
        aura.Brain.ForgetTalk();
    }

    private async Task<bool> StepAsync(string name, Func<Task<string>> run)
    {
        try { Line(name, await run()); return true; }
        catch (OperationCanceledException) { Line(name, "interrompido"); return false; }
        catch (Exception e) { Line(name, "FALHOU: " + e.Message); return false; }
    }
    private void Line(string name, string text) { _report.Append(name).Append(": ").AppendLine(text); tell($"{name}: {text}"); }

    private static string Number(double? v) => v?.ToString("0.0", Portuguese) ?? "?";
    private static string Seconds(Stopwatch w) => (w.ElapsedMilliseconds / 1000.0).ToString("0.0", Portuguese) + " s";
    private static string Megabytes(string process)
    {
        long bytes = 0; foreach (var p in Process.GetProcessesByName(process)) using (p) try { bytes += p.PrivateMemorySize64; } catch (InvalidOperationException) { /* fechou agora */ }
        return bytes == 0 ? "fechado" : $"{bytes / 1_000_000} MB";
    }
    private static IEnumerable<string> Tail(int most) { try { return File.ReadLines(Log.Path).TakeLast(most).ToArray(); } catch (IOException) { return ["não foi possível ler"]; } }

    /// <summary>Caminhos do Windows trazem o nome da pessoa.</summary>
    internal static string Scrub(string text)
    {
        foreach (var (secret, shown) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%"), (Environment.UserName, "(usuário)"), (Environment.MachineName, "(computador)") })
            if (secret.Length > 2) text = text.Replace(secret, shown, StringComparison.OrdinalIgnoreCase);
        return text;
    }
}

/// <summary>Mostra o que fazer a cada passo e, no fim, copia o relatório.</summary>
internal sealed class ExamForm : Form
{
    private readonly CancellationTokenSource _closing = new(); private string _result = "";

    public ExamForm(Func<Action<string>, CancellationToken, Task<string>> run)
    {
        Text = "Medir a AURA neste PC"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; TopMost = true;
        var now = new Label { Text = "Leva uns três minutos. Feche jogos e vídeos, clique em Começar e siga o que aparecer aqui.", Font = new Font("Segoe UI", 13), AutoSize = true, MaximumSize = new(640, 0), MinimumSize = new(640, 60), Margin = new(3, 3, 3, 10) };
        var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = 640, Height = 300, TabStop = false };
        var start = new Button { Text = "Começar", AutoSize = true }; var copy = new Button { Text = "Copiar relatório", AutoSize = true, Enabled = false }; var close = new Button { Text = "Fechar", AutoSize = true, DialogResult = DialogResult.Cancel };
        copy.Click += (_, _) => { try { Clipboard.SetText(_result); now.Text = "Copiado. Cole na conversa com quem está ajudando."; } catch (System.Runtime.InteropServices.ExternalException) { now.Text = "Outro programa está usando a área de transferência. Tente de novo."; } };
        start.Click += async (_, _) =>
        {
            start.Enabled = copy.Enabled = false; box.Clear();
            void Tell(string t) { if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { now.Text = t.Length > 160 ? t[..160] + "…" : t; }); }
            try { _result = await Task.Run(() => run(Tell, _closing.Token)); if (IsDisposed) return; box.Text = _result; copy.Enabled = true; now.Text = "Pronto. Leia abaixo e, se estiver de acordo, clique em Copiar relatório."; }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { Log.Write("A medição parou: " + e); if (!IsDisposed) now.Text = "A medição parou: " + e.Message; }
            if (!IsDisposed) { start.Text = "Medir de novo"; start.Enabled = true; }
        };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill }; buttons.Controls.AddRange([close, copy, start]);
        var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(14), ColumnCount = 1 }; table.Controls.Add(now); table.Controls.Add(box); table.Controls.Add(buttons);
        Controls.Add(table); AcceptButton = start; CancelButton = close;
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { _closing.Cancel(); base.OnFormClosed(e); }
}
