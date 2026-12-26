# 12. Cérebro local

Um modelo de linguagem que roda no seu PC, de graça e sem internet depois de baixado. As regras continuam resolvendo os comandos conhecidos na hora; o cérebro só recebe o que sobra.

```mermaid
flowchart LR
  p[Pedido] --> r{As regras conhecem?}
  r -- sim --> e[Executor]
  r -- não --> c[Cérebro local]
  c -- ação da lista --> e
  c -- resposta --> v[Fala e painel]
  c -- pedido difícil --> d[Pensa de novo, com calma] --> v
  c -- não era com ela --> s[Silêncio]
```

## Como usar

Na primeira pergunta que ela não conhece, ela oferece baixar. Você também pode dizer:

| Você diz | Ela faz |
|---|---|
| "Baixa o cérebro" | Diz o tamanho, pergunta, baixa em segundo plano. Se a internet cair, continua de onde parou |
| "Apaga o cérebro" | Pergunta e libera o espaço. Os comandos do computador continuam |
| "Aura, cancela" | Interrompe enquanto ela pensa |

Ocupa 5,8 GB em disco. Ela só baixa se sobrarem 5 GB livres para o Windows.

## Peças

| Peça | Escolha | Motivo |
|---|---|---|
| Motor | [llama.cpp](https://github.com/ggml-org/llama.cpp) b13721, versão Vulkan (31 MB) | Usa a placa de vídeo sem instalar o CUDA, que ocupa centenas de megabytes |
| Modelo | [Qwen3.5 9B](https://huggingface.co/unsloth/Qwen3.5-9B-GGUF), Q4_K_M (5,7 GB) | Ver a comparação abaixo |

O motor é um **processo à parte**, aberto na primeira pergunta e encerrado após 5 minutos sem conversa. Encerrar o processo devolve toda a memória de vídeo. Em espera ele não existe. Se a AURA cair, o Windows encerra o motor junto.

## Segurança

- O modelo não executa nada. Ele devolve uma escolha, em formato imposto pelo motor e conferido de novo pela AURA.
- A lista de ações vem do código. As proibidas nem aparecem para ele; as sensíveis continuam pedindo o seu "sim".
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

Depois disso, os textos de algumas ações ficaram mais claros. O 9B passou a acertar os 16 e também 8 de 8 pedidos inéditos, que não serviram para o ajuste. Os outros dois não foram medidos de novo. É uma amostra pequena: mostra a direção, não garante o dia a dia.

Pedidos de análise passam por uma segunda leitura, com raciocínio. No teste de priorização (login social, relatório ou erro de pagamento, uma sprint e dois desenvolvedores) recomendou corrigir o pagamento primeiro e explicou por quê.

## Limites

- Não chega ao nível de Claude ou GPT. Em projeto complexo, trate como um bom colega que pode errar.
- Não sabe de fatos recentes. Pesquisa na internet com fonte é a fase 5.
- Ainda não lê o resultado das ferramentas: abre o diagnóstico, mas não comenta os números.
- Uma ação por pedido.
- **Falta provar no seu PC:** velocidade na RTX 3070, memória de vídeo com um jogo aberto e a conversa de verdade pelo microfone. Os tempos medidos até aqui são de máquinas sem placa de vídeo.
