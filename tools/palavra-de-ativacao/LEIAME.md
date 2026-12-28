# Treino da palavra de ativação

O nome "Aura" é reconhecido por uma rede pequena (arquivo `assets/escuta/aura.nome`), treinada sobre um modelo de som já pronto. Para mudar o nome, treine outro arquivo; o aplicativo não muda.

Isto roda no computador de quem desenvolve, não no do usuário. Pede Python 3.11 e:

```bash
pip install onnxruntime numpy scipy soundfile torch sherpa-onnx==1.13.8
```

## Passos

1. **Gerar vozes** com `gerar.py`: o nome sozinho e em frases (`pos_*.wav`) e palavras parecidas, como "agora", "Laura", "aula" (`neg_*.wav`). Foram usadas 6 vozes brasileiras do Piper, 10 do Supertonic e 904 do Piper LibriTTS com fonemas do português.
2. **Baixar fala comum**, sem o nome. Foi usado o Google FLEURS, português: treino para aprender o que ignorar, teste para contar falsos alarmes.
3. **Extrair** com `extrair.py`, que também simula sala, microfone, volume e ruído.
4. **Treinar** com `treinar.py`, que mostra acertos e falsos alarmes por hora em vozes que ficaram de fora.

```bash
python gerar.py --piper vozes/vits-piper-pt_BR-faber-medium --saida wav/faber
```

```bash
python extrair.py nome wav/faber faber.npz --copias 12 --fundo fleurs/dev
```

```bash
python extrair.py fala fleurs/train fala.npz --fundo fleurs/dev
```

```bash
python extrair.py fala fleurs/test teste.npz --intacta
```

```bash
python treinar.py --nome faber.npz outras.npz --fala fala.npz --teste teste.npz --fora cadu miro --saida aura.nome
```

## Formato do arquivo

Pequeno-endian, nesta ordem: `AURK`; versão (int32, 1); nome (string do .NET); janela em embeddings (int32); limiar "com certeza" e limiar "talvez" (float32); média e escala (janela × 96 float32 cada); número de camadas (int32); por camada: entrada e saída (int32), pesos (saída × entrada) e viés. ReLU entre camadas e sigmoide no fim.

## Um erro que custou caro

Frases curtas eram completadas com zeros no treino. A rede aprendeu a reconhecer os zeros em vez da palavra: a perda no treino era ótima e o acerto real, 49%. Janelas que passam do fim do áudio agora são ignoradas. Desconfie de perda baixa sem acerto em voz nova.
