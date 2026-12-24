# 7. Voz e palavra de ativação

Tudo roda no seu computador. O áudio não é gravado nem enviado.

```mermaid
flowchart LR
  a[Microfone 16 kHz] --> b{Tem som?}
  b -- não --> a
  b -- sim --> c[Detector do nome]
  c -- com certeza --> e[Escuta o pedido]
  c -- talvez --> d[O reconhecedor confirma?]
  d -- sim --> e
  d -- não --> a
  e --> f[Fim da fala: Silero VAD] --> g[Fala para texto] --> h[Pedido]
```

## O nome

Os detectores prontos do sherpa-onnx foram testados primeiro e **não servem** para "Aura" em português: o melhor acertou 12 de 24 vezes, com 7 disparos errados em 36 palavras parecidas. Foram treinados em inglês e chinês.

A solução foi treinar um detector próprio, pequeno, sobre um modelo de som já pronto. Receita e código em [`tools/palavra-de-ativacao`](../tools/palavra-de-ativacao/LEIAME.md).

DETECTOR

**O que falta provar:** as vozes do teste são sintéticas. A fala comum usada para contar disparos à toa é humana. A sua voz dizendo "Aura" no seu microfone ainda não foi testada. Se falhar muito, o próximo passo é gravar algumas repetições suas, no seu PC, e ajustar o detector com elas.

Em silêncio a rede nem roda: só o volume é medido.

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

INGLES

## Texto para fala

VOZ

Números, datas e siglas são escritos por extenso antes de falar ("62 °C" vira "sessenta e dois graus"), em `Pronunciation`.

O sherpa-onnx está fixado na versão 1.13.8: a 2.0 removeu o fonemizador embutido usado para gerar as vozes de treino.

## Sons

Seis efeitos originais, sintetizados por `tools/Aura.SoundForge`, 380 KB no total: inicialização (graves e tons ascendentes, 2 s), ativação, execução, conclusão, aviso e erro.
