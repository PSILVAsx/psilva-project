using System.Text.RegularExpressions;
using Aura.Core.Tools;

namespace Aura.Brain;

/// <summary>
/// Lembretes do que ela consegue ver, só quando a frase toca no assunto. Com mais de cem ações na lista, os cérebros menores
/// diziam "não tenho acesso a arquivos" tendo a ação de ler. O lembrete não escolhe nada: quem decide é o cérebro.
/// </summary>
internal static partial class Able
{
    private static readonly (Regex About, string Tool, string Note)[] Notes =
    [
        (Copied(), "document.read", "Você consegue ler o que a pessoa copiou: document.read com from copied. Não peça para ela colar."),
        (Screen(), "document.read", "Você consegue ler o que está na tela dela agora: document.read com from screen. Mensagem, aviso ou erro que apareceu está na tela. Não peça para ela ditar."),
        (File(), "document.read", "Você consegue abrir e ler arquivos deste computador, inclusive planilha, foto e recibo. Quer saber o que está dentro: document.read com from file e, em name, uma palavra do nome. Quer só achar onde está: files.find. Não peça o nome exato. Se ela não fala de um arquivo dela, use answer."),
        (Item(), "work.move", "Item com código é do quadro de trabalho. Se ela conta que começou, terminou ou travou nele, use work.move; se pergunta, use work.show."),
        (Board(), "work.advise", "Mostrar cartões é work.show. Riscos, prazo, prioridade ou o que dizer sobre o quadro é análise: work.advise."),
    ];

    /// <returns>Texto para juntar ao pedido, ou vazio.</returns>
    internal static string For(string said, IReadOnlyCollection<ToolDefinition> usable)
    {
        var notes = Notes.Where(n => n.About.IsMatch(said) && usable.Any(t => t.Name == n.Tool)).Take(2).Select(n => n.Note).ToArray();
        return notes.Length == 0 ? "" : $"\n[{string.Join(" ", notes)}]";
    }

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"\b(?:copi(?:ei|ado|ada|ados|adas|amos)|área de transferência|copied|clipboard)\b", Loose)] private static partial Regex Copied();
    [GeneratedRegex(@"\b(?:na|nessa|dessa|minha|esta|essa|my|the) (?:tela|janela|screen|window)\b|\b(?:mensagem|erro|aviso|alerta|pop-?up|message|error|warning)\b.*\b(?:aqui|apareceu|aparecendo|abriu|surgiu|here|popped|showed)\b|\b(?:apareceu|surgiu|abriu)\b.*\b(?:mensagem|erro|aviso|alerta)\b", Loose)] private static partial Regex Screen();
    [GeneratedRegex(@"\b(?:pdf|word|excel|planilhas?|documentos?|arquivos?|contratos?|relatórios?|recibos?|notas? fisca(?:l|is)|boletos?|apresentaç(?:ão|ões)|slides?|currículos?|propostas?|fotos?|prints?|apostilas?|atas?|spreadsheet|document|contract|receipt|report|file)\b", Loose)] private static partial Regex File();
    [GeneratedRegex(@"\b[A-Z][A-Z0-9]{1,9}-\d{1,6}\b", RegexOptions.CultureInvariant)] private static partial Regex Item();
    [GeneratedRegex(@"\b(?:quadro|sprint|backlog|trello|jira|board)\b", Loose)] private static partial Regex Board();
}
