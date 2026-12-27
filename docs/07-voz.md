# 7. Voz e palavra de ativação

A escuta roda toda no seu computador: o áudio do microfone não é gravado nem enviado. A fala também é local, a não ser que você ative a voz William.

```mermaid
flowchart LR
  a[Microfone 16 kHz] --> b{Tem som?}
  b -- não --> a
  b -- sim --> c[Detector do nome]
  c -- com certeza --> e[Escuta o pedido]
  c -- talvez --> d[Escuta sem fazer barulho]
  d -- pedido conhecido --> e
  d -- outra coisa --> a
  e --> f[Fim da fala: Silero VAD] --> g[Fala para texto] --> h[Pedido]
```

## O nome

Os detectores prontos do sherpa-onnx foram testados primeiro e **não servem** para "Aura" em português: o melhor acertou 12 de 24 vezes, com 7 disparos errados em 36 palavras parecidas. Foram treinados em inglês e chinês.

A solução foi treinar um detector próprio, pequeno, sobre um modelo de som já pronto. Receita e código em [`tools/palavra-de-ativacao`](../tools/palavra-de-ativacao/LEIAME.md).

Quatro vozes sintéticas, e um quinto das 904 do LibriTTS, ficaram fora do treino. A fala comum é humana (FLEURS, 3 horas seguidas de gente falando). Os exemplos têm eco, ruído e volume baixo de propósito:

| Limite | Acerto em vozes novas | Disparos à toa, por hora de fala |
|---|---|---|
| Baixo | 82% | 14 |
| Médio | 75% | 5 |
| Alto | 62% | 0,7 |

Com gravação limpa e o limite baixo, o acerto em vozes novas ficou entre 67% e 98%, conforme a voz. O arquivo que acompanha o aplicativo usa a mesma receita, com todas as vozes no treino.

**Como ela usa isso.** Acima do limite alto é "com certeza": toca o som e escuta. Entre o baixo e o alto é "talvez": o rosto acorda, mas ela **não faz barulho** e só responde se vier um pedido que conhece. Dizer "Aura" de novo confirma. Assim o limite pode ser baixo sem incomodar quando alguém só está conversando perto.

Foi testado usar o reconhecedor de fala para confirmar o "talvez". Subia o acerto de 62% para 67% só, e foi descartado.

**Com ela à vista, "talvez" já basta.** Ficar calada na frente da pessoa parece defeito. Escondida ou minimizada, continua exigindo certeza.

**Sem o nome.** O botão de falar vale como dizer "Aura". Os pedidos prontos do pop-up passam pelo mesmo caminho e pelas mesmas permissões da voz.

**Microfone.** No automático ela usa o padrão do Windows e, se ele não mandar som, tenta os outros. **Testar microfones...**, no menu, abre todos e mostra qual se mexe. O registro guarda qual está em uso, o volume e a nota do nome, nunca o que foi dito. O primeiro teste em um PC levou a corrigir três defeitos: um limite de volume que deixava microfones baixos surdos (com 1,5% do volume, duas de três gravações nem eram analisadas), a reabertura sem fim de um microfone que demorasse mais de 3 s para ligar, e o aviso de um microfone já fechado que derrubava o novo.

**O que falta provar:** as vozes do teste são sintéticas. A fala comum usada para contar disparos à toa é humana. A sua voz dizendo "Aura" no seu microfone ainda não foi testada. Se falhar muito, o próximo passo é gravar algumas repetições suas, no seu PC, e ajustar o detector com elas.

### Custo em espera

| Situação | Processador (de um núcleo) | Memória |
|---|---|---|
| Silêncio | 0,04% | 41 MB no Windows |
| Alguém falando sem parar | 2,8% | igual |

Medido no servidor de desenvolvimento, que é mais lento que o seu Ryzen. Em silêncio a rede nem roda: só o volume é medido.

O cálculo em C#, feito em blocos de 80 ms, dá a mesma nota que o usado no treino (correlação 0,997) e o mesmo acerto.

## Fala para texto

Medido com 1 linha de processamento em gravações humanas do FLEURS (português). Erro é a proporção de palavras erradas; tempo 0,10 significa que 10 s de fala levam 1 s.

| Modelo | Erro | Tempo | Disco |
|---|---|---|---|
| Whisper tiny | 41,0% | | 103 MB |
| Whisper base | 12,7% | 0,31 | 160 MB |
| FastConformer CTC | 6,8% | | |
| **FastConformer transducer** | **6,4%** | **0,07** | **135 MB** |

O escolhido erra metade do Whisper base, é quatro vezes mais rápido e ocupa menos. Whisper small e Parakeet v3 (375 e 672 MB) foram lentos ou grandes demais para o ganho.

**Nomes de programas.** Nomes estrangeiros são o ponto fraco do modelo em português: "abre o Excel" saía "abriu o céu". Ao carregar, a escuta recebe os nomes do seu menu Iniciar como dica. Em 1.743 palavras de fala humana comum, o erro ficou em 8,4% com dicas e 8,1% sem, e nenhum nome foi inventado. Dica mais forte (2,0 e 2,5) inventou nomes e foi descartada. O resto é resolvido pelo comparador de nomes ([09](09-controle-do-windows.md)).

**Dois idiomas sem modelo extra.** Cada idioma tem seu modelo compacto. A AURA tenta o idioma da conversa; se não virar um pedido conhecido, tenta o outro e fica com o que faz sentido.

O modelo de inglês é o Parakeet TDT 110M (136 MB). Ida e volta com vozes sintéticas e um pouco de ruído, contando quantas frases viraram o pedido certo:

| Idioma | Frases certas |
|---|---|
| Português | 27 de 27 |
| Inglês | 19 de 21 |

É um teste fácil: voz limpa e frases conhecidas. O teste com gravações humanas é o da tabela anterior, só em português.

## Texto para fala

Escolhido o **Supertonic 3** (146 MB). Fala português e inglês com a mesma voz, e o pacote conhece outros 29 idiomas para a fase 4.

A versão 2, usada antes, engolia palavras em frases curtas ("Volume em quarenta por cento" virava "volume, por cento"), justamente as mais comuns aqui. Oito frases curtas ditas três vezes, transcritas de volta:

| Voz | Frases emboladas | Erro de letras |
|---|---|---|
| Supertonic 2, voz 8 (anterior) | 4 de 24 | 7,9% |
| **Supertonic 3, voz 8** | **0 de 24** | **0%** |
| Supertonic 3, vozes novas | 0 de 24 | 0 a 0,4% |
| Piper "cadu" (só português) | 0 de 24 | 1,0% |

São usados 5 passos de cálculo: a mesma nota de naturalidade de 8 passos, em 0,19 s por segundo de fala em vez de 0,28 s (4 linhas de processamento, no servidor de desenvolvimento).

### A voz William, pela internet

Escolhida por você em 26/12/2026, depois de recusar as vozes locais testadas. É a `en-AU-WilliamMultilingualNeural`, da Microsoft, 15% mais rápida e com pausas de no máximo 0,18 s.

| Pergunta | Resposta |
|---|---|
| O que sai do PC? | Só o texto que ela vai falar. O microfone, nunca |
| Quanto custa? | Zero no plano F0 (500 mil letras por mês). A AURA para em 450 mil e volta no mês seguinte |
| E sem internet? | Se não responder em 4 s, a voz local fala, e ela só tenta de novo depois de 2 min |
| Como ativa? | Ícone ao lado do relógio, botão direito, "Voz William...", colar chave e região |

**Por que com conta.** O serviço de leitura do navegador Edge toca a mesma voz sem conta, mas só aceita o próprio Edge: usá-lo exigiria fingir ser o navegador e gerar a chave de proteção dele. Descartado. Pelo caminho normal de aplicativos (WebView2), um Windows de teste ofereceu 3 vozes, todas antigas e nenhuma William.

**O que falta provar:** a fala com uma chave de verdade e o tempo de resposta no seu PC. Os testes usam um servidor simulado.

### As vozes

"Usa a voz dois" troca na hora e fica guardado. As novas são misturas dos timbres masculinos do pacote, com acabamento de som (`VoiceStyles.cs`): grave mais encorpado, consoantes nítidas, volume parelho e um leve som de ambiente. O clima é o de um assistente calmo e elegante, sem usar gravação de ninguém.

| | Altura média | Ritmo |
|---|---|---|
| Original (voz 8) | 128 Hz | normal |
| 1, equilibrada | 98 Hz | calmo |
| 2, ágil | 100 Hz | mais rápido |
| 3, mais grave | 97 Hz, a menos variada | mais lento |

Números, datas e siglas são escritos por extenso antes de falar ("62 °C" vira "sessenta e dois graus"), em `Pronunciation`.

O sherpa-onnx está fixado na versão 1.13.8: a 2.0 removeu o fonemizador embutido usado para gerar as vozes de treino.

## Sons

Seis efeitos originais, sintetizados por `tools/Aura.SoundForge`, 380 KB no total: inicialização (graves e tons ascendentes, 2 s), ativação, execução, conclusão, aviso e erro.
