# AURA

Assistente pessoal por voz para Windows. Roda no seu computador e sem custo. A única parte que pode usar a internet para falar é a voz William, opcional: envia só o texto da resposta, nunca o microfone. Para pensar, provedores da internet, como o Groq, também são opcionais: vai só o texto da pergunta difícil.

A tela começa vazia: só uma figura de energia, feita de milhares de pontos minúsculos soltos no vazio, que vibram com a voz. Conforme você pergunta, os painéis nascem ao lado dela. Tudo por voz.

## Situação

Prontas para teste: ouvir o nome em português e inglês, cuidar do computador, controlar o Windows, conversar sobre qualquer assunto com um cérebro local e lembrar do que você mandar, com projetos, decisões e riscos. O que vem depois está no [roteiro](docs/08-roteiro.md).

## Instalar

1. Entre no GitHub, abra a [verificação mais recente](https://github.com/PSILVAsx/psilva-project/actions/workflows/windows.yml) com sinal verde e baixe **AURA**, no fim da página, em *Artifacts* (55 MB). Extraia em uma pasta sua, por exemplo uma pasta `Aura` em Documentos.
2. Abra `Aura.exe`. O Windows pode avisar que o programa não é reconhecido, porque ele não tem assinatura digital paga: clique em **Mais informações** e **Executar assim mesmo**.
3. Aceite baixar a escuta e a voz (343 MB, uma única vez).

Primeira vez? Siga o [teste passo a passo](docs/21-teste-no-pc.md).

Precisa de Windows 10 ou 11 de 64 bits, microfone e cerca de 600 MB livres. O [cérebro local](docs/12-cerebro-local.md), opcional, ocupa mais 5,8 GB: diga "baixa o cérebro".

### Ativada ou desativada

| | Ativada, em segundo plano | Desativada |
|---|---|---|
| O que roda | Só o detector do nome: 41 MB, medidos sem a janela | Nada |
| Como chamar | "Aura" | **Ctrl + Alt + A**, ou AURA no menu Iniciar |
| Como ficar assim | "Aura, fica em segundo plano" | "Aura, desativa" (ela confirma), ou botão direito no ícone, "Desativar" |

Desativada, ela também não volta com o Windows. Ao abrir de novo, volta como estava antes.

Para ela abrir junto com o Windows: botão direito no ícone azul ao lado do relógio, "Iniciar com o Windows".

## O que dizer

Comece com **"Aura"**. Depois da resposta ela continua ouvindo por alguns segundos, sem repetir o nome.

| Você diz | Ela faz |
|---|---|
| "Como está o computador?" | Processador, memória, vídeo |
| "Como está a temperatura?" | Temperaturas e ventoinhas |
| "Onde fica Lisboa?", "tem farmácia perto de mim?", "rota até Campinas", "vai chover amanhã?" | Globo, lugares, rotas e tempo ([o que dizer](docs/14-mapa-e-mundo.md)) |
| "Me lembra da daily todo dia útil às nove" | Avisa por voz na hora ([o que dizer](docs/16-lembretes.md)) |
| "Começa a ata", "encerra a ata" | Anota a reunião em texto, sem gravar som, e resume decisões e tarefas ([como funciona](docs/22-atas-e-foco.md)) |
| "Resume o contrato do fornecedor", "traduz o que eu copiei", "que erro é esse na tela?", "copia isso" | Lê PDF, Word, Excel, PowerPoint, fotos e a janela aberta, no seu computador ([como funciona](docs/23-documentos-e-aprendizado.md)) |
| "Modo foco por 25 minutos", "me avisa se a placa passar de 80 graus" | Avisa por voz ([detalhes](docs/22-atas-e-foco.md)) |
| "Bom dia, Aura", "o que eu tenho amanhã?" | Lembretes, tempo, quadro e notícias em poucas frases ([o que entra](docs/20-resumo-do-dia.md)) |
| "Notícias do dia", "fala mais da segunda" | Lê as manchetes com a fonte ([o que dizer](docs/17-noticias.md)) |
| "Acha vagas de gerente de projetos em Toronto", "conta mais da primeira" | Procura no site oficial de empregos do Canadá, em empresas que aceitam gente de fora; a candidatura é sua ([como funciona](docs/27-vagas-no-canada.md)) |
| "Analisa minha carteira", com o Investidor 10 aberto | Lê a página que está na tela, soma e mostra o peso de cada ativo. Não compra, não vende e não pede senha ([como funciona](docs/12-cerebro-local.md)) |
| "Vamos praticar inglês", "me entrevista em inglês para gerente de projetos" | Conversa em inglês com você e corrige um erro por vez ([como funciona](docs/28-treino-de-ingles.md)) |
| "Otimiza o computador", "desinstala o Discord", "tem algum programa suspeito?" | Mostra e só apaga com o seu "sim" ([regras](docs/18-cuidar-do-computador.md)) |
| "Conecta a minha agenda", "qual é a próxima reunião?", "entra na reunião" | Lê a agenda do Google e do Outlook, com as reuniões do Teams, e abre a sala ([como conectar](docs/24-agenda-email-teams.md)) |
| "Conecta o Gmail", "conecta a conta da empresa", "tenho e-mail novo?", "resume o segundo e-mail", "tem mensagem no Teams?", "responde pra Ana que mando na sexta" | Lê os e-mails do Gmail e do Outlook e as conversas do Teams. Escreve o e-mail e deixa aberto para você conferir; não envia nem apaga nada ([como conectar](docs/24-agenda-email-teams.md)) |
| "Conecta o Trello", "como está a sprint?", "manda as histórias para o Jira" | Lê seus quadros e aconselha; só cria e move com o seu "sim" ([como conectar](docs/19-trello-e-jira.md)) |
| "Configura o meu OBS", "grava a tela", "salva o clipe", "por que minha live trava?" | Configura e usa o OBS sem mexer no que você já tinha ([como ligar](docs/25-obs.md)) |
| "Ativa o modo escuro", "monitor em 144 hertz", "configura o Windows para jogar", "volta o Windows como era" | Muda o ajuste e guarda o valor de antes ([lista](docs/26-ajustes-do-windows.md)) |
| "Monta o cronograma do site", "cria um mapa de histórias" | Datas em dias úteis e entregas, com planilha |
| "Desenha o fluxo de aprovação de compras" | Diagrama na tela, que muda e salva por voz ([o que dizer](docs/15-diagramas.md)) |
| "Lembra que...", "Cria o projeto..." | Guarda e organiza ([o que dizer](docs/13-memoria.md)) |
| "Quais processos pesam mais?" | Quem usa mais memória |
| "Como estão os discos?" | Espaço e saúde |
| "Houve algum erro no Windows?" | Erros dos últimos sete dias |
| "Faça um diagnóstico completo" | Junta tudo e aconselha |
| "Abre o Spotify", "Abre a calculadora" | Abre programas do menu Iniciar |
| "Volume em quarenta", "Abaixa um pouco", "Tira o som" | Volume do Windows |
| "Pausa a música", "Próxima", "O que está tocando?" | Controla a reprodução |
| "Minimiza o Chrome", "Volta para o Word", "Mostra a área de trabalho" | Arruma as janelas |
| "Fecha o Chrome" | Fecha, depois de perguntar |
| "Procura as fotos de ontem", "Cadê a planilha de gastos?" | Procura nas suas pastas; depois, "abre o primeiro" |
| "Abre as configurações de som" | Abre a página do Windows |
| "Instala o VLC" | Lê nome, publicador e origem, e só instala com o seu "sim" |
| "Usa a voz dois" | Troca a voz: 1, 2, 3 ou original |
| "Quando eu disser *raio x*, entenda *diagnóstico completo*" | Aprende a expressão |
| "Não, eu queria..." | Faz o certo e pergunta se deve aprender |
| "Quanto espaço você ocupa?" | Mostra cada parte e limpa as sobras |
| "Fecha o painel de discos", "Limpa a tela" | Tira da tela |
| "Vira pop-up", "Vira janela", "Tela cheia", "Se esconde" | Muda a janela. Os mesmos comandos estão nos botões, que aparecem ao mexer o mouse |
| "Liga as legendas" | Mostra por escrito o que foi dito |
| "Cancela" | Para tudo |

Em inglês também: "Aura, how is my computer?"

## Privacidade

O áudio nunca é gravado nem sai do computador. A internet só é usada para baixar os modelos na primeira vez e quando você pede para instalar um programa. A busca de arquivos lê só nomes e datas; o conteúdo, só do documento que você mandar ler, sem sair do computador. Tudo o que ela guarda fica em [uma pasta só](docs/05-armazenamento.md): no perfil do Windows ou, se o programa estiver em outro disco, ao lado dele.

## Para quem desenvolve

Precisa do .NET 10.

```bash
dotnet test tests/Aura.Core.Tests
```

```bash
dotnet test tests/Aura.Voice.Tests
```

```bash
dotnet publish src/Aura.App -c Release -r win-x64 --self-contained -o publicar
```

`Aura.exe --selftest pasta --modelos` verifica cada peça em um PC e grava um relatório. Com `--controle`, também abre e fecha o Bloco de Notas, mexe no volume e consulta o WinGet.

| Documento | |
|---|---|
| [Arquitetura](docs/01-arquitetura.md) | [Armazenamento](docs/05-armazenamento.md) |
| [Comunicação](docs/02-comunicacao.md) | [Monitoramento](docs/06-monitoramento.md) |
| [Contratos](docs/03-contratos.md) | [Voz e nome](docs/07-voz.md) |
| [Permissões](docs/04-permissoes.md) | [Roteiro](docs/08-roteiro.md) |
| [Controle do Windows](docs/09-controle-do-windows.md) | [Projetos parecidos](docs/10-projetos-parecidos.md) |
| [Braço direito em projetos](docs/11-braco-direito-em-projetos.md) | [Cérebro local](docs/12-cerebro-local.md) |
| [Memória e projetos](docs/13-memoria.md) | |
| [Mapa e mundo](docs/14-mapa-e-mundo.md) | |
| [Diagramas por voz](docs/15-diagramas.md) | [Lembretes com hora](docs/16-lembretes.md) |
| [Notícias do dia](docs/17-noticias.md) | [Cuidar do computador](docs/18-cuidar-do-computador.md) |
| [Vagas no Canadá](docs/27-vagas-no-canada.md) | [Treino de inglês](docs/28-treino-de-ingles.md) |
| [Trello e Jira](docs/19-trello-e-jira.md) | [Resumo do dia](docs/20-resumo-do-dia.md) |
| [Atas, foco e avisos](docs/22-atas-e-foco.md) | [Documentos, aprendizado e espaço](docs/23-documentos-e-aprendizado.md) |
| [Agenda, e-mail e Teams](docs/24-agenda-email-teams.md) | [OBS por voz](docs/25-obs.md) |
| [Ajustes do Windows](docs/26-ajustes-do-windows.md) | [Teste no seu PC](docs/21-teste-no-pc.md) |

Licenças do que ela usa: [TERCEIROS.md](TERCEIROS.md).
