using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Diagrams;

/// <param name="Kind">Nulo: o cérebro escolhe o tipo.</param>
/// <param name="Current">Diagrama a mudar; nulo para um novo.</param>
public sealed record DraftOrder(Utterance Heard, string? Kind, Diagram? Current);
/// <param name="Note">O que ele supôs ou o que falta no processo, em uma frase.</param>
public sealed record Draft(Diagram? Diagram, string? Note);

/// <summary>Quem transforma uma descrição falada em diagrama. Devolve só dados; quem desenha e salva é o programa.</summary>
public interface IDrafter
{
    /// <summary>Por que não dá para desenhar agora, ou nulo.</summary>
    ToolResult? Unavailable(string language);
    /// <param name="partial">O que já deu para entender, enquanto ainda escreve.</param>
    Task<Draft> DraftAsync(DraftOrder order, Action<Diagram> partial, CancellationToken cancellation);
}

/// <summary>
/// O diagrama aberto. Fica entre o programa e a tela para saber quando ele deixou de aparecer:
/// limpar a tela ou abrir o mapa esconde o diagrama, mas não o perde.
/// </summary>
public sealed class Board(IDisplay screen) : IDisplay
{
    private const int KeepUndo = 20; private readonly Lock _gate = new(); private readonly List<Diagram> _before = [];
    public Diagram? Current { get; private set; }
    public bool Shown { get; private set; }

    public void Send(UiMessage message)
    {
        if (message is ClearMessage or MapMessage { Action: "show" }) Shown = false;
        screen.Send(message);
    }

    /// <summary>Um diagrama novo começa a sua própria história; uma mudança entra na do atual.</summary>
    public void Put(Diagram diagram, bool fresh = false)
    {
        lock (_gate) { if (fresh) _before.Clear(); else if (Current is not null && Current != diagram) { _before.Add(Current); if (_before.Count > KeepUndo) _before.RemoveAt(0); } Current = diagram; }
        Show();
    }
    public bool Undo()
    {
        lock (_gate) { if (_before.Count == 0) return false; Current = _before[^1]; _before.RemoveAt(_before.Count - 1); }
        Show(); return true;
    }
    public bool Show() { if (Current is not { } d) return false; Shown = true; Draw(d, false); return true; }
    public void Hide() { Shown = false; screen.Send(new DiagramMessage("close")); }
    /// <summary>Rascunho enquanto o cérebro escreve: aparece, mas não vira o diagrama atual.</summary>
    public void Sketch(Diagram d) => Draw(d, true);
    /// <summary>O desenho parou no meio: volta o que havia antes.</summary>
    public void Restore() { if (Shown) Show(); else screen.Send(new DiagramMessage("close")); }
    private void Draw(Diagram d, bool draft) => screen.Send(new DiagramMessage("show") { Title = d.Title, Scene = Layout.Of(d), Draft = draft });
}
