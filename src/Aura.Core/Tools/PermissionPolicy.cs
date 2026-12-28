namespace Aura.Core.Tools;

public enum Permission { Allow, ConfirmByVoice, Deny }

/// <summary>Única tabela que decide o que pode rodar. Ver docs/04-permissoes.md.</summary>
public sealed class PermissionPolicy(Func<bool>? networkAllowed = null)
{
    public Permission Evaluate(ToolDefinition tool, CallOrigin origin) => (tool.Risk, origin) switch
    {
        (Risk.Forbidden, _) => Permission.Deny,
        (Risk.Sensitive, CallOrigin.Proactive) => Permission.Deny,       // a AURA nunca age sozinha em algo sensível
        (Risk.Sensitive, _) => Permission.ConfirmByVoice,
        (Risk.Network, _) => networkAllowed?.Invoke() ?? true ? Permission.Allow : Permission.Deny,
        (Risk.Reversible, CallOrigin.Proactive) => Permission.Deny,
        _ => Permission.Allow,
    };
}
