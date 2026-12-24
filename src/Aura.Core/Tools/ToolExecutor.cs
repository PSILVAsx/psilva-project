using System.Diagnostics;
using Aura.Core.Storage;

namespace Aura.Core.Tools;

/// <summary>
/// Porta única entre a intenção (regras ou modelo de linguagem) e o computador:
/// valida parâmetros, aplica permissão, limita o tempo, registra e permite cancelar.
/// </summary>
public sealed class ToolExecutor(IEnumerable<ITool> tools, PermissionPolicy policy, IAuditLog audit)
{
    private readonly Dictionary<string, ITool> _tools = tools.ToDictionary(t => t.Definition.Name, StringComparer.Ordinal);

    public IEnumerable<ToolDefinition> Definitions => _tools.Values.Select(t => t.Definition);

    /// <param name="confirm">Faz a pergunta em voz alta; só devolve true com um "sim" claro.</param>
    public async Task<ToolResult> RunAsync(ToolCall call, string language, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken cancellation)
    {
        if (!_tools.TryGetValue(call.Tool, out var tool))
            return Refuse(call, language, "unknown-tool", "Essa ferramenta não existe.", "That tool does not exist.");

        if (!TryValidate(tool.Definition, call.Arguments, out var arguments, out var problem))
            return Refuse(call, language, "invalid: " + problem, "Não entendi os detalhes do pedido.", "I didn't get the details of that request.");

        var context = new ToolContext(language, arguments);
        switch (policy.Evaluate(tool.Definition, call.Origin))
        {
            case Permission.Deny:
                return Refuse(call, language, "denied", "Isso eu não tenho permissão para fazer.", "I'm not allowed to do that.");
            case Permission.ConfirmByVoice when !await confirm(tool.Confirmation(context), cancellation):
                return Refuse(call, language, "not-confirmed", "Tudo bem, não fiz nada.", "All right, I did nothing.") with { Ok = true };
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(tool.Definition.Timeout);
        var watch = Stopwatch.StartNew();
        try
        {
            // WaitAsync garante o limite mesmo que a ferramenta ignore o cancelamento.
            var result = await Task.Run(() => tool.ExecuteAsync(context, limit.Token), limit.Token).WaitAsync(limit.Token);
            audit.Write(new(DateTimeOffset.Now, call.Tool, call.Origin, result.Ok ? "ok" : "failed", watch.ElapsedMilliseconds));
            return result;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            audit.Write(new(DateTimeOffset.Now, call.Tool, call.Origin, "cancelled", watch.ElapsedMilliseconds));
            throw;
        }
        catch (OperationCanceledException)
        {
            audit.Write(new(DateTimeOffset.Now, call.Tool, call.Origin, "timeout", watch.ElapsedMilliseconds));
            return new(false, Lang.Pick(language, "Demorou demais e eu interrompi.", "It took too long, so I stopped it."));
        }
        catch (Exception e)
        {
            audit.Write(new(DateTimeOffset.Now, call.Tool, call.Origin, "error: " + e.GetType().Name + ": " + e.Message, watch.ElapsedMilliseconds));
            return new(false, Lang.Pick(language, "Algo falhou ao executar. O detalhe está no registro.", "Something failed. The detail is in the log."));
        }
    }

    private ToolResult Refuse(ToolCall call, string language, string outcome, string pt, string en)
    {
        audit.Write(new(DateTimeOffset.Now, call.Tool, call.Origin, outcome, 0));
        return new(false, Lang.Pick(language, pt, en));
    }

    internal static bool TryValidate(ToolDefinition tool, IReadOnlyDictionary<string, object> given, out IReadOnlyDictionary<string, object> clean, out string problem)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        clean = result; problem = "";
        foreach (var name in given.Keys)
            if (tool.Parameters.All(p => p.Name != name)) { problem = $"parâmetro desconhecido '{name}'"; return false; }
        foreach (var p in tool.Parameters)
        {
            if (!given.TryGetValue(p.Name, out var value))
            {
                if (p.Required) { problem = $"falta '{p.Name}'"; return false; }
                continue;
            }
            object? ok = (p.Kind, value) switch
            {
                (ParameterKind.Text, string s) when s.Length <= p.MaxLength && (p.Allowed.Count == 0 || p.Allowed.Contains(s)) => s,
                (ParameterKind.Number, int i) when i >= p.Min && i <= p.Max => (double)i,
                (ParameterKind.Number, double d) when double.IsFinite(d) && d >= p.Min && d <= p.Max => d,
                (ParameterKind.Flag, bool b) => b,
                _ => null,
            };
            if (ok is null) { problem = $"valor inválido em '{p.Name}'"; return false; }
            result[p.Name] = ok;
        }
        return true;
    }
}
