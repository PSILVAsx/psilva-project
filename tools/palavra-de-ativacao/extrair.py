"""Transforma pastas de WAV (16 kHz, mono) em embeddings.

  python extrair.py fala   pasta/ fala.npz              fala humana contínua, sem o nome (exemplos negativos)
  python extrair.py nome   pasta/ nome.npz  --copias 8  arquivos pos_*.wav (com o nome) e neg_*.wav (parecidos)
"""
import argparse
import glob
import os
from concurrent.futures import ProcessPoolExecutor

import numpy as np
import soundfile as sf

from comum import TAXA, embeddings, varia

a = argparse.ArgumentParser()
a.add_argument("tipo", choices=["fala", "nome"])
a.add_argument("pasta")
a.add_argument("saida")
a.add_argument("--copias", type=int, default=1)
a.add_argument("--fundo", default="", help="pasta de fala para misturar ao fundo")
a.add_argument("--intacta", action="store_true", help="sem variações: para o conjunto de teste")


def fala(p):
    arquivo, semente, intacta, fundo = p
    r = np.random.default_rng(semente)
    x, _ = sf.read(arquivo, dtype="float32")
    if not intacta and r.random() < .5:
        x = varia(x, r, fundo)
    return embeddings(x).astype(np.float16)


def nome(p):
    arquivo, semente, _, fundo = p
    r = np.random.default_rng(semente)
    x, _ = sf.read(arquivo, dtype="float32")
    x = x[np.nonzero(np.abs(x) > np.abs(x).max() * .04)[0][0]:]
    # A palavra começa sempre em 1,6 s: o treino sabe onde procurar.
    y = np.concatenate([np.zeros(int(1.6 * TAXA)), x, np.zeros(int(.9 * TAXA))])
    y = y + r.normal(0, 1e-4, len(y))
    if r.random() < .7:                                      # muda timbre e altura da voz
        y = np.interp(np.arange(0, len(y) - 1, r.uniform(.85, 1.18)), np.arange(len(y)), y)
    y = varia(y, r, fundo) if semente % 7 else y.astype(np.float32)
    return embeddings(y).astype(np.float16)


if __name__ == "__main__":
    o = a.parse_args()
    arquivos = sorted(glob.glob(f"{o.pasta}/*.wav"))
    tarefas = [(f, i * o.copias + j, o.intacta, o.fundo) for i, f in enumerate(arquivos) for j in range(o.copias)]
    with ProcessPoolExecutor() as ex:
        v = list(ex.map(fala if o.tipo == "fala" else nome, tarefas, chunksize=16))
    np.savez(o.saida, x=np.concatenate(v), L=np.array([len(e) for e in v]), f=np.array([os.path.basename(t[0]) for t in tarefas]))
    print(o.saida, len(v), "trechos")
