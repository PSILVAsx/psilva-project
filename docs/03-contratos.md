# 3. Contratos das ferramentas

Uma ferramenta declara o que é antes de fazer qualquer coisa (`src/Aura.Core/Tools/Contracts.cs`):

- **Nome** e descrição;
- **Risco** (ver [04](04-permissoes.md)), fixo no código;
- **Parâmetros** com tipo, limites e valores aceitos;
- **Tempo máximo**;
- **Sites** que pode acessar. Vazio significa nenhum.

O `ToolExecutor` é a única porta de execução. Para cada chamada:

1. a ferramenta existe?
2. os parâmetros são exatamente os declarados e estão dentro dos limites?
3. a permissão deixa? Se for sensível, a ferramenta primeiro **prepara**: descobre qual janela, qual pacote, de onde vem. Só então pergunta por voz, e o "sim" executa exatamente o que foi lido, sem procurar de novo;
4. executa com tempo máximo e possibilidade de cancelar;
5. registra nome, origem, desfecho e duração. **O que foi dito não é registrado.**

O resultado traz se deu certo, a frase a falar e, opcionalmente, um painel com fonte e hora.

## Ferramentas desta versão

| Nome | O que faz | Risco |
|---|---|---|
| `system.overview` | Uso de processador, memória, vídeo | Só leitura |
| `system.temperature` | Temperaturas e ventoinhas | Só leitura |
| `system.processes` | Quem mais usa memória ou processador | Só leitura |
| `system.disks` | Espaço e saúde dos discos | Só leitura |
| `system.incidents` | Erros do Windows em sete dias | Só leitura |
| `system.diagnose` | Junta tudo: evidência, causa provável, conselho | Só leitura |
| `clock.now` | Hora e data | Só leitura |
| `aura.help` | O que ela sabe fazer | Só leitura |
| `session.end` | Encerra a conversa | Só leitura |
| `ui.clear`, `ui.remove`, `ui.mode`, `ui.captions` | Tela | Reversível |
| `document.read` | Lê um documento ou o texto copiado, para o cérebro responder | Leitura |
| `text.copy` | Copia a última resposta | Reversível |
| `aura.space` | Quanto ela ocupa, e limpa as próprias sobras | Reversível |
| `vocabulary.learn`, `vocabulary.forget` | Aprende e esquece expressões suas | Reversível |
| `voice.choose` | Troca a voz dela | Reversível |
| `volume.read` | Diz o volume | Só leitura |
| `volume.set`, `volume.change`, `volume.mute` | Volume geral, de 0 a 100 | Reversível |
| `media.now` | O que está tocando | Só leitura |
| `media.play`, `media.pause`, `media.next`, `media.previous` | Controla a reprodução | Reversível |
| `programs.open` | Abre um programa do menu Iniciar | Reversível |
| `windows.list` | Janelas abertas | Só leitura |
| `windows.focus`, `windows.minimize`, `windows.maximize`, `windows.desktop` | Arruma as janelas | Reversível |
| `windows.close` | Fecha uma janela | **Sensível** |
| `files.find`, `folders.open`, `list.open`, `list.reveal` | Procura e abre arquivos e pastas pessoais | Reversível |
| `settings.open` | Abre uma página das Configurações | Reversível |
| `programs.install` | Instala pelo WinGet | **Sensível** |
| `news.today`, `next`, `more` | Notícias, só leitura | Internet |
| `news.follow` | Guarda ou tira assuntos que você acompanha, só a pedido | Reversível |
| `jobs.search`, `more` | Vagas no Canadá pelo site oficial do governo, só leitura | Internet |
| `english.practice`, `stop` | Conversa em inglês por voz, com uma correção por vez; nada do que é dito vira ação ([28](28-treino-de-ingles.md)) | Reversível |
| `jobs.open` | Abre a vaga no navegador; a candidatura é sua | Reversível |
| `news.open` | Abre a notícia no navegador, só sites da lista | Reversível |
| `programs.review`, `system.security` | Programas parados, suspeitos e antivírus | Só leitura |
| `system.scan` | Verificação rápida do Windows Defender | Reversível |
| `system.optimize`, `system.cleanup`, `system.emptyBin`, `programs.uninstall` | Limpar e remover | Sensível, pergunta |
| `work.show`, `work.advise`, `work.places`, `work.open` | Ler o Trello e o Jira | Rede |
| `work.add`, `work.move`, `work.send`, `work.disconnect` | Criar e mover cartões; apagar a chave | Sensível, pergunta |
| `work.connect` | Abrir a janela da chave | Reversível |
| `reminder.add`, `list`, `cancel`, `move`, `snooze` | Lembretes com hora | Reversível |
| `reminder.clear` | Cancela todos os lembretes | Sensível, pergunta |
| `memory.save` | Guarda o que você mandou lembrar | Reversível |
| `memory.suggest` | Guarda o que você contou, ou o que o cérebro achou importante | **Sensível** |
| `memory.recall`, `project.list`, `project.summary` | Mostra o que está guardado | Só leitura |
| `project.create`, `project.open`, `project.close` | Cria e troca de projeto | Reversível |
| `memory.forget`, `project.delete` | Apaga da memória | **Sensível** |
| `minutes.start`, `minutes.stop`, `minutes.open` | Ata por voz ([22](22-atas-e-foco.md)) | Reversível |
| `focus.start`, `focus.left`, `focus.stop` | Modo foco | Reversível |
| `pc.alert`, `pc.alertOff` | Aviso de temperatura e memória | Reversível |
| `pc.guard` | Vigia do computador: ligar, desligar, silenciar, detalhes | Reversível |
| `aura.check` | Confere as peças e contas da própria Aura, ou conta o que falhou em 24 horas | Rede |
| `world.time` | Hora em outro lugar | Rede |
| `session.repeat` | Repete a última resposta | Só leitura |
| `mic.off` | Desliga o microfone; só o botão religa | Reversível |
| `brain.install`, `brain.remove` | Baixa e apaga o cérebro local | **Sensível** |

O módulo de controle está descrito em [09](09-controle-do-windows.md).

## Painéis

Um painel tem `id`, `title`, blocos, `source` e `updated`. Os blocos são `number`, `gauges`, `rows`, `series`, `text`, `week` (previsão), `agenda` (o dia em uma linha) `countdown` (tempo de foco, que a tela conta sozinha) e `live` (câmera pública: só o identificador do vídeo, nunca um endereço). Pedir de novo o mesmo assunto atualiza o painel no lugar, sem criar outro.

Nada fica em caixa. Cada painel encosta em um arco com o mesmo centro dos anéis da figura, ligado a ela por um fio e por partículas (`tece` em `ui/paineis.js`). Decidido em 27/12/2026: as caixas de cor sólida não combinavam com a figura.

Itens numerados mostram o número grande, porque é ele que a pessoa diz: "abre a segunda".

## Pergunta de sim ou não

`ask` põe a pergunta no centro, em âmbar, com "sim" e "não". Não há botão: só a voz autoriza, e silêncio é não. Respondida, a pergunta e o painel dela saem da tela.

Enquanto ela escuta, um fio de som aos pés da figura se mexe com a voz da pessoa. Se ele fica parado enquanto você fala, o som do microfone não está chegando.
