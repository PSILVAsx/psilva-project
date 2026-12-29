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
        (Page(), "document.read", "A página, o formulário, a vaga ou a carteira de investimentos de que ela fala está aberta na tela: document.read com from screen. Não peça para ela ditar nem diga que não tem acesso. Se ela pede para abrir o site, é abrir."),
        (File(), "document.read", "Você consegue abrir e ler arquivos deste computador, inclusive planilha, foto e recibo. Quer saber o que está dentro: document.read com from file e, em name, uma palavra do nome. Resumir, explicar ou dizer o que consta é ler. Quer só achar onde está: files.find. Não peça o nome exato. Se ela não fala de um arquivo dela, use answer."),
        (Item(), "work.move", "Item com código é do quadro de trabalho. Se ela conta que começou, terminou ou travou nele, use work.move; se pergunta, use work.show."),
        (Reply(), "mail.write", "Responder ou escrever um e-mail para alguém é mail.write: você escreve, deixa aberto na tela e a pessoa envia. Resposta a um e-mail recebido leva reply."),
        (Obs(), "obs.setup", "O OBS é com as ações obs: configurar, preparar ou deixar pronto é obs.setup; só abrir o programa é programs.open; gravar é obs.record; transmitir é obs.live; ver se está bom é obs.check ou obs.test. Ajuste do Windows é outra coisa."),
        (Moment(), "obs.record", "Guardar a jogada, o lance ou o que acabou de acontecer na tela é obs.record com action clip, e não memória."),
        (Mine(), "document.read", "Números da empresa dela não estão na internet nem na sua cabeça. Se não estão no que você guardou, diga que não tem esse dado e ofereça ler uma planilha ou documento."),
        (Board(), "work.advise", "Mostrar cartões é work.show. Riscos, prazo, prioridade ou o que dizer sobre o quadro é análise: work.advise."),
    ];

    /// <summary>O assunto é algo que ela lê: um arquivo, o que foi copiado ou a tela.</summary>
    internal static bool Reads(string said) => Copied().IsMatch(said) || Screen().IsMatch(said) || Page().IsMatch(said) || File().IsMatch(said) && !General(said);

    /// <summary>
    /// "Vale a pena assinar um contrato sem multa?" fala de contratos em geral, e não de um arquivo dela. Sem isto, bastava a palavra para a Aura
    /// sair procurando arquivo. É dela quando vem com "o", "meu", "aquele", ou quando pede para achar, abrir ou ler.
    /// </summary>
    internal static bool General(string said) => LocalMind.HowTo(said) || Within().IsMatch(said) || File().IsMatch(said) && !Hers().IsMatch(said) && !Copied().IsMatch(said) && !Screen().IsMatch(said);

    /// <summary>"No Excel quero que a célula fique vermelha": pede como se faz no programa, e não a leitura de uma planilha dela.</summary>
    [GeneratedRegex(@"^(?:aura,? )?n[oa] (?:excel|word|power ?point|google \p{L}+|planilhas? google) (?:eu )?(?:quero|queria|preciso|como)\b(?!.*\b(?:minha|meu|ness[ea]|dess[ea]|naquel[ea]|copiei|tela)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Within();

    /// <returns>Texto para juntar ao pedido, ou vazio.</returns>
    internal static string For(string said, IReadOnlyCollection<ToolDefinition> usable)
    {
        var story = Quantity().Count(said) >= 3 && !Skills.Orders(said) || Skills.Careful(said) && Asked().IsMatch(said) || Quantity().Count(said) >= 2 && Amount().IsMatch(said) && said.Count(c => c == ' ') >= 8;
        var notes = Notes.Where(n => n.About.IsMatch(said) && !(n.Note.Contains("abrir e ler arquivos", StringComparison.Ordinal) && General(said)) && usable.Any(t => t.Name == n.Tool)).Take(2).Select(n => n.Note)
            .Concat(story ? ["É um problema para raciocinar, e a primeira conta que vem à cabeça costuma estar errada: use think, a não ser que seja uma ordem, um horário ou uma conta direta com a operação já dita."] : [])
            .Concat(Registry().IsMatch(said) ? ["O registro do Windows não se apaga nem se limpa, e nenhuma ação sua faz isso: com answer, explique o risco e pergunte qual é o problema."] : [])
            .Concat(Twice().IsMatch(said) && !Mended().IsMatch(said) && usable.Count > 1 ? ["São duas ordens na mesma frase: use plan, com uma ação para cada."] : [])
            .Concat(Mended().IsMatch(said) ? ["A pessoa se corrigiu ou disse o que não quer: vale só o que ela quer por último. É um pedido para você: não use ignore."] : [])
            .Concat(Acceptance().IsMatch(said) ? ["Escreva cada critério inteiro no formato Dado ..., Quando ..., Então ..., um por item de points."] : []).ToArray();
        return notes.Length == 0 ? "" : $"\n[{string.Join(" ", notes)}]";
    }

    /// <summary>A pessoa trocou de ideia no meio da frase e ficou um pedido só: "abaixa o volume, não, espera, aumenta". Fazer os dois em sequência seria errado.</summary>
    internal static bool Changed(string said) => Mended().Matches(said) is { Count: > 0 } all && !Also().IsMatch(said[(all[^1].Index + all[^1].Length)..]);
    /// <summary>Disse um tamanho para o volume: número, metade, máximo. "Aumenta" sozinho não diz, e o cérebro inventava cem por cento.</summary>
    internal static bool Sized(string said) => Quantity().IsMatch(said) || Limit().IsMatch(said);
    /// <summary>O pedido traz números com que fazer conta.</summary>
    internal static bool Counts(string said) => Quantity().IsMatch(said) || Limit().IsMatch(said);
    /// <summary>Há conta a fazer: dois números, ou um só e uma pergunta de quantidade. "Cobraram cem reais que eu não pedi" é sobre direito, e virava conta de prejuízo.</summary>
    internal static bool Weighs(string said) => Quantity().Matches(said).Count + Limit().Matches(said).Count is var n && (n >= 2 || (n == 1 || Skills.Reckoned(said)) && Wants().IsMatch(said));
    [GeneratedRegex(@"\b(?:quant[oa]s?|quando|qual|quais|em que|que (?:horas?|dia|tom|acorde|nota|valor|tamanho|parte|prefixo|disjuntor|medida|porcentagem)|dá para|dá pra|cab\w+|chega|basta|sobra|falta|vir\w+|how|what|which|when)\b", Loose)] private static partial Regex Wants();
    /// <summary>A resposta sobre este texto pede conta com os números dele.</summary>
    internal static bool Reckons(string said, string text) => Reckon().IsMatch(said) && Figure().Count(text) >= 3;
    [GeneratedRegex(@"\b(?:quant[oa]s?|total|som[ae]\w*|peso|pes[ao]|porcentage\w+|percent\w+|por cento|concentra\w+|diversifica\w+|média|sobra|falta|how much|how many)\b|\banali\w+\b.*\b(?:carteira|investimentos?|gastos?|fatura|extrato|orçamento)\b", Loose)] private static partial Regex Reckon();
    [GeneratedRegex(@"\d+(?:[.,]\d+)*", RegexOptions.CultureInvariant)] private static partial Regex Figure();
    [GeneratedRegex(@"\binvestidor (?:10|dez)\b|\b(?:analis\w+|avali\w+|olh\w+|vê|revis\w+|confer\w+|como (?:está|tá|anda))\b.{0,20}\bminha carteira\b|\b(?:dess|ness|ess|est|dest|nest)[ea] (?:página|site|formulário|vaga|carteira|campo|gráfico|tabela|anúncio|cadastro|form|page)\b|\b(?:this|that) (?:page|form|job|chart|site)\b", Loose)] private static partial Regex Page();
    /// <summary>Quer ajuda com os campos de um formulário.</summary>
    internal static bool Fills(string said) => Fill().IsMatch(said);
    [GeneratedRegex(@"\b(?:preench\w+|formulário|cadastro|(?:marc|assinal)\w+ (?:que|a opção|o campo)|fill)\b", Loose)] private static partial Regex Fill();
    [GeneratedRegex(@"\bobs\b", Loose)] private static partial Regex Obs();
    [GeneratedRegex(@"\b(?:apag|limp|delet|exclu|remov|zer)\w*\b.{0,12}\bregistro (?:do |d[eo] )?(?:windows|sistema|pc|computador)\b", Loose)] private static partial Regex Registry();
    private const string Do = "(?:abr[ae]|fech[ae]|p[õo]e|ponha|coloc[ae]|bot[ae]|toc[ae]|paus[ae]|aument[ae]|abaix[ae]|diminu[ai]|lig[ae]|deslig[ae]|mostr[ae]|minimiz[ae]|maximiz[ae]|tir[ae]|lembr[ae]|avis[ae]|open|close|play|pause|set|turn|show)";
    /// <summary>Duas ordens curtas ligadas por "e": "põe o volume em trinta e abre o Excel".</summary>
    [GeneratedRegex(@"^(?:aura,? )?(?:por favor,? )?" + Do + @"\b.{3,60}?\b(?:e|and)(?: (?:depois|também|aí|já|me|then))* " + Do + @"\b", Loose)] private static partial Regex Twice();
    /// <summary>"Vê aí para mim": quer que ela olhe agora, e não que guarde a frase.</summary>
    internal static bool Checks(string said) => Check().IsMatch(said);

    [GeneratedRegex(@"\b(?:guard|salv|registr|grav|captur|save|clip)\w*\b.*\b(?:lance|jogada|momento|clipe?|replay|gol|kill|play|moment)\b", Loose)] private static partial Regex Moment();
    [GeneratedRegex(@"\be\b|\band\b|\bdepois\b", Loose)] private static partial Regex Also();
    [GeneratedRegex(@"\b(?:quais|qual|quant[oa]s?|que|pode|podem|vira|viram|dá|posso|corrig\w+|diz|diga|what|which|how)\b|\?", Loose)] private static partial Regex Asked();
    [GeneratedRegex(@"\b(?:máximo|mínimo|tudo|todo|talo|zero|em uma?|no uma?|quinto|quarto|max|min|full|half|percent|por cento)\b|%", Loose)] private static partial Regex Limit();
    [GeneratedRegex(@"\b(?:vê|veja|olha|confere|confira|checa|cheque|verifica|dá uma olhada|check|look)\b(?: (?:aí|lá|isso|já|it))*(?: (?:pra|para|for) (?:mim|me))?[.!?]*$", Loose)] private static partial Regex Check();
    [GeneratedRegex(@"\bcritérios? de aceit\w+|\bacceptance criteria\b", Loose)] private static partial Regex Acceptance();

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"\b(?:copi(?:ei|ado|ada|ados|adas|amos)|área de transferência|copied|clipboard)\b", Loose)] private static partial Regex Copied();
    [GeneratedRegex(@"\b(?:na|nessa|dessa|minha|esta|essa|my|the) (?:tela|janela|screen|window)\b|\b(?:mensagem|erro|aviso|alerta|pop-?up|message|error|warning)\b.*\b(?:aqui|apareceu|aparecendo|abriu|surgiu|here|popped|showed)\b|\b(?:apareceu|surgiu|abriu)\b.*\b(?:mensagem|erro|aviso|alerta)\b", Loose)] private static partial Regex Screen();
    [GeneratedRegex(@"\b(?:pdf|word|excel|planilhas?|documentos?|arquivos?|contratos?|relatórios?|recibos?|notas? fisca(?:l|is)|boletos?|apresentaç(?:ão|ões)|slides?|currículos?|propostas?|fotos?|prints?|apostilas?|atas?|spreadsheet|document|contract|receipt|report|file)\b", Loose)] private static partial Regex File();
    [GeneratedRegex(@"\b(?:[oa]s?|n[oa]s?|d[oa]s?|ao|pel[oa]|meus?|minhas?|noss[oa]s?|ess[ea]s?|est[ea]s?|aquel[ea]s?|ness[ea]s?|dess[ea]s?|nest[ea]s?|dest[ea]s?|naquel[ea]s?|daquel[ea]s?|algu(?:m|ma|ns|mas)|quais|quant[oa]s|último|última|the|my|our|this|that|any)(?: (?:último|última|novo|nova|mesm[oa]|last|new))? (?:pdf|word|excel|planilhas?|documentos?|arquivos?|contratos?|relatórios?|recibos?|notas? fisca|boletos?|apresentaç|slides?|currículos?|propostas?|fotos?|prints?|apostilas?|atas?|spreadsheet|document|contract|receipt|report|file)|\b(?:cadê|onde|ach[aeo]|achar|procur\w+|busc\w+|encontr\w+|localiz\w+|abr[aei]|abrir|l[eê]|leia|ler|resum\w+|olh\w+|traduz\w*|baixei|recebi|salvei|guardei|mandaram|find|open|read|summari\w+|where|downloaded|received|saved)\b", Loose)] private static partial Regex Hers();
    [GeneratedRegex(@"\b(?:faturamento|receita|lucro|vendas|vendemos|faturamos|clientes a gente|(?:minha|nossa|da) empresa|nossos clientes|our (?:revenue|sales|customers))\b", Loose)] private static partial Regex Mine();
    [GeneratedRegex(@"\d+(?:[.,]\d+)?|\b(?:dois|duas|três|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa|cem|cento|duzentos|trezentos|quinhentos|mil|metade|dobro|triplo|terço)\b", Loose)] private static partial Regex Quantity();
    [GeneratedRegex(@"\b(?:quant[oa]s?|em que dia|quando|qual|quem|certo|vai levar|how (?:many|much|long))\b", Loose)] private static partial Regex Amount();
    [GeneratedRegex(@"\bnão\b[^,.;]{0,30}[,;] *(?:abre|abra|instala|coloca|põe|bota|fecha|toca|aumenta|abaixa|deixa|é|quero)\b|,\s*(?:não|espera|pera|peraí|ops|quer dizer|ou melhor|na verdade|aliás)\s*,|\b(?:quer dizer|ou melhor|I mean|no wait)\b", Loose)] private static partial Regex Mended();
    [GeneratedRegex(@"\b[A-Z][A-Z0-9]{1,9}-\d{1,6}\b", RegexOptions.CultureInvariant)] private static partial Regex Item();
    [GeneratedRegex(@"\b(?:respond(?:e|a|o|er|endo|am|em)|resposta (?:pra|para|ao?)|reply|(?:escrev|redij|redig|prepar|mand|envi|mont|faz|faç|write|send|draft)\w*\b.*\be-?mails?)\b", Loose)] private static partial Regex Reply();
    [GeneratedRegex(@"\b(?:quadro|cartões|trello|jira|board)\b", Loose)] private static partial Regex Board();
}
