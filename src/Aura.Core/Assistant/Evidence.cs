using System.Text;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Assistant;

/// <summary>O que uma consulta trouxe, em texto, para o cérebro ler antes de responder.</summary>
public sealed record Finding(string Tool, string Text)
{
    /// <summary>
    /// As únicas ferramentas que o cérebro pode usar para se informar. Nenhuma muda nada no computador nem fora dele.
    /// A lista é fechada: uma ferramenta nova só entra se alguém a puser aqui.
    /// </summary>
    public static readonly IReadOnlySet<string> Sources = new HashSet<string>(StringComparer.Ordinal)
    {
        "system.overview", "system.temperature", "system.processes", "system.disks", "system.incidents", "system.diagnose", "system.security", "programs.review", "windows.list",
        "reminder.list", "calendar.show", "mail.list", "chat.show", "day.brief", "project.summary", "work.advise", "weather.now", "news.today", "web.lookup",
    };
    public static bool Allowed(ToolDefinition tool) => tool.Risk is Risk.ReadOnly or Risk.Network && Sources.Contains(tool.Name);

    /// <summary>A fala resume; os números estão no painel. Vão os dois.</summary>
    public static Finding Of(string tool, ToolResult result, int most)
    {
        var s = new StringBuilder(result.Notes is { Length: > 0 } notes ? notes : result.Notes is not null ? "não achou nada" : result.Speech);
        if (result.Notes is null) foreach (var block in result.Panel?.Blocks ?? [])
            switch (block)
            {
                case RowsBlock or WeekBlock: foreach (var r in new Panel("", "", [block]).Rows()) s.Append("\n- ").Append(r.Label).Append(r.Value is null ? "" : ": " + r.Value).Append(r.Detail is null ? "" : $" ({r.Detail})"); break;
                case GaugesBlock gauges: foreach (var g in gauges.Items) s.Append("\n- ").Append(g.Label).Append(": ").Append(g.Text); break;
                case NumberBlock n: s.Append("\n- ").Append(n.Caption).Append(": ").Append(n.Value); break;
                case TextBlock t: s.Append("\n- ").Append(t.Text); break;
            }
        return new(tool, s.Length <= most ? s.ToString() : s.ToString(0, most) + "…");
    }
}
