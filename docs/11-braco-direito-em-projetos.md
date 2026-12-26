# 11. Braço direito em projetos

Especificação pedida em 26/12/2026. Nada daqui está pronto ainda.

## Papel

A AURA deixa de ser só quem cuida do PC. Ela é auxiliar e conselheira: ajuda a pensar, discorda quando há motivo, organiza e produz material de projeto.

| Capacidade | O que ela entrega |
|---|---|
| Produto (PO) | Visão, histórias de usuário, critérios de aceite, priorização com o motivo de cada escolha |
| Time (Scrum) | Pauta e resumo de cerimônias, objetivo da sprint, impedimentos, riscos, dependências |
| Conselho | Opções comparadas, recomendação, o que pode dar errado, o que ela não sabe |
| Modelagem | Fluxo, BPMN, casos de uso, sequência, classes, entidades, mapa de histórias, cronograma |
| Desenho | O diagrama aparece na tela e muda por voz: "coloca aprovação antes do envio" |

## Modelar e desenhar

1. O modelo de linguagem escreve uma **descrição** do diagrama, nunca um programa para executar.
2. A AURA confere a descrição, recusa o que não for diagrama e desenha na tela.
3. "Salva" grava em formato aberto, editável em outras ferramentas: Mermaid, draw.io, BPMN 2.0, SVG.

Começar por arquivo evita senha e funciona sem internet. Conectar a Jira, Trello, Azure DevOps, Miro ou Figma vem depois, uma por vez: primeiro ler, depois alterar com confirmação.

## Autodidata

- Quando não sabe, pesquisa, lê, responde com a fonte e diz o quanto confia.
- Guarda o que aprendeu e o que você corrigiu, no seu PC. "O que você sabe sobre X?" mostra; "esquece X" apaga.
- Ela não treina o próprio modelo. Aprende guardando e consultando.
- O que vem de uma página é informação, nunca ordem.

## O cérebro: decisão pendente

Um modelo que cabe em 8 GB de vídeo não raciocina no nível de Claude ou GPT. Esses só existem pela internet.

| Caminho | Raciocínio | Custo | Privacidade |
|---|---|---|---|
| Só local | Bom para o dia a dia, limitado em projeto complexo | Zero | Nada sai do PC |
| Só nuvem | O mais forte | Por uso | Toda conversa sai |
| **Dois cérebros** (recomendado) | Local no dia a dia, nuvem no trabalho difícil | Por uso, com teto mensal | Sai só o pedido difícil |

Regras se a nuvem for autorizada:

- Desligada até você ligar, com teto de gasto que ela não ultrapassa.
- A tela mostra quando a resposta veio da nuvem.
- Senhas, cartões, dados bancários e do PC nunca são enviados.
- Um projeto pode ser marcado como "só local". Material de empresa ou cliente começa assim.
- A chave fica no Gerenciador de Credenciais do Windows, nunca no repositório.
- O modelo continua sem acesso direto ao Windows: só escolhe entre as ferramentas permitidas ([04](04-permissoes.md)).

## Ordem

1. Cérebro local e regras de personalidade (fase 3).
2. Segundo cérebro, se autorizado.
3. Memória de projetos (fase 4).
4. Diagramas na tela e em arquivo.
5. Integrações, uma por vez.
