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
3. a permissão deixa? Se for sensível, pergunta por voz;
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
| `vocabulary.learn`, `vocabulary.forget` | Aprende e esquece expressões suas | Reversível |

## Painéis

Um painel tem `id`, `title`, blocos, `source` e `updated`. Os blocos são `number`, `gauges`, `rows`, `series` e `text`. Pedir de novo o mesmo assunto atualiza o painel no lugar, sem criar outro.
