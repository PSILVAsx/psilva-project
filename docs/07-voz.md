# 7. Voz e palavra de ativação

Tudo roda no seu computador. O áudio não é gravado nem enviado.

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

**Dois idiomas sem modelo extra.** Cada idioma tem seu modelo compacto. A AURA tenta o idioma da conversa; se não virar um pedido conhecido, tenta o outro e fica com o que faz sentido.

O modelo de inglês é o Parakeet TDT 110M (136 MB). Ida e volta com vozes sintéticas e um pouco de ruído, contando quantas frases viraram o pedido certo:

| Idioma | Frases certas |
|---|---|
| Português | 27 de 27 |
| Inglês | 19 de 21 |

É um teste fácil: voz limpa e frases conhecidas. O teste com gravações humanas é o da tabela anterior, só em português.

## Texto para fala

Escolhido o **Supertonic 2** (96 MB), voz 8, masculina. Fala português e inglês com a mesma voz. O reconhecedor transcreveu oito frases de cada voz; erro menor indica fala mais clara:

| Voz | Erro | Altura | Disco |
|---|---|---|---|
| Piper "dii" | 6,6% | 203 Hz | só português |
| Supertonic 0 (feminina) | 8,8% | 183 Hz | 96 MB, dois idiomas |
| Supertonic 2 | 8,8% | 176 Hz | |
| **Supertonic 8 (masculina)** | **8,8%** | **122 Hz** | **mesmo pacote** |
| Demais Supertonic | 11 a 15% | 95 a 244 Hz | |

Leva cerca de 0,25 s para gerar cada segundo de fala em 1 linha de processamento. As vozes vêm no mesmo pacote: trocar é mudar `Mouth.AuraVoice` e não ocupa mais espaço.

Números, datas e siglas são escritos por extenso antes de falar ("62 °C" vira "sessenta e dois graus"), em `Pronunciation`.

O sherpa-onnx está fixado na versão 1.13.8: a 2.0 removeu o fonemizador embutido usado para gerar as vozes de treino.

## Sons

Seis efeitos originais, sintetizados por `tools/Aura.SoundForge`, 380 KB no total: inicialização (graves e tons ascendentes, 2 s), ativação, execução, conclusão, aviso e erro.
