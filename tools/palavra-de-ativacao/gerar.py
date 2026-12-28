"""Gera WAVs de 16 kHz com o nome (pos_*) e com palavras parecidas (neg_*), por vozes sintéticas locais.

  python gerar.py --piper pasta-da-voz        --saida wav/faber
  python gerar.py --supertonic pasta-do-modelo --saida wav/super
  python gerar.py --libritts pasta-da-voz     --saida wav/multi     (904 vozes; fonemas do português)
"""
import argparse
import glob
import os
import random

import numpy as np
import sherpa_onnx as so
import soundfile as sf
from scipy.signal import resample_poly

FRASES = ["que horas são?", "como está o computador?", "fecha o painel.", "limpa a tela.", "quais processos estão pesando?", "mostra a temperatura.", "abre o navegador.",
          "aumenta o volume.", "tem algum erro no sistema?", "verifica os discos.", "me dá um resumo.", "para.", "modo compacto.", "boa tarde.", "o que você consegue fazer?"]
PARECIDAS = ["agora", "Laura", "aurora", "áurea", "a hora", "aula", "Paula", "Mauro", "ouro", "embora", "fora", "adora", "senhora", "melhora", "demora", "para", "cara", "sauna",
             "causa", "água", "alto", "autor", "áudio", "restaura", "tesoura", "cenoura", "vassoura", "lavoura", "Moura", "moldura", "altura", "pintura", "leitura"]
F_NOME = ["ˈaʊɾæ", "ˈaʊɾɐ", "ˈaʊɾa", "ˈaʊɾə"]
F_FRASES = ["ky ˈɔɾæs saʊ", "kˈomu estˈa ʊ kõpʊtadˈoɾ", "feʃˈa ʊ paɪnˈɛʊ", "lˈĩpæ a tˈɛlæ", "kˈaʊ a tempeɾatˈuɾæ", "ˈabɾi ʊ navegadˈoɾ", "mˈostɾæ us pɾosˈɛsus", "verifˈikæ us dʒˈiskus"]
F_PARECIDAS = ["ˌaɡˈɔɾæ", "lˈaʊɾæ", "ˌaʊɾˈɔɾæ", "ˈaʊɾeæ", "a ˈɔɾæ", "ˈaʊlæ", "pˈaʊlæ", "mˈaʊɾʊ", "ˈoʊɾʊ", "ˈɔɾæ", "ˈaʊtʊ", "pˈaɾæ", "kˈaɾæ", "fˈɔɾæ", "ẽbˈɔɾæ", "ˈaʊdʒiʊ", "ˈaʊtæ", "ˈaɾæ",
               "sˈaʊnæ", "fˈaʊnæ", "kˈaʊzæ", "ˈaɡwæ", "dowˈaɾæ", "ˈaʊɾiʊ", "tˈoʊɾʊ", "ʊ kaʊ ˈaʊlæ", "maɾavˈiʎæ", "ˈaɾjæ"]

a = argparse.ArgumentParser()
a.add_argument("--piper")
a.add_argument("--supertonic")
a.add_argument("--libritts")
a.add_argument("--saida", required=True)
o = a.parse_args()
os.makedirs(o.saida, exist_ok=True)
nome = os.path.basename(o.saida.rstrip("/"))
sorteio = random.Random(nome)
contagem = 0


def grava(tipo, voz, audio):
    global contagem
    x = np.array(audio.samples, dtype=np.float32)
    if len(x) < 2000:
        return
    y = resample_poly(x, 160, audio.sample_rate // 100) if audio.sample_rate % 100 == 0 and audio.sample_rate != 22050 else resample_poly(x, 320, 441)
    sf.write(f"{o.saida}/{tipo}_{nome}{voz}_{contagem}.wav", y / max(1e-6, np.abs(y).max()) * .6, 16000, subtype="PCM_16")
    contagem += 1


def roteiro():
    for _ in range(24):
        yield "pos", sorteio.choice(["Aura", "Aura!", "Aura.", "Aura?", "Ei, Aura", "Aura…"])
    for f in FRASES:
        yield "pos", "Aura, " + f
    for p in PARECIDAS:
        yield "neg", p + sorteio.choice([".", "!", ", " + sorteio.choice(FRASES)])


def vits(pasta, dados, ruido):
    m = so.OfflineTtsVitsModelConfig(model=glob.glob(f"{pasta}/*.onnx")[0], tokens=f"{pasta}/tokens.txt", data_dir=f"{pasta}/espeak-ng-data" if dados else "", noise_scale=ruido, noise_scale_w=ruido)
    return so.OfflineTts(so.OfflineTtsConfig(model=so.OfflineTtsModelConfig(vits=m, num_threads=2)))


if o.piper:
    for ruido in (.5, .9):
        t = vits(o.piper, True, ruido)
        for tipo, texto in roteiro():
            grava(tipo, "", t.generate(texto, sid=0, speed=sorteio.uniform(.75, 1.35)))
if o.supertonic:
    d = o.supertonic
    m = so.OfflineTtsSupertonicModelConfig(duration_predictor=f"{d}/duration_predictor.int8.onnx", text_encoder=f"{d}/text_encoder.int8.onnx", vector_estimator=f"{d}/vector_estimator.int8.onnx",
                                           vocoder=f"{d}/vocoder.int8.onnx", tts_json=f"{d}/tts.json", unicode_indexer=f"{d}/unicode_indexer.bin", voice_style=f"{d}/voice.bin")
    t = so.OfflineTts(so.OfflineTtsConfig(model=so.OfflineTtsModelConfig(supertonic=m, num_threads=2)))
    for voz in range(t.num_speakers):
        for tipo, texto in roteiro():
            c = so.GenerationConfig()
            c.sid, c.speed, c.num_steps, c.extra = voz, sorteio.uniform(.85, 1.35), 5, {"lang": "pt"}
            grava(tipo, voz, t.generate(texto, c))
if o.libritts:
    t = vits(o.libritts, False, .85)
    for voz in range(t.num_speakers):
        for tipo, fonemas in (("pos", sorteio.choice(F_NOME) + sorteio.choice([".", "!", ","])), ("pos", f"{sorteio.choice(F_NOME)}, {sorteio.choice(F_FRASES)}."),
                              ("neg", " ".join(sorteio.sample(F_PARECIDAS, 2)) + "."), ("neg", f"{sorteio.choice(F_PARECIDAS)}, {sorteio.choice(F_FRASES)}.")):
            c = so.GenerationConfig()
            c.sid, c.speed, c.phoneme_codepoints = voz, sorteio.uniform(.8, 1.25), [[ord(x) for x in fonemas]]
            grava(tipo, voz, t.generate("", c))
print(o.saida, contagem, "arquivos")
