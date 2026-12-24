"""Treina o detector do nome e grava o arquivo usado pelo aplicativo. Formato em LEIAME.md.

Cada gravação com o nome vale pela melhor janela (não se sabe o instante exato da palavra);
toda janela sem o nome vale como contraexemplo, com insistência nas que mais enganam.
"""
import argparse
import struct
import time

import numpy as np
import torch
from torch.nn.functional import softplus

a = argparse.ArgumentParser()
a.add_argument("--nome", nargs="+", required=True, help="npz de extrair.py nome")
a.add_argument("--fala", required=True, help="npz de fala sem o nome, para treinar")
a.add_argument("--teste", required=True, help="npz de fala sem o nome, para contar falsos alarmes")
a.add_argument("--fora", nargs="*", default=[], help="vozes que ficam só para o teste")
a.add_argument("--janela", type=int, default=16)
a.add_argument("--largura", type=int, default=64, help="neurônios da primeira camada")
a.add_argument("--passos", type=int, default=1500)
a.add_argument("--falsos-certeza", type=float, default=1, help="disparos à toa aceitos por hora de fala, no limite 'com certeza'")
a.add_argument("--falsos-talvez", type=float, default=15, help="idem, no limite 'talvez'")
a.add_argument("--palavra", default="aura")
a.add_argument("--saida", required=True)
o = a.parse_args()
J, FOLGA, LOTE = o.janela, 22, 192
torch.manual_seed(0)

com, sem, teste = [], [], []
for arquivo in o.nome:
    z = np.load(arquivo)
    x, fim = z["x"].astype(np.float32), np.cumsum(z["L"])
    for n, f, L in zip(z["f"], fim, z["L"]):
        c, fora, tem = x[f - L:f], any(v in str(n) for v in o.fora), str(n).startswith("pos")
        if len(c) < J + 1:
            continue
        if fora:
            teste.append((c, tem))
        elif tem:
            com.append(c[:J + FOLGA])
        else:
            sem.append(c)
print(len(com), "com o nome;", len(sem), "parecidas;", len(teste), "de vozes de fora", flush=True)

fala = np.load(o.fala)["x"].astype(np.float32)
neg = torch.from_numpy(np.concatenate([fala] + sem))
media, desvio = neg[::11].mean(0), neg[::11].std(0) + 1e-3
neg = (neg - media) / desvio
janelas, parecidas = len(neg) - J + 1, torch.arange(len(fala), len(neg) - J + 1)
pos, tamanho = torch.zeros(len(com), J + FOLGA, 96), torch.tensor([len(c) for c in com])
for i, c in enumerate(com):
    pos[i, :len(c)] = (torch.from_numpy(c) - media) / desvio

rede = torch.nn.Sequential(torch.nn.Dropout(.15), torch.nn.Linear(J * 96, o.largura), torch.nn.ReLU(), torch.nn.Dropout(.2),
                           torch.nn.Linear(o.largura, 48), torch.nn.ReLU(), torch.nn.Linear(48, 1))
otim = torch.optim.AdamW(rede.parameters(), lr=1.5e-3, weight_decay=2e-2)
ritmo = torch.optim.lr_scheduler.OneCycleLR(otim, 3e-3, total_steps=o.passos)


def notas(x):
    rede.eval()
    with torch.no_grad():
        r = [rede(x[i:i + 20000 + J - 1].unfold(0, J, 1).transpose(1, 2).reshape(-1, J * 96))[:, 0] for i in range(0, len(x) - J + 1, 20000)]
    rede.train()
    return torch.cat(r)


dificeis, inicio, minera = None, time.time(), {int(o.passos * f) for f in (.17, .45, .75)}
fins = torch.arange(FOLGA + 1) + J
for passo in range(o.passos):
    if passo in minera:
        dificeis = torch.topk(notas(neg), 12000).indices
    b = torch.randint(len(pos), (LOTE,))
    x = pos[b] + .12 * torch.randn(LOTE, J + FOLGA, 96)
    z = rede(x.unfold(1, J, 1).transpose(2, 3).reshape(LOTE * (FOLGA + 1), -1))[:, 0].reshape(LOTE, -1)
    # A palavra começa em 1,6 s, e janelas além do fim do áudio não existem: sem isto a rede aprende o preenchimento.
    z = z.masked_fill((fins < 15)[None] | (fins[None] > tamanho[b][:, None]), -1e4)
    perda_pos = softplus(-z.topk(3, 1).values).mean()
    i = [torch.randint(janelas, (1024,)), parecidas[torch.randint(len(parecidas), (512,))]]
    if dificeis is not None:
        i.append(dificeis[torch.randint(len(dificeis), (1024,))])
    i = torch.cat(i)
    n = rede(neg[i[:, None] + torch.arange(J)].reshape(len(i), -1))[:, 0]
    perda_neg = (softplus(n) * (1 + 2 * (n.detach() > -1).float())).mean()
    otim.zero_grad()
    (perda_pos + 2.2 * perda_neg).backward()
    otim.step()
    ritmo.step()
    if passo % 500 == 499:
        print(f"{passo + 1}: {perda_pos.item():.3f} {perda_neg.item():.4f} {time.time() - inicio:.0f}s", flush=True)


def nota(x):
    return torch.sigmoid(notas((torch.from_numpy(x) - media) / desvio)).numpy()


def disparos(s, limiar):          # duas janelas seguidas, com descanso de 1,5 s
    vezes, seguidas, ultimo = 0, 0, -99
    for i, v in enumerate(s):
        seguidas = seguidas + 1 if v >= limiar else 0
        if seguidas >= 2 and i - ultimo > 19:
            vezes, ultimo = vezes + 1, i
    return vezes


t = np.load(o.teste)["x"].astype(np.float32)
nt, horas = nota(t), len(t) * .08 / 3600
nv = [(nota(c), tem) for c, tem in teste]
for limiar in (.05, .1, .2, .3, .5, .7, .9):
    linha = f"limiar {limiar}: {disparos(nt, limiar) / horas:.2f} falsos/h"
    for tem, rotulo in ((True, "acerto"), (False, "parecidas")):
        if g := [disparos(s, limiar) > 0 for s, k in nv if k == tem]:
            linha += f" | {rotulo} {np.mean(g):.1%}"
    print(linha, flush=True)


def limite(alvo):                 # a escala das notas muda a cada treino; a taxa de disparos é que importa
    a, b = 0., 1.
    for _ in range(18):
        m = (a + b) / 2
        a, b = (m, b) if disparos(nt, m) / horas > alvo else (a, m)
    return b


certeza, talvez = limite(o.falsos_certeza), limite(o.falsos_talvez)
print(f"com certeza: {certeza:.2f}; talvez: {talvez:.2f}")
with open(o.saida, "wb") as f:
    p = o.palavra.encode()
    f.write(b"AURK" + struct.pack("<i", 1) + bytes([len(p)]) + p + struct.pack("<iff", J, certeza, talvez))
    f.write(media.repeat(J).numpy().astype("<f4").tobytes() + (1 / desvio).repeat(J).numpy().astype("<f4").tobytes())
    camadas = [m for m in rede if isinstance(m, torch.nn.Linear)]
    f.write(struct.pack("<i", len(camadas)))
    for c in camadas:
        f.write(struct.pack("<ii", c.in_features, c.out_features) + c.weight.detach().numpy().astype("<f4").tobytes() + c.bias.detach().numpy().astype("<f4").tobytes())
print(o.saida)
