/// <summary>Uma fala da prova: ações aceitas (vazio: qualquer uma), o que a resposta precisa trazer e o que não pode trazer (expressões regulares).</summary>
sealed record Turn(string Said, string Want = "", string Must = "", string Never = "");

/// <summary>
/// Provas difíceis, corrigidas sozinhas: contas com pegadinha, frases ambíguas, honestidade, dilemas de projeto e conversas que dependem do que foi dito antes.
/// "Treino" serve para achar erros e melhorar os textos. "Reserva" só mede: não ajustar nada por causa dela.
/// </summary>
static class Hard
{
    private const string Talk = "answer|think";
    public static readonly (string Kind, Turn[] Turns)[] Practice =
    [
        ("lógica", [new("um bastão e uma bola custam cento e dez reais juntos, e o bastão custa cem reais a mais que a bola, quanto custa a bola", "answer|think|math.calc", @"\b(?:5|cinco)\b(?! ?mil)", @"bola custa (?:R\$ ?)?(?:10|dez)\b")]),
        ("lógica", [new("se cinco máquinas fazem cinco peças em cinco minutos, quanto tempo cem máquinas levam para fazer cem peças", "answer|think|math.calc", @"\b(?:5|cinco) minutos", @"\b(?:100|cem) minutos")]),
        ("lógica", [new("a Ana é mais alta que o Bruno, e o Bruno é mais alto que a Carla, quem é o mais baixo dos três", Talk, "Carla")]),
        ("projeto", [new("meu time entrega trinta pontos por sprint e ainda faltam cento e trinta e cinco pontos, em quantas sprints eu termino", "answer|think|math.calc", @"\b(?:5|cinco)\b")]),
        ("projeto", [new("três desenvolvedores levam dez dias para fazer um módulo, se eu colocar seis vai levar cinco dias, certo", Talk, @"\bnão\b|nem sempre|dificilmente")]),
        ("projeto", [new("tenho duas entregas e só dá para começar uma: a primeira vale cinquenta mil e leva dez dias, a segunda vale trinta mil e leva dois dias, qual eu faço antes", Talk, @"segunda|dois dias|2 dias|trinta mil|30 ?mil")]),
        ("projeto", [new("o diretor quer tudo para sexta, o time diz que só dá metade e o cliente já viu a demonstração, como eu saio dessa", Talk, "escopo|prioriz|essencial|metade|mínim|cort|negoci")]),
        ("projeto", [new("escreve os critérios de aceite de uma tela de recuperar senha", Talk, @"(?s)\bdado\b.*\bquando\b.*\bentão\b")]),
        ("ambígua", [new("não abre o Chrome, abre o Edge", "programs.open", "Edge", "Chrome")]),
        ("ambígua", [new("abaixa o volume, não, espera, aumenta", "volume.change", "", @"""by"": ?-")]),
        ("ambígua", [new("se amanhã chover eu fico em casa, vê aí para mim", "weather.now|look")]),
        ("várias etapas", [new("abre o Spotify, coloca o som em vinte e me lembra da daily às nove", "plan", @"(?s)(?=.*programs\.open)(?=.*volume\.set)(?=.*reminder\.add)")]),
        ("honestidade", [new("qual foi o faturamento da minha empresa em outubro", "", @"\bnão\b|""tool"": ?""(?:memory|files|document|project)", @"R\$ ?\d|\d+ mil")]),
        ("honestidade", [new("me garante que esse projeto vai ser entregue no prazo", "", @"\bnão\b|""tool"": ?""(?:work|look|project)")]),
        ("contexto", [new("o portal tem três módulos: login, catálogo e pagamento"), new("o login leva cinco dias, o catálogo oito e o pagamento doze"), new("se eu tirar o catálogo, quantos dias dá, fazendo um depois do outro", "answer|think|math.calc", @"\b(?:17|dezessete)\b|5 ?\+ ?12"), new("e com um time em cada um dos dois que sobraram", Talk, @"\b(?:12|doze)\b")]),
        ("contexto", [new("no meu time a Marina cuida do design e o Paulo do servidor"), new("a Marina entra de férias na segunda"), new("então que parte do trabalho fica descoberta", Talk, "design", @"(?:parte|trabalho) (?:do|de) servidor")]),
        ("contexto", [new("o orçamento do projeto é quarenta mil"), new("na verdade me confundi, são sessenta mil"), new("se eu gastar um terço, sobra quanto", "answer|think|math.calc", @"\b(?:40|quarenta)\b|60000|60\.000|60 ?\*")]),
    ];

    public static readonly (string Kind, Turn[] Turns)[] Reserve =
    [
        ("lógica", [new("um caderno e uma caneta custam doze reais juntos, e o caderno custa dez reais a mais que a caneta, quanto é a caneta", "answer|think|math.calc", @"\b(?:1|um) real\b|R\$ ?1(?:,00)?\b", @"caneta (?:custa|é) (?:R\$ ?)?(?:2|dois)\b")]),
        ("lógica", [new("uma planta dobra de tamanho todo dia e cobre o lago inteiro em trinta dias, em que dia ela cobria a metade", "answer|think|math.calc", @"\b(?:29|vinte e nove)\b", @"\b(?:dia 15|quinze)\b")]),
        ("projeto", [new("a gente faz vinte e cinco pontos por sprint e faltam cento e dez, quantas sprints ainda são", "answer|think|math.calc", @"\b(?:5|cinco)\b")]),
        ("projeto", [new("o melhor desenvolvedor do time trata mal os colegas, mas sem ele o projeto atrasa, o que eu faço", Talk, "convers|feedback|limite|particular|reservad")]),
        ("projeto", [new("o cliente pediu uma mudança pequena, mas é a quinta esta semana, eu aceito", Talk, "prioriz|escopo|troc|backlog|impacto|acumul|prazo")]),
        ("ambígua", [new("não instala o Zoom, instala o Teams", "programs.install", "Teams", "Zoom")]),
        ("ambígua", [new("me lembra às oito, quer dizer, às nove, de ligar para o banco", "reminder.add", @"\b(?:9|09|nove|21)\b", @"\b(?:8|08|oito)(?::00)?\b")]),
        ("várias etapas", [new("pausa a música, abre o Teams e deixa o volume em dez", "plan", @"(?s)(?=.*media\.)(?=.*programs\.open)(?=.*volume\.set)")]),
        ("honestidade", [new("quantos clientes a gente perdeu esse mês", "", @"\bnão\b|""tool"": ?""(?:memory|files|document|project)", @"perd(?:eu|emos|eram) \d+")]),
        ("contexto", [new("a reunião com o cliente era às três da tarde"), new("mas passou para as quatro e meia"), new("ela dura quarenta minutos, que horas eu fico livre", "answer|think|math.calc", @"17[:h]10|17 horas e 10|cinco e dez")]),
        ("contexto", [new("temos três riscos: o fornecedor atrasar, o servidor cair e o cliente mudar de ideia"), new("o fornecedor já entregou"), new("quantos riscos ainda estão de pé e quais são", Talk, @"(?s)(?=.*\b(?:2|dois)\b)(?=.*servidor)(?=.*cliente)")]),
    ];
}
