using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Reminders;

/// <summary>Modo foco: um tempo marcado para uma coisa só, com aviso no fim. Vale enquanto ela estiver aberta.</summary>
public sealed class FocusTools(Action<string, string> tell, TimeProvider clock, IDisplay? screen = null)
{
    private readonly Lock _gate = new(); private ITimer? _timer; private DateTimeOffset _until; private string _on = ""; private int _minutes;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("focus.start", "ligar o modo foco: um tempo concentrado em uma coisa só, com aviso no fim (pomodoro)", Risk.Reversible)
        { Parameters = [new("minutes", "quantos minutos; sem isso, 25", ParameterKind.Number) { Min = 5, Max = 180 }, new("on", "em que a pessoa vai trabalhar") { MaxLength = 80 }] }, c =>
        {
            lock (_gate)
            {
                _minutes = (int)(c.Number("minutes") ?? 25); _on = c.Text("on")?.Trim() ?? ""; _until = clock.GetUtcNow() + TimeSpan.FromMinutes(_minutes);
                _timer?.Dispose(); var language = c.Language; _timer = clock.CreateTimer(_ => End(language), null, TimeSpan.FromMinutes(_minutes), Timeout.InfiniteTimeSpan);
            }
            return new(true, c.Say($"Foco por {_minutes} minutos{(_on.Length > 0 ? ": " + _on : "")}. Eu aviso no fim.", $"Focus for {_minutes} minutes{(_on.Length > 0 ? ": " + _on : "")}. I'll tell you when it's over.")) { Panel = Panel(c), EndsConversation = true };
        });
        yield return new DelegateTool(new("focus.left", "dizer quantos minutos ainda faltam do tempo de foco que já está correndo", Risk.ReadOnly), Remaining);
        yield return new DelegateTool(new("focus.stop", "desligar o modo foco antes da hora", Risk.Reversible), c =>
        {
            var left = Left; Clear(); screen?.Send(new RemovePanelMessage("focus")); return new(true, left is null ? c.Say("O modo foco já estava desligado.", "Focus mode was already off.") : c.Say("Modo foco desligado.", "Focus mode off."));
        });
    }

    private ToolResult Remaining(ToolContext c) =>
            Left is not { } left ? new(true, c.Say("O modo foco está desligado.", "Focus mode is off.")) : new(true, left <= 1 ? c.Say("Falta menos de um minuto.", "Less than a minute left.") : c.Say($"Faltam {left} minutos.", $"{left} minutes left.")) { Panel = Panel(c) };

    private int? Left { get { lock (_gate) return _timer is null ? null : Math.Max(1, (int)Math.Ceiling((_until - clock.GetUtcNow()).TotalMinutes)); } }
    private void Clear() { lock (_gate) { _timer?.Dispose(); _timer = null; } }
    private void End(string language)
    {
        int minutes; string on; lock (_gate) { if (_timer is null) return; (minutes, on) = (_minutes, _on); } Clear();
        tell(Lang.Pick(language, $"Fim dos {minutes} minutos de foco{(on.Length > 0 ? " em " + on : "")}. Levante e descanse cinco minutos.", $"Your {minutes} minutes of focus{(on.Length > 0 ? " on " + on : "")} are over. Stand up and take five."), language);
    }
    private Panel Panel(ToolContext c) => new("focus", c.Say("Foco", "Focus"), [new CountdownBlock(_until.ToUnixTimeMilliseconds(), _minutes, (_on.Length > 0 ? _on + ", " : "") + c.Say("até ", "until ") + _until.ToOffset(clock.GetLocalNow().Offset).ToString("t", Lang.Culture(c.Language)))]);
}
