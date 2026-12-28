# 13. Memória e projetos

A AURA lembra, de um dia para o outro, do que você mandar guardar. Tudo fica no seu PC, no arquivo `aura.db`. Funciona com ou sem o cérebro local.

## O que dizer

| Você diz | Ela faz |
|---|---|
| "Lembra que a reunião do time é na terça" | Guarda do jeito que você falou |
| "Anota a decisão: entrega em março" | Guarda como decisão. Vale também para risco, impedimento, tarefa e preferência |
| "Me chama de..." | Guarda como preferência |
| "Cria o projeto Portal do Cliente" | Cria e abre. O que você guardar em seguida vai para ele |
| "Abre o projeto Portal" / "Fecha o projeto" | Troca de projeto. Ela sempre diz em qual guardou |
| "Como está o projeto?" | Conta e mostra impedimentos, riscos, tarefas, decisões e anotações, nessa ordem |
| "Quais são os riscos?" | Só os desse tipo, do projeto aberto |
| "O que você sabe sobre mim?" / "O que você lembra sobre o João?" | Mostra o que está guardado |
| "Esquece que o João está de férias" | Lê o que achou, pergunta e apaga |
| "Apaga o projeto Portal" / "Apaga tudo o que você sabe" | Diz quantas anotações vão junto, pergunta e apaga |

"Esquece" e "esquece tudo", sozinhos, continuam significando "cancela".

## Regras

1. **Só guarda o que você pede ou confirma.** Se você contar algo importante sem pedir para guardar ("decidimos que..."), ela pergunta antes.
2. **Não guarda segredo.** Senha, PIN, cartão, CPF e chave de acesso são recusados. O filtro reconhece os formatos comuns, não todos: não dite senhas para ela.
3. **Apagar é apagar.** O texto sai do arquivo, da tela e da conversa em andamento.
4. **Nada sai do PC.** O cérebro que lê a memória é local. A exceção é a voz William, se você a ativou: a Microsoft recebe o texto do que ela **fala**, inclusive uma anotação lida em voz alta.

O arquivo não é criptografado. Quem entrar no seu usuário do Windows consegue ler.

## Com o cérebro

A cada pedido, ela separa no máximo 14 anotações: até 5 preferências, as que têm palavras em comum com o pedido e as mais recentes do projeto aberto. O cérebro recebe só essas, com a data, e a mais nova vale quando duas se contradizem.

A busca é por palavras, sem outro modelo: não ocupa memória e responde na hora. Em troca, "carro" não encontra "automóvel".

Com cinco anotações de exemplo, `tools/Aura.BrainBench memoria` acertou 8 de 8: respondeu a data de entrega guardada, ofereceu guardar uma exigência do cliente e um risco, disse que não sabia o que não estava guardado e avisou que não tem lembrete com hora. É uma amostra pequena.

## Limites

- "Me lembra às três" não é memória, é lembrete com hora ([16](16-lembretes.md)).
- Não dá para corrigir uma anotação: apague e guarde de novo.
- Até 3.000 anotações, de até 500 letras cada.
