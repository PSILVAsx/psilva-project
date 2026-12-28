# 15. Diagramas por voz

Você descreve, ela desenha na tela. Depois é só falar o que muda.

## O que dizer

| Você diz | Ela faz |
|---|---|
| "Desenha o fluxo de aprovação de compras" | Fluxo com passos, decisões e uma raia por responsável |
| "Faz um diagrama de sequência do login" | Mensagens entre pessoas e sistemas, em ordem |
| "Monta um mapa mental sobre os riscos do lançamento" | Tema no centro, ramos e itens |
| "Desenha o organograma do time" | Partes ligadas. Serve também para arquitetura e entidades |
| "Cria um mapa de histórias do aplicativo" | Atividades do usuário em colunas, histórias embaixo, separadas por entrega |
| "Monta o cronograma do site: telas uma semana, depois programação três semanas" | Barras com datas, dependências e o que segura o prazo em laranja |
| "Desenha isso" | Transforma em diagrama o que vocês acabaram de conversar |
| "Coloca aprovação antes do envio" | Inclui o passo, na hora |
| "Tira o passo três", "troca o passo dois por conferir a nota" | Muda na hora. O número aparece em cada passo |
| "Quando passar de dez mil, o jurídico confere" | Redesenha com a mudança (leva o tempo de um desenho novo) |
| "A tarefa dois leva dez dias", "o cronograma começa dia dez de janeiro" | Refaz as datas na hora e diz o novo fim |
| "Passa a história cinco para a segunda entrega" | Muda de faixa na hora |
| "Desfaz" | Volta a última mudança, até vinte vezes |
| "O que falta nesse fluxo?" | Comenta o que está na tela |
| "Salva o diagrama" | Grava um arquivo do draw.io e uma imagem; histórias e cronograma ganham também uma planilha |
| "Salva o diagrama em BPMN" (ou Mermaid, imagem, draw.io) | Grava só nesse formato |
| "Quais diagramas eu tenho?", "abre o diagrama da compra" | Reabre outro dia, no ponto em que foi salvo |
| "Fecha o diagrama", "mostra o diagrama de novo" | Esconde e devolve |

Quanto mais você contar, melhor o desenho. Se disser só o tema, ela faz a versão mais comum e avisa o que supôs.

## Os arquivos

Ficam em **Documentos, AURA, Diagramas**, ou na pasta **Diagramas** ao lado do programa, se ele estiver em outro disco. Nada é escrito por cima: um segundo salvamento ganha um número no nome.

| Formato | Para quê |
|---|---|
| draw.io | Editar à mão, sem conta |
| SVG | Colar em documento e apresentação |
| BPMN 2.0 | Bizagi, Camunda, bpmn.io. Só para fluxo |
| Mermaid | GitHub, Notion, Azure DevOps |
| Planilha (CSV) | Excel. Só para histórias e cronograma |

O que você editar no draw.io não volta para a AURA: ela reabre a versão que ela salvou.

## Cronograma

O cérebro só diz tarefa, duração, responsável e o que espera o quê. **As datas são contas do programa** (`src/Aura.Core/Diagrams/Schedule.cs`), nunca do cérebro.

- Conta só dias úteis: pula sábado, domingo e os feriados nacionais, inclusive a Sexta-feira Santa. Feriado da cidade ou do estado, Carnaval e Corpus Christi contam como dia útil.
- Sem data dita, começa no próximo dia útil. Data que você não falou é descartada: o cérebro, sozinho, inventa uma.
- Laranja é o que atrasa o fim se atrasar (caminho crítico). Azul tem folga. O losango é um marco, sem duração.
- Se duas tarefas esperarem uma pela outra, a ligação que fecharia o círculo é descartada.
- Não confere se a mesma pessoa está em duas tarefas ao mesmo tempo.
- Duração que você não disser é estimativa do cérebro. Confira com o time.

## Como funciona

1. O cérebro local só **descreve** o diagrama, em um formato imposto pelo motor. Ali não cabe nenhuma ação, comando ou endereço.
2. O programa confere a descrição (numeração repetida, ligação para lugar nenhum) e calcula as posições em `src/Aura.Core/Diagrams/Layout.cs`.
3. A tela, a imagem, o draw.io e o BPMN saem das mesmas posições.

O desenho cresce na tela enquanto ele escreve. Mudança simples nem passa pelo cérebro. Nada sai do PC.

Medido em 26/12/2026 com o modelo real, só no processador (4 núcleos): de 1 min 10 s a 3 min 10 s por desenho. Na RTX 3070 ainda não foi medido. Com um jogo aberto o cérebro sai da placa, e o desenho fica lento assim.

Os arquivos foram abertos sem aviso no bpmn.io, no Mermaid e no visualizador do draw.io.

O cérebro só recebe a opção de desenhar quando a frase fala em desenho, e a de mudar quando há diagrama na tela. Sem isso, "escreve uma história de usuário" virava um fluxo.

## Decisões

| Decisão | Motivo |
|---|---|
| Posicionamento próprio, em vez de biblioteca (dagre, ELK) | Raias, tela e arquivos com o mesmo desenho; nada a carregar. Um teste sorteia 600 fluxos e exige que nenhuma linha atravesse uma caixa |
| O modelo não escreve Mermaid nem XML | Um erro de escrita estragaria o desenho inteiro, e um texto poderia virar marcação |
| Arquivo aberto em vez de conexão com Miro ou Figma | Sem senha, sem internet. Conexões vêm depois, uma por vez |

## Limites

- Decisão é sempre sim ou não. Três caminhos viram duas perguntas seguidas.
- Tarefas ao mesmo tempo aparecem em sequência.
- Até 24 passos de uma vez; acima de uns 15 as letras ficam pequenas na tela.
- No mapa de histórias, até sete atividades e quatro entregas, chamadas MVP, Entrega 2, Entrega 3 e Entrega 4.
- Diagrama de casos de uso ainda não existe.
