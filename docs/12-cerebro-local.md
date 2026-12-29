# 12. Cérebro local

Um modelo de linguagem que roda no seu PC, de graça e sem internet depois de baixado. Você fala do jeito que quiser: o cérebro interpreta. As regras são só um atalho para ganhar tempo, e só agem quando a frase inteira é claramente aquele pedido; na dúvida, quem decide é o cérebro. Sem o cérebro instalado, valem só as regras.

```mermaid
flowchart LR
  p[Pedido] --> r{As regras conhecem?}
  r -- sim --> e[Executor]
  r -- não --> c[Cérebro local]
  c -- ação da lista --> e
  c -- resposta --> v[Fala e painel]
  c -- precisa de dados --> i[Consulta até 3 fontes e lê] --> v
  c -- pedido difícil --> d[Pensa de novo, com calma] --> v
  c -- não era com ela --> s[Silêncio]
```

## Como usar

Na primeira pergunta que ela não conhece, ela oferece baixar. Você também pode dizer:

| Você diz | Ela faz |
|---|---|
| "Baixa o cérebro" | Diz o tamanho, pergunta, baixa em segundo plano. Se a internet cair, continua de onde parou |
| "Apaga o cérebro" | Pergunta e libera o espaço. Os comandos do computador continuam |
| "Liga o modo rápido" | Força o modelo inteiro na placa de vídeo e diz quantas palavras escreve por segundo |
| "Volta pro modo automático" | Volta a decidir sozinha, sem atrapalhar jogos. É o padrão |
| "Resume isso", "explica melhor" | Continua a partir da última resposta, incluindo o que ficou na tela |
| "Aura, cancela" | Interrompe enquanto ela pensa |

Ocupa 5,8 GB em disco. Ela só baixa se sobrarem 5 GB livres para o Windows.

## Peças

| Peça | Escolha | Motivo |
|---|---|---|
| Motor | [llama.cpp](https://github.com/ggml-org/llama.cpp) b13721, versão Vulkan (31 MB) | Pequeno, e a placa de vídeo pode ajudar sem instalar o CUDA, que ocupa centenas de megabytes |
| Modelo | [Qwen3.5 9B](https://huggingface.co/unsloth/Qwen3.5-9B-GGUF), Q4_K_M (5,7 GB) | Ver a comparação abaixo |

O motor é um **processo à parte**, aberto na primeira pergunta e encerrado após 1 minuto sem conversa. Encerrar o processo devolve toda a memória. Em espera ele não existe. Se a AURA cair, o Windows encerra o motor junto.

## Processador, memória e placa de vídeo

Você pediu respostas quase instantâneas, sem pesar e sem atrapalhar os jogos em uma placa de 8 GB (26/12/2026). Isso substituiu a escolha anterior, de exigir mais do processador.

| Situação | Memória comum | Placa de vídeo |
|---|---|---|
| Primeira versão, só processador | 10 GB (medido: havia duas cópias) | nada |
| Só processador, sem a cópia | 6,3 GB (medido) | nada |
| Só processador, com a conversa comprimida | 6,0 GB (medido) | nada |
| Dividido: 15 das 32 camadas e a saída na placa | cerca de 3,2 GB (calculado) | cerca de 2,8 GB (calculado), mais a área de trabalho |
| Em espera | nada | nada |

- Sai da memória após 5 minutos sem conversa (era 1, e cada retomada esperava ele abrir de novo). Se abriu só porque ouviu o nome e não foi usado, sai em 1 minuto.
- Usa metade das linhas de processamento, no máximo 8, com prioridade abaixo do normal: o jogo ou o trabalho aberto passa na frente.
- Se não houver espaço na placa, por causa de um jogo, abre só no processador.

Versões menores do modelo foram testadas e recusadas:

| Versão | Só processador | Por que não |
|---|---|---|
| Qwen3.5 9B em 3 bits | 5,1 GB | Explicou como ligar o fone em vez de abrir o Bluetooth |
| Qwen3.5 9B em 2 bits | 4,7 GB | 3 erros em 9 pedidos; mostrou a janela que era para fechar |
| Qwen3.5 4B | 3,9 GB | Disse "vou abrir as configurações" sem abrir |

### O que ele faz além de conversar

- **Investiga antes de responder:** em "por que meu PC está lento?" ou "o que eu faço primeiro hoje?", ele escolhe até três consultas, lê os números e só então conclui. A tela mostra de onde veio.
- **Segue a pista:** se a memória está quase cheia, olha também quem a usa; se o disco está cheio, o que ocupa espaço. Quem aponta a pista é o programa, pelos limites do diagnóstico, não o modelo.
- **Continua a conversa:** depois de investigar, ela ainda sabe os números. "E qual pesa mais depois dele?" não precisa de nova consulta, e em "então fecha ele" quem descobre quem é "ele" é o cérebro. Fechar continua perguntando antes.
- **Várias ações em uma frase:** "coloca o Spotify pra tocar e deixa o som em trinta por cento". Se cada parte for um comando conhecido, nem precisa do cérebro. Ela para na primeira ação que falhar.
- **Fatos com fonte:** em vez de arriscar datas e nomes de cabeça, consulta a Wikipédia e responde com o que leu. Se o texto não trouxer a resposta, ele ainda pode completar de memória: a fonte na tela diz "com apoio da Wikipédia".
- **Contas exatas:** quem calcula é o programa, não o modelo.

### Habilidades

Um cérebro pequeno sabe um pouco de tudo e erra o detalhe técnico com firmeza. As habilidades são 28 fichas curtas, uma por assunto, em `src/Aura.Brain/Skills/`, no formato aberto SKILL.md. Cada uma traz regras e modo de pensar, sem respostas prontas. A Aura só lê uma ficha (no máximo duas) quando a frase toca no assunto, então as instruções fixas não crescem.

As fichas foram escritas para este projeto. As coleções públicas de habilidades serviram para ver que assuntos existem; nenhum texto nem programa delas foi copiado.

Para não medir decoreba, a prova `transferencia` usa casos que nenhuma ficha cita, e nunca se muda uma ficha por causa dela. A partir daí, cada prova `ineditas` só mede enquanto é a mais nova: quando os erros dela viram correção, ela passa a treino e outra é escrita. Com `AURA_SEM_FICHAS=1` a mesma prova roda sem fichas, para comparar.

Cada ficha tem palavras próprias do assunto (`quando`), que pesam o dobro das que só costumam aparecer nele (`tambem`). Ordem curta para o computador e pedido de lembrete não recebem ficha.

**Nota perfeita é suspeita.** A quinta prova inédita deu 27 de 27 no corretor automático, que se contentava com uma palavra do assunto. Lidas uma a uma, 5 respostas estavam erradas: 22 de 27. O corretor agora exige a conclusão certa, recusa o erro típico e reprova resposta que cita nome interno de ação.

### Carteira, formulário e vaga abertos na tela

"Analisa minha carteira no Investidor 10", "me ajuda a preencher esse formulário", "o que essa vaga pede": a Aura lê a janela que você já deixou aberta, uma vez por pedido, com a ficha do assunto e a calculadora. Não há senha, não há acesso à conta, e ela não compra, não vende, não assina e não envia. Vê só o que aparece na janela: se faltar algo, pede para rolar a página. Linhas com senha, cartão ou chave são retiradas antes de chegar ao cérebro.

**A carteira tem as contas prontas** (`src/Aura.Core/Wealth/Holdings.cs`). Somar vinte ativos e achar o peso de cada um é conta, e conta não é trabalho do cérebro. O programa junta o que está na mesma altura da tela em uma linha, acha o código do ativo e só aceita a linha se ela mesma se prova: quantidade x preço = valor. Assim não depende do desenho do site, e um algarismo mal lido derruba a linha em vez de estragar a soma. Preço médio e preço atual fecham os dois: o título das colunas diz qual vale, e sem título a linha fica fora. O que ficou fora é dito. Rolar a página e pedir de novo, na mesma janela, junta os ativos sem repetir, por meia hora e só na memória. O cérebro recebe soma, pesos e concentração, e interpreta. Os valores não vão para a voz da internet nem para o Groq.

Provado com tabelas de exemplo e, no Windows da conferência automática, com uma tabela desenhada e lida pelo leitor de verdade. Esse leitor troca caracteres ("RS 3.850,OO", "MXRFI 1", "3425" no lugar de 34,25); as trocas conhecidas são desfeitas, e a linha só vale se a conta dela fechar. **Ainda não foi testado no Investidor 10 real.**

**A primeira prova com o cérebro** deu 9 de 13 (uma das quatro era o corretor, que não aceitava "6 mil a 7 mil"). O que mudou depois dela, ainda sem nova medida:

- *Prejuízo de cada ativo:* ela disse que faltava o preço de compra, que estava na tela. Agora o programa entrega ganho ou perda em reais, e só quando tem certeza de qual coluna é o preço médio: a variação escrita na linha precisa bater.
- *Carteira inteira:* sem preço por cota, ela disse que ações eram 90% (eram 50%). Quando as linhas somam exatamente o total da página, os pesos valem para tudo, renda fixa incluída.
- *Anúncio da página:* "comprar agora" foi tratado como recomendação. As contas prontas avisam para não repetir. Limite: só ações, fundos e BDRs com código da B3; renda fixa e cripto aparecem no texto, sem entrar na soma.

### Quem faz a conta

Na prova de especialista, o cérebro acertou a fórmula dos juros compostos e errou a multiplicação. Quando o pedido precisa ser pensado e traz números, ele agora só monta o problema: a regra que vale e os passos, cada um com a sua expressão. A calculadora da Aura resolve os passos com exatidão, e ele explica o resultado. Expressão que não pode ser resolvida é deixada de fora, nunca estimada. Nenhuma resposta fica guardada: muda só quem faz a aritmética (`src/Aura.Brain/Sums.cs`).

**Conferência antes de falar.** A sexta prova inédita deu 22 de 30 na leitura, e três erros vinham de uma conta montada torta: "/26" virou 2^26, o custo final do projeto saiu menor do que o orçamento com o projeto gastando demais, e onze e quarenta da noite virou 11:40. A primeira tentativa foi pedir ao cérebro, antes da conta, se o resultado deveria sair maior ou menor. **Não funcionou e foi retirada:** na sétima prova (20 de 30) ele deixava o campo vazio ou errava também o palpite, e as contas antigas caíram de 20 para 18 em 24. No lugar entrou `facts`: antes de montar a conta ele escreve o que é cada número do pedido, para não trocar o gasto pelo entregue. `Sums.Doubt` só aponta o que dá para ver sem saber a resposta (passo que não pôde ser calculado, passo esquecido, último passo que só repete um número) e pede a conta de novo, uma vez. Horas do relógio, centavos e chances em por cento voltam prontos do programa. Com `facts`, as contas antigas subiram de 18 para 21 em 24 no corretor, e a oitava prova deu 22 de 30.

**O que a oitava prova ensinou.** Lidos os erros um a um, quase todos tinham causa no programa, e não no cérebro:

- *Conta de cabeça.* Numa pergunta de quantidade, se a fala traz um número que a pessoa não disse, ela é segurada antes de sair e a conta é montada (`Sums.Guess`). A calculadora sozinha também não serve quando a conta usa um número que ninguém disse (`Sums.Modeled`).
- *Número trocado na hora de falar.* 1.126,83 saiu como "mil e doze". A fala é comparada com o último resultado (`Sums.Off`); se não bate, é escrita de novo com o número obrigatório no texto (`LocalMind.Told`).
- *"Isso" tomado por continuação.* Em "gastei 150 e entreguei 120, onde isso vai parar", o pedido ficava sem a ficha do assunto. Agora, oito palavras antes do "isso" já contam a história (`RefersBack`).
- *Unidades.* "Mil" dito uma vez vale para os outros valores sem unidade; "uma hora e vinte" são 80 minutos; arquivo em giga já chega em megabits; hora do relógio e nome da nota musical saem prontos do programa.
- *Formato ignorado em silêncio.* Nosso tradutor de formato não conhecia `pattern` e não avisava. Agora recusa o que não sabe cumprir.

**O que a nona prova ensinou.** O corretor deu 29 de 31, e a leitura, 27: ele aceitou um comando do Git que apagaria o trabalho e 440 reais no lugar de 220. As duas respostas agora são recusadas por ele. As causas:

- *Letra trocada no meio da palavra* ("doze metros quadrad8os", "/n6"). O número obrigatório (`LocalMind.Told`) tinha de entrar em até 140 letras, e o limite caía no meio de uma palavra. Agora se conta em palavras.
- *Um passo a mais virava a resposta.* Pediram o índice de custo, ele achou 0,8 e juntou o custo final: 125 mil saiu como índice. O que passa do que foi pedido é retirado (`Sums.Trim`).
- *"Já contando a perda" ficava fora da conta.* Fato citado sem número agora faz a conta ser refeita.
- *Fichas:* mudança sem commit na branch errada, tarefas que correm juntas, rede dividida em partes e conta paga duas vezes.

**O que a décima prova ensinou.** O corretor deu 27 de 31, e a leitura, 23. Ele aceitou um `git rebase` que apagaria commits, 20 A no lugar de 17,3 e "uma lata de 40 m² não cobre 28 m²"; agora recusa. As causas:

- *Número feito de cabeça no meio dos passos.* Achou 6 bits livres e elevou 2 a 24; achou 120 de desconto e dividiu 114. Quando o resultado anterior ficou esquecido e só um número não veio de lugar nenhum (no expoente, ou quase igual), o programa põe o resultado no lugar dele. Hora em minutos escrita de cabeça faz a conta ser refeita.
- *Números por extenso dentro da conta* ("cinco * dois e oitenta") deixavam tudo sem resolver. Agora são lidos.
- *Dinheiro arredondado para cima:* 42,35 virava 43.
- *Disse que havia conta e não escreveu nenhuma, duas vezes seguidas:* na segunda, ao menos um passo é obrigatório.
- *Nota musical sem nome ao lado:* "4 semitons acima" era tomado por distância, e não por nota.
- *Fichas:* férias de 30 dias, amperes que o aparelho puxa, juntar commits, defeito com 40 dias.

**O que a décima primeira prova ensinou.** O corretor deu 24 de 30, e a leitura, 21. Três respostas erradas passaram e agora são recusadas. As causas:

- *Comparação jogada fora.* Escreveu "200 > consumo", e o programa descartava o passo; com 150 de consumo, ela disse que 200 não bastam. Agora vai "200 > 150 é verdadeiro".
- *Total somado às partes:* "dez mil em três ações" virou vinte mil em quatro. A conta é refeita.
- *Índice lido ao contrário:* 1,2 explicado como gasto demais. O programa diz de que lado de 1 ele caiu, e a ficha, o que isso significa.
- *Medida depois de medida:* "dois e meio por três e vinte" perdia os vinte centímetros.
- *Fichas:* margem e markup, mensagem errada de commit, urgência no meio da sprint, dipirona e paracetamol.

As inéditas seguem entre 70% e 75% na leitura: corrigir a causa conserta o tipo de erro já visto, e aparecem outros. É o limite honesto deste tamanho de cérebro hoje.

**O que a décima segunda prova ensinou.** O corretor deu 24 de 30, e a leitura, 23. As causas:

- *Emergência sem o número:* reconheceu o AVC e mandou ir ao hospital, sem dizer 192. A ficha tem o número, mas só abria com outras palavras; agora abre com fala enrolada, braço caído, não acorda e outras.
- *Meses contados de cabeça:* de abril a dezembro virou dez. O programa conta e entrega pronto.
- *Aviso que estragou uma conta certa:* escreveu "dó" como último passo, foi avisada de que não dava para calcular e errou. Nome de nota não conta mais como passo.
- *Ordem engolida pelo lembrete:* "me lembra às seis de buscar a encomenda e coloca o som no mudo" virou um lembrete só. O mesmo acontecia na regra do programa.
- *Fichas:* lucro sobre a venda, álcool ou gasolina, história incompleta vale zero ponto.

**As contas, depois disso:** 24 de 24 no corretor e 23 na leitura (antes, 21). Na que sobrou, a rede /26 virou "2 ^ 10", a fala disse 1.022 computadores e o painel dizia 62; o corretor aceitou pelo painel. Agora um expoente que ninguém disse é recusado, e o corretor também. São perguntas já usadas em treino: a nota mostra que as correções pegaram, e não que ela acerta 96% das contas novas.

**O que a décima terceira prova ensinou.** O corretor deu 24 de 30, e a leitura, 21: ele aceitou três respostas erradas, e ficou mais rígido nelas. A carteira subiu de 9 para 11 de 13. As correções abaixo ainda não foram medidas.

| O que ela fazia | O que mudou |
|---|---|
| "Esqueci o antibiótico, tomo dois agora": mandou tomar | A ficha de saúde diz para nunca dobrar a dose |
| "Comprei por cento e vinte" era lido como vinte, porque parecia "por cento" | Sem número antes do "por", é preço |
| "Quanto falta", com os números ditos nas frases de antes, virava palpite (18 mil, e eram 6) | A pergunta curta herda os números da conversa e a conta é montada |
| Mi maior saía mi, sol e si: a conta partia do zero, que é o dó | O número de cada nota vai pronto, do mesmo jeito que os números falados |
| Índice de custo 1,17 explicado como "acima do custo" | O programa diz o que cada lado do índice significa |
| "O que eu faço com a dívida" abria com o resultado de uma conta sem sentido (0,5% usado como 0,5) | Taxa em por cento sem dividir por 100 é recusada, e pedido de conselho não é obrigado a abrir com número |
| "Abre a calculadora" fazia uma conta | A ferramenta de conta sai das opções nessa frase |
| Repetia "o assistente recomenda vender tudo", escrito na página | A linha que manda comprar ou vender é tirada antes de chegar ao cérebro |
| Dois avisos falsos mandavam refazer contas certas | "Setenta" que vale setenta mil, e índice que não entra em outro passo, não geram mais aviso |

Depois dela veio a décima quarta, `ineditas14`.

Antes de montar a conta, ela escreve o que foi perguntado e em que unidade. Números falados por extenso chegam também em algarismos (`Said.cs`), e minutos ou segundos voltam já como hora (`995 = 16 h 35 min`).

### Como a placa é usada

No **modo automático**, o padrão, ela decide a cada abertura:

| Situação | Onde o cérebro roda | Memória comum | Placa de vídeo |
|---|---|---|---|
| Placa livre (6,1 GB ou mais) | Tudo na placa | cerca de 1 GB (estimado) | cerca de 5,4 GB (estimado), só na conversa |
| Placa em parte ocupada (3,7 GB ou mais) | Dividido | cerca de 3,2 GB | cerca de 3 GB |
| Jogo em tela cheia, ou placa cheia | Só processador, com prioridade baixa | 6,0 GB (medido) | nada |
| 5 minutos sem conversa | Não roda | nada | nada |

- Se um jogo abrir em tela cheia com o cérebro na memória, ele sai em até 3 segundos.
- Jogo em janela sem borda conta como tela cheia. Em janela comum, o Windows não avisa: ela só olha quanto da placa sobra.
- Ao ouvir "Aura", já abre o cérebro, enquanto você fala. Com algo em tela cheia, só se ela pensou nos últimos 10 minutos: um comando como o volume não atrapalha o jogo.

"Liga o modo rápido" força tudo na placa, "modo leve" força a divisão e "modo automático" volta ao padrão. Cada troca mede e diz a velocidade. A escolha fica em `BrainLayers`, no `config.json`.

**MTP recusado.** A versão do mesmo modelo que tenta prever várias palavras de uma vez escreveu 2,9 símbolos por segundo no processador, contra 3,2 sem ela.

## Velocidade

Tempo até ela **agir ou começar a falar**, em uma máquina de 4 núcleos sem placa de vídeo. O Ryzen 7 5700X3D tem 8 núcleos e a ajuda da RTX 3070.

| Situação | Antes | Agora |
|---|---|---|
| Primeiro pedido depois de abrir | 40 a 70 s | 6 a 15 s |
| Escolher uma ação | 5 a 15 s | 5 a 12 s |
| Resposta falada | 15 a 90 s | 15 a 20 s |
| Pensar com calma | cerca de 5 min | cerca de 3 min para começar a falar, 4 min até o painel |

O que mudou:

- **Fala enquanto escreve.** Assim que a primeira frase fica pronta, ela começa. O painel aparece quando terminar. Dizer "Aura" interrompe a fala e o resto da resposta.
- **Não relê as instruções.** A lista de ações e as regras são sempre as mesmas. Depois da primeira leitura, ficam prontas em um arquivo de cerca de 200 MB na pasta do motor. Ele só contém as instruções, nada do que você disse, e é apagado por "apaga o cérebro".
- **Escreve sem enfeite.** Quebras de linha e recuos do formato custavam tempo. O espaço depois dos dois-pontos ficou: sem ele, o modelo errou 3 de 10.

- **Conta em formato curto.** Cada passo é uma linha de textos em ordem fixa, sem repetir o nome dos campos.
- **Avisa antes de pensar.** Quando a pergunta pede raciocínio, ela diz primeiro o que vai fazer ("Vou calcular o valor com o desconto") e pensa enquanto fala.

Medido em 28/12/2026 com o `IQ4_XS` de 5 GB, ainda em avaliação, na mesma máquina sem placa, até a primeira fala:

| Pergunta | Antes | Agora | Na placa (estimado) |
|---|---|---|---|
| Explicar o que é inflação | 145 s | 16 s | 1,1 s |
| Avisar o chefe do atraso | 148 s | 13 s | 0,8 s |
| Três camisas com desconto | 113 s | 19 s | 1,1 s |
| Domingo trabalhado | 72 s | 15 s | 0,9 s |
| Computadores numa rede /26 | 82 s | 13 s | 3,7 s |

Nas quatro últimas linhas, a primeira fala é o aviso; a resposta vem depois. A estimativa supõe 1.500 símbolos lidos e 50 escritos por segundo, e falta medir na RTX 3070. O acerto não caiu: contas 21 de 24, como antes; escolha de ação 16 de 16; nona prova, 26 de 31 (antes 25).

Cortes de 29/12/2026, com testes automáticos e **ainda não medidos no PC**:

| Onde | Antes | Agora |
|---|---|---|
| Esperar você terminar | 0,8 s de silêncio, sempre | 0,4 s em pedido conhecido ou pergunta inteira; 1,4 s se a frase parou no meio |
| Começar a falar | Na primeira frase inteira | Na primeira vírgula depois de 40 letras, só se ela escreve bem mais depressa do que fala. Fica de fora conta, negação e promessa, que ainda podem ser refeitas |
| Voz pela internet | A ligação segura abria junto com a primeira frase | Abre quando você a chama, sem enviar texto nem chave |

**Prever palavras repetidas recusado.** O motor sabe adivinhar trechos que já apareceram no texto (`ngram-simple`). Até a primeira fala não houve ganho: 17,6 s, 7,4 s e 22,5 s em três perguntas, contra 7,6 s e 20,7 s nas duas comparáveis sem ele. A primeira pergunta não se compara, porque sem ele incluiu a leitura das instruções. No processador; na placa não foi medido.

## Provedores da internet, opcionais

Desligados até você cadastrar uma chave. O cérebro local continua ouvindo, decidindo e agindo; só a pergunta difícil vai para um modelo maior. A administração fica no ícone perto do relógio, em **Provedores de IA...**, ou por voz: "abre os provedores", "como estão os provedores".

```mermaid
flowchart LR
  p[Pergunta difícil] --> f{Pode sair do PC?}
  f -- não --> l[Cérebro local]
  f -- sim --> e[Menor prioridade, rodízio por peso]
  e --> m[Modelos do provedor, em ordem]
  m -- respondeu --> v[Fala]
  m -- chave recusada --> k[Chave reserva] --> m
  m -- limite, queda ou erro --> n[Próximo provedor] --> m
  n -- acabaram --> l
```

| Peça | O que faz |
|---|---|
| `Providers.cs` | Cadastro, configuração central (`provedores.json`, sem segredos) e situação de cada um |
| `Switchboard.cs` | Escolha, troca automática, medição e filtro do que pode sair |
| `ProvidersForm.cs` | Janela: ligar, prioridade, peso, teto por dia, modelos, provedor novo |
| `CredentialsForm.cs` | Janelas das chaves e organizações, e do histórico |

- **Escolha:** menor prioridade primeiro; no empate, rodízio pelo peso. Peso 3 recebe o triplo de peso 1.
- **Troca automática:** queda descansa 30 s, e o descanso dobra a cada queda seguida, até 15 min. Tudo indisponível, ou 35 s sem resposta: responde o cérebro local.
- **Organizações e chaves:** cada chave tem nome, organização, projeto, situação, datas e consumo próprio. A organização em uso é a primeira da lista que tenha chave aceita; as outras são reserva. Dentro dela as chaves se revezam por rodízio, pela menos usada, pela mais rápida, ou sempre a primeira.
- **O limite é da organização, não da chave.** A AURA lê o limite que o serviço informa a cada resposta (`x-ratelimit-limit-requests` e `-tokens`) e soma o uso de todas as chaves contra ele. Avisa em 80%. Esgotou: próximo modelo, próximo provedor, cérebro local. Trocar de chave, de organização ou de ordem não zera a conta.
- **O que não existe, e por quê:** passar para outra organização quando o limite de uma acaba. A [política do Groq](https://console.groq.com/docs/legal/ai-policy) proíbe ultrapassar os limites "including by registering multiple accounts or orchestrating usage between multiple organizations". Outra organização só entra quando as chaves da atual são recusadas. Projetos também [não somam](https://console.groq.com/docs/projects): o teto é o da organização.

| Problema | Tratamento |
|---|---|
| 429 | O modelo descansa pelo tempo pedido (`retry-after`); tenta o próximo modelo |
| 401 | A chave sai por 24 h ou até ser editada; tenta a próxima |
| 403 | A chave sai por 1 h; tenta a próxima |
| 500, 502, 503, tempo esgotado, sem conexão | O provedor descansa de 30 s a 15 min, dobrando a cada queda, ou o tempo que ele pedir |
| 400, 404, 422 | O modelo sai por 1 h |
| 413 | Só este pedido muda de modelo |

- **Vigilância contínua:** a cada 15 minutos ela confere todas as chaves de todas as organizações, sem gastar pergunta. A que volta a valer retorna sozinha.
- **Só gratuito:** trava ligada de fábrica. Serviço ou modelo pago não recebe pergunta, mesmo com chave. Vale para o Muse e para os modelos do OpenRouter sem `:free`. Um provedor cadastrado à mão não tem como ser conferido.
- **Meta Muse:** bloqueado pela trava, porque é pago. Sem ela, entraria quando o Groq não pudesse atender. Usa a API oficial (`muse-ember-1.1`, [US$ 0,07 por milhão de tokens de entrada e US$ 0,35 de saída](https://dev.meta.ai/docs/pricing-rate-limits)), com teto de fábrica de 100 perguntas por dia. O saldo da assinatura Muse Code [só funciona dentro do Muse Code](https://dev.meta.ai/docs/muse-code/subscriptions). Testado com respostas simuladas; falta provar com uma chave. Os modelos abertos da Meta não cabem no limite de 5 GB: o menor arquivo tem 10,7 GB.
- **Reiniciar não zera nada:** limites lidos, descansos e chaves recusadas ficam em `provedores-estado.json`, sem segredos.
- **O que gasta a cota:** pergunta de conhecimento, conselho ou conta. Comentário, cumprimento e ação ficam no cérebro local.
- **Histórico:** os últimos 500 pedidos, com chave (só o nome), modelo, resultado, tempo e tokens (`provedores-historico.jsonl`).
- **Medição:** pedidos, respostas, tempo médio, limites, erros e tokens do dia (`provedores-uso.json`). Só números, nunca a pergunta.
- **Provedor novo:** nome, endereço `https` público e chave. Vale qualquer serviço com o protocolo `chat/completions`; os modelos vêm da lista do próprio serviço.
- **De fábrica:** Groq, Meta Muse, Google Gemini e OpenRouter, desligados. Só o Groq foi provado de verdade, com duas credenciais de uma organização; várias organizações e os outros serviços, com respostas simuladas.
- **O que vai:** o texto da pergunta e a ficha do assunto. **O que nunca vai:** som do microfone, conversa anterior, memória, arquivos, tela, e-mails, agenda e a lista de ações.
- **O que nem é enviado:** pergunta que fala de senha, documento, e-mail, número longo, da sua empresa, de algo guardado na memória ou da conversa em andamento. O filtro é por palavras e pode deixar passar algo: não diga segredo em uma pergunta.
- **O que cada um faz com os dados:** a janela mostra antes de ligar. O [Google pode usar perguntas do plano gratuito e mostrá-las a revisores](https://ai.google.dev/gemini-api/terms); o Groq [não guarda por padrão](https://console.groq.com/docs/your-data).
- **Quanto ajuda:** na nona prova inédita, lida resposta por resposta, 29 de 31 com o Groq e 25 de 31 só com o cérebro local. Erros com o Groq: o domingo pago em dobro e uma pergunta curta que saiu sem o assunto da conversa; por isso, frase curta no meio de uma conversa agora fica aqui.
- **Só fala:** a resposta de fora não consegue pedir ação nenhuma. As chaves ficam no cofre do Windows e nunca aparecem no registro.

## Segurança

- O modelo não executa nada. Ele devolve uma escolha, em formato imposto pelo motor e conferido de novo pela AURA.
- A lista de ações vem do código. As proibidas nem aparecem para ele; as sensíveis continuam pedindo o seu "sim".
- Para investigar, só existem 16 consultas, em uma lista fechada no código (`src/Aura.Core/Assistant/Evidence.cs`). Nenhuma muda nada. Depois de ler, ele só pode falar: um texto lido não vira ação.
- Cidade, projeto ou quadro que ninguém citou é descartado: ela usa a sua cidade, o projeto aberto ou o último quadro.
- Apagar lembranças não está na lista dele: só o seu pedido direto, reconhecido pelas regras, faz isso.
- Pergunta, pedido de conselho ou de texto nunca vira anotação: nesse caso as ações de memória saem das opções.
- O registro marca o que foi escolhido pelo modelo, sem guardar o que foi dito.
- O motor só atende o próprio computador, com senha sorteada a cada partida, sem internet, sem página e sem as ferramentas próprias dele.
- Os dois arquivos vêm de endereço fixo e são conferidos por SHA-256. Diferente do esperado, vai para o lixo.
- A conversa fica só na memória: as últimas 6 trocas, por até 20 minutos.

## Comparação dos modelos

16 pedidos ditos de forma indireta, que as regras não pegam ("essa música é chata, passa"), com `tools/Aura.BrainBench`:

| Modelo | Tamanho | Acertos | Observação |
|---|---|---|---|
| **Qwen3.5 9B** | 5,7 GB | 14 de 16 | Prefere agir a explicar; foi o único a abrir a tela de Bluetooth para "preciso conectar meu fone sem fio" |
| Gemma 4 E4B | 5,0 GB | 14 de 16 | Explicou em vez de agir nos dois erros e, em uma fala que não era com ela, respondeu só "answer" |
| Qwen3.5 4B | 2,7 GB | 12 de 16 | Trocou instalar por abrir e fechar por mostrar |

Depois disso, os textos de algumas ações ficaram mais claros. O 9B passou a acertar os 16 e também 8 de 8 pedidos inéditos, que não serviram para o ajuste. Os outros dois não foram medidos de novo. Em 26/12/2026, com o formato mais rápido, o 9B acertou 37 de 37: os 16, os 8 inéditos, 8 com memória guardada e 5 de conselho. Estes últimos e um dos inéditos serviram para corrigir erros, então não são prova independente. É uma amostra pequena: mostra a direção, não garante o dia a dia.

Em 27/12/2026, com frases ditas livremente em todas as áreas, o 9B acertou 83 de 86:

| Conjunto | Acertos |
|---|---|
| Conversa e pedidos livres | 21 de 22 |
| Pedidos indiretos | 16 de 16 |
| Inéditos | 8 de 8 |
| Limpeza, vírus e notícias | 9 de 10 |
| Memória e lembretes | 9 de 10 |
| Conselhos | 5 de 5 |
| Mapa e mundo | 15 de 15 |

Depois, com Trello, Jira e a investigação somados (parte das frases serviu para o ajuste):

| Conjunto | Acertos |
|---|---|
| Trello e Jira | 16 de 18 |
| Perguntas que exigem olhar antes de concluir | 16 de 16 |
| Perguntas emendadas depois de investigar | 6 de 7 |
| Repetição de frases antigas (livres, indiretas, mapa) | 51 de 53 |

Dos erros, "Trello ou Jira, qual é melhor", o jogo de cem gigas e "e o que ficou sem dono" foram corrigidos e medidos de novo. "Some com o navegador" e "o LOJA-7 já está pronto" o cérebro continuou errando, então viraram atalho. "E o que mais está atrasado além disso" consulta o quadro de novo em vez de usar o que já leu: demora mais, mas a informação é a certa.

Só pedir ao modelo que olhasse não bastou: ele errou as 5 primeiras, respondendo de cabeça ou só abrindo o painel. Agora, em um julgamento sobre o computador, o dia, o quadro ou o tempo, responder sem olhar não é uma opção.

Os três erros da primeira tabela: "some com o navegador" abriu em vez de fechar, "limpa o backlog do projeto" fechou o projeto, e "que horas mesmo você vai me avisar do bolo" procurou nas memórias (esta o atalho já resolve). Memória, conselhos e mapa foram medidos antes do último ajuste na descrição de duas ações. Parte das frases serviu para o ajuste, então espere um pouco menos no uso real.

Depois vieram conversas inteiras e a ata, com frases nunca usadas no ajuste. O que apareceu e foi corrigido:

| O que ela fazia | O que mudou |
|---|---|
| No meio de um conselho, 4 de 4 frases seguintes viravam oferta de guardar na memória | Em conversa recente, guardar só com pedido ou decisão clara; as continuações passaram a ser respondidas |
| "Aura, apaga tudo", dito de brincadeira na reunião, aparecia na ata como decisão | O que é dito para ela não entra no resumo. Na reunião de prova saíram as duas decisões certas, com responsáveis e prazos certos |
| Dizia "vou criar um lembrete" sem criar | Instrução para perguntar se a pessoa quer |
| De tempos em tempos, no meio da conversa, relia as instruções inteiras: 110 s no processador | Todo pedido volta de uma cópia pronta em disco, em 80 ms. "Quanto eu ganho se fechar os três" caiu de 119 s para 20 s nesta máquina de prova, sem placa de vídeo |

Ata, foco, avisos e hora no mundo, pedidos de um jeito livre: 7 de 8. "Quantos minutos ainda tenho concentrado" recomeçava a contagem, e virou atalho.

Pedidos de análise passam por uma segunda leitura, com raciocínio. No teste de priorização (login social, relatório ou erro de pagamento, uma sprint e dois desenvolvedores) recomendou corrigir o pagamento primeiro e explicou por quê.

### Décima quarta prova (29/12/2026)

30 perguntas nunca usadas: 26 no corretor, **24 na leitura**. A carteira foi de 11 para **13 de 13**. O corretor aceitou dois erros: a margem saiu 33,7% em vez de 33,3%, e a previsão de custo usou um orçamento que ninguém disse.

| O que ela fazia | O que mudou |
|---|---|
| "Rede barra 26" virou 4 bilhões de aparelhos; "quantas barra 28 cabem em uma 24" virou 24 ÷ 28 | O tamanho de cada rede vai pronto junto do pedido |
| Em um lugar três horas adiantado, tirou as três horas | O lado do fuso vai pronto |
| Com dois dados, achou 6 pares para a soma dez (são 3) | A contagem dos pares vai pronta |
| "Cento e oitenta uma coisa" virou 181 | Sem o "e", o "uma" não entra no número |
| Previu o custo final com um orçamento de cem mil que ninguém disse | Valor que não está no pedido é recusado em conta de projeto |
| Branch apagada: falou do histórico sem dar o comando | A ficha traz `git reflog` e `git branch` |
| "Domingo sem folga" pedia uma margem de folga, e 360 virou 540 | "Sem folga" não é margem |

Dois avisos mandavam refazer contas certas (minutos lidos como horas e notas de um acorde): saíram. **Rascunho "curto" recusado.** Pedir a conta em estilo de telegrama, com limites menores por linha, foi medido nas 24 perguntas de conta e saiu:

| | Antes | "Curto" |
|---|---|---|
| Letras por rascunho (16 perguntas iguais) | 523 | 517 |
| Contas refeitas por aviso (as mesmas 16) | 2 | 6 |
| Certas na leitura | 16 de 18 (a rodada parou no limite de tempo) | 20 de 24 |

Ela não escreveu menos e passou a fazer pedaços de cabeça. Voltou ao texto anterior. Dos erros e das refeitas saíram: "uma pessoa em cada mil" e "dois anos" a uma taxa mensal vão com a contagem pronta; a rede diz quantos aparelhos sobram sem o roteador; a ficha de chances diz quantas cartas há de cada valor; "três pontos" não é número esquecido, e um comentário depois da conta não manda refazer. Medidas depois em 16 das 24 perguntas: 16 certas.

**Rascunho sem copiar os números recusado.** A ideia era o programa preencher os números que já leu, e ela escrever só a regra e os passos. Mesmas 16 perguntas:

| | Normal | Sem copiar |
|---|---|---|
| Letras por rascunho | 563 | 452 |
| Contas refeitas por aviso | 4 | 6 |
| Tempo médio até o fim, no processador da nuvem | 198 s | 199 s |
| Certas | 16 | 14 |

Escreveu 20% menos, mas o que ganhou perdeu refazendo, e errou duas (velocidade média de 72.000 km/h e custo final de 3,3 milhões). Copiar os números a faz pensar no que cada um é. Fica como estava.

O que mais atrasa a conta é refazê-la, então três das quatro refeitas foram tratadas (falta a da doença rara, em que o aviso estava certo): a menor rede para tantos aparelhos e os tempos de ida e volta vão prontos; frase no lugar do último passo e valor repetido com outro nome não mandam refazer; número copiado errado antes da lista de disjuntores é corrigido. **Estas últimas ainda não foram medidas com o cérebro.**

**Décima quinta prova inédita: 23 de 30 no corretor, 21 na leitura** (o "wifi sem site" jurou que era DNS, e o PO sumido só ouviu o que diz o guia). Medida antes das correções abaixo.

| O que saiu errado | O que mudou |
|---|---|
| Hora em Lisboa com a diferença já dita: mostrou o relógio de agora | Hora e diferença na frase viram conta, e não consulta |
| Dois pintores em seis dias, três em "dois dias" | O serviço inteiro vai contado (12 dias de um só); a divisão ela monta |
| /24 em quatro partes virou /28 | As divisões ao meio vão contadas |
| 5,56 sprints vezes duas semanas deu 11 | Sprint e viagem não acontecem pela metade |
| Segunda carta tirada de 50, e não de 51 | "Sem devolver" explica que sai uma de cada vez |
| Piso com 10% de sobra sem avisar na fala | A ficha manda dizer primeiro a quantidade exata e a sobra à parte |
| Wi-Fi sem site em nenhum aparelho, e PO ausente | As fichas dizem o que fazer primeiro |

Três contas certas foram refeitas à toa: escrita por extenso ("cem mil dividido por noventa mil"), decimal com vírgula lido como dois números, e a terça de um acorde. As três foram tratadas. Fica sem solução: tela azul depois de instalar memória abriu o diagnóstico sem falar da memória nova. Repetida com as correções: 27 de 30 no corretor, **25 na leitura** (já é treino, então a nota não mede o novo).

**Décima sexta prova inédita: 23 de 30 no corretor, 22 na leitura** (na dívida do cartão acertou o conselho, mas disse "dezessete por cento" no lugar de quatorze e chamou de anual uma taxa mensal). Medida antes das correções abaixo.

| O que saiu errado | O que mudou |
|---|---|
| "São dez da noite aqui", cinco horas a menos lá: procurou uma cidade | "São dez da noite" é lido como hora, e vira conta |
| Cinco sprints de três semanas viraram "cinco semanas" | A duração da sprint vai pronta |
| "Três horas por dia" em trinta dias virou 3 × 24 × 30 | O total de horas vai contado |
| Sol, si e ré saíram como "², ⁵ e ⁷" | As notas do acorde são todas a resposta; algarismo pequeno não entra mais na frase corrigida |
| Mensagem de commit errada, já enviada: `git revert` | A ficha separa enviado com e sem alguém ter baixado |
| "No Excel quero que a célula fique vermelha" foi procurar um arquivo | Pedir como se faz não abre arquivo; a ficha traz a formatação condicional |
| Na repetição da 15ª: meta dividida por doze vezes a sobra, e taxa elevada sem o 1 | A sobra do mês vai pronta; o 1 é posto na taxa |
| Tela azul depois da memória nova | O diagnóstico geral sai das opções quando ela já disse o que mudou |

Dois avisos falsos saíram: o "trinta e cinco" de "uma hora e trinta e cinco" e o "três" de "três e meio". Sem solução: número trocado na fala em pergunta de conselho. Repetida com as correções: 28 de 30 no corretor, **27 na leitura** (já é treino). Errou o aumento de 50 para 60 reais ("40 por cento"), repetiu a mesma frase sem parar na TV com desconto e só abriu os ajustes de som no caso do fone.

**Décima sétima prova inédita: 23 de 30 no corretor, 23 na leitura** (o corretor recusou "23 horas e 15 minutos", que está certo, e aceitou o conselho de ligar o monitor na placa-mãe, que está errado). Medida antes das correções abaixo.

| O que saiu errado | O que mudou |
|---|---|
| "Mora onde são quatro horas a mais": procurou uma cidade | "Onde" também indica o outro lugar |
| "Mil e duzentas vezes a razão" não foi calculado, duas vezes | O artigo antes do nome do passo é ignorado |
| Quantas /27 cabem numa /24: "zero" | Contagem quase zero é recusada; o número pronto diz que já está contado |
| Cinco sprints viraram 16, da lista de disjuntores | Sprint, semana, dia e pessoa não vêm em tamanhos |
| Monitor sem imagem: cabo na placa-mãe | A ficha diz onde vai o cabo |
| Branch com o nome errado: copiar os commits | A ficha traz como renomear, inclusive já enviada |
| Contar no Excel com SOMASES | A ficha traz o CONT.SE |
| 50 para 60 reais virou 40% | A variação vai pronta, medida sobre o valor de antes |
| Mesma frase repetida até o limite | A fala acaba na primeira repetição |
| Fone: só abriu os ajustes | Uma reclamação ("conecta mas continua...") pede explicação |

**As mudanças desta tabela ainda não foram medidas com o cérebro.** Quem mede agora é a décima oitava, `ineditas18`.

## Limites

- Não chega ao nível de Claude ou GPT. Em projeto complexo, trate como um bom colega que pode errar.
- Não sabe de fatos recentes, fora o que lê na Wikipédia e nas manchetes do dia.
- A investigação tem no máximo duas rodadas, e a segunda só segue pistas previstas no código: memória, processador, temperatura e disco.
- Uma investigação lê o cérebro duas vezes, então demora mais que uma resposta direta.
- **Falta provar no seu PC:** velocidade no Ryzen 7 5700X3D, memória e placa de vídeo em uso e a conversa de verdade pelo microfone. Os tempos medidos até aqui são de máquinas de 4 núcleos, sem placa de vídeo.
