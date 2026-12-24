"""Gera ui/malha.js: a cabeça em 3D que a tela desenha.

Fonte: malha base do MakeHuman e "Face Units" de Mika Suominen, ambas CC0
(domínio público), como vêm no pacote `anny` do PyPI:

    pip download --no-deps anny && unzip anny-*.whl -d anny
    python gerar.py anny/anny/data ../../ui/malha.js

O rosto não copia o de ninguém: é a média de vários traços, com ajustes de forma.
"""
import base64, gzip, json, os, sys
import numpy as np
from scipy import sparse

DADOS, SAIDA = sys.argv[1], sys.argv[2]
M = f"{DADOS}/mpfb2/targets/"

# Quanto de cada forma entra na mistura.
FORMAS = {
    "macrodetails/universal-male-young-averagemuscle-averageweight": .85,
    "macrodetails/universal-male-old-averagemuscle-averageweight": .15,
    "macrodetails/caucasian-male-young": .55, "macrodetails/african-male-young": .22, "macrodetails/asian-male-young": .08,
    "macrodetails/caucasian-male-old": .15,
    "head/head-oval": .25, "head/head-rectangular": .25, "head/head-fat-decr": .25,
    "chin/chin-width-incr": .22, "chin/chin-prominent-incr": .22, "chin/chin-jaw-drop-decr": .1,
    "cheek/l-cheek-bones-incr": .3, "cheek/r-cheek-bones-incr": .3,
    "eyebrows/eyebrows-trans-forward": .35, "eyebrows/eyebrows-trans-down": .15,
    "eyes/l-eye-scale-incr": .30, "eyes/r-eye-scale-incr": .30,
    **{f"eyes/{l}-eye-height{i}-incr": .55 for l in "lr" for i in (1, 2, 3)},
    "neck/neck-scale-horiz-incr": .25,
}
MOVIMENTOS = {"pisca": ["eyeBlinkLeft", "eyeBlinkRight"], "abre": ["jawOpen"], "sorri": ["mouthSmileLeft", "mouthSmileRight"],
              "testa": ["browInnerUp", "browOuterUpLeft", "browOuterUpRight"]}


def le_obj(f):
    v, faces, grupo = [], {}, None
    for l in open(f):
        p = l.split()
        if not p: continue
        if p[0] == "v": v.append([float(x) for x in p[1:4]])
        elif p[0] == "g": grupo = p[1]
        elif p[0] == "f": faces.setdefault(grupo, []).append([int(x.split("/")[0]) - 1 for x in p[1:]])
    return np.array(v), faces


def alvo(f, n):
    d = np.zeros((n, 3))
    for l in (gzip.open(f, "rt") if f.endswith(".gz") else open(f)):
        p = l.split()
        if len(p) == 4 and p[0] != "#": d[int(p[0])] = [float(x) for x in p[1:]]
    return d


def normais(v, q):
    n = np.zeros_like(v); f = np.cross(v[q[:, 2]] - v[q[:, 0]], v[q[:, 3]] - v[q[:, 1]])
    for i in range(4): np.add.at(n, q[:, i], f)
    return n/np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def pinta(v, q, valor=None, w=760, giro=0., incl=0., escala=None, meio=None):
    """Desenho simples com profundidade. Devolve a imagem e quais faces aparecem."""
    c, s = np.cos(giro), np.sin(giro); a, b = np.cos(incl), np.sin(incl)
    R = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]]).T @ np.array([[1, 0, 0], [0, a, b], [0, -b, a]])
    x = (v - meio) @ R; p = x[:, :2]*[1, -1]*escala + w/2; z = np.full((w, w), -1e9); im = np.zeros((w, w)); dono = np.full((w, w), -1)
    valor = np.zeros(len(q)) if valor is None else valor
    for k, f in enumerate(q):
        for t in ((f[0], f[1], f[2]), (f[0], f[2], f[3])):
            P, Z = p[list(t)], x[list(t), 2]
            x0, y0 = np.maximum(np.floor(P.min(0)), 0).astype(int); x1, y1 = np.minimum(np.ceil(P.max(0)), w - 1).astype(int)
            if x1 < x0 or y1 < y0: continue
            X, Y = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
            d = (P[1, 0]-P[0, 0])*(P[2, 1]-P[0, 1]) - (P[2, 0]-P[0, 0])*(P[1, 1]-P[0, 1])
            if abs(d) < 1e-9: continue
            u = ((X-P[0, 0])*(P[2, 1]-P[0, 1]) - (P[2, 0]-P[0, 0])*(Y-P[0, 1]))/d; t_ = ((P[1, 0]-P[0, 0])*(Y-P[0, 1]) - (X-P[0, 0])*(P[1, 1]-P[0, 1]))/d
            ok = (u >= -.02) & (t_ >= -.02) & (u + t_ <= 1.02); zz = Z[0] + u*(Z[1]-Z[0]) + t_*(Z[2]-Z[0])
            ok &= zz > z[y0:y1+1, x0:x1+1]
            z[y0:y1+1, x0:x1+1][ok] = zz[ok]; im[y0:y1+1, x0:x1+1][ok] = valor[k]; dono[y0:y1+1, x0:x1+1][ok] = k
    return im, dono


V, F = le_obj(f"{DADOS}/mpfb2/3dobjs/base.obj"); N = len(V)
for nome, peso in FORMAS.items():
    f = M + nome + ".target.gz"
    if not os.path.exists(f): print("sem", nome); continue
    V = V + peso*alvo(f, N)
mov = {k: sum(alvo(f"{DADOS}/faceunits01/targets/faceunits/{a}.target", N) for a in l) for k, l in MOVIMENTOS.items()}
# Olhos: centro e raio de cada globo.
olhos = []
for lado in "lr":
    i = np.unique(np.concatenate(F[f"helper-{lado}-eye"])); c = (V[i].max(0) + V[i].min(0))/2
    olhos.append([*c, (V[i].max(0) - V[i].min(0))[1]/2])
olhos = np.array(olhos); print("olhos", olhos.round(3))
topo = V[np.unique(np.concatenate(F["body"])), 1].max(); print("topo", topo)
q = np.array([f if len(f) == 4 else [*f, f[-1]] for f in F["body"]])
ALT = olhos[0, 1]; ESC = topo - ALT                    # metade de cima da cabeça = 1 unidade
q = q[(V[q][:, :, 1] > ALT - 2.75*ESC).all(1) & (np.abs(V[q][:, :, 0]) < 2.3*ESC).all(1)]
print("faces na cabeça e ombros", len(q))

# Coordenadas da tela: origem entre os olhos, y para cima, z para quem olha, 1 = altura da testa.
origem = np.array([0, ALT, olhos[0, 2]]); V = (V - origem)/ESC; olhos = np.c_[(olhos[:, :3] - origem)/ESC, olhos[:, 3]/ESC]
mov = {k: d/ESC for k, d in mov.items()}
t = np.clip((V[:, 1] - .15)/.85, 0, 1); V[:, 1] *= 1 - .09*t*t*(3 - 2*t)      # testa um pouco mais baixa

# Fica só o que aparece de frente, com a boca aberta ou fechada, girando um pouco a cabeça.
visto = np.zeros(len(q), bool)
for giro, incl, boca in ((0, 0, 0), (.42, 0, 0), (-.42, 0, 0), (0, .3, 0), (0, -.3, 0), (0, 0, .5)):
    dono = pinta(V + boca*mov["abre"], q, w=900, giro=giro, incl=incl, escala=900/4.2, meio=np.array([0, -.55, 0]))[1]
    visto[dono[dono >= 0]] = True
perto = np.zeros(N, bool); perto[q[visto]] = True; q = q[perto[q].sum(1) >= 2]
ids = np.unique(q); novo = np.full(N, -1); novo[ids] = np.arange(len(ids)); q = novo[q]; V = V[ids]; mov = {k: d[ids] for k, d in mov.items()}


def subdivide(q, n):
    """Catmull-Clark: devolve a matriz que cria os pontos novos e as faces novas."""
    A = np.sort(np.concatenate([q[:, [i, (i+1) % 4]] for i in range(4)]), 1); ar, inv, c = np.unique(A, axis=0, return_inverse=True, return_counts=True)
    inv = inv.reshape(4, -1).T; nf, na = len(q), len(ar)
    um = lambda i, j, v, f: sparse.csr_matrix((np.broadcast_to(v, len(i)), (i, j)), f)
    F_ = um(np.repeat(np.arange(nf), 4), q.ravel(), .25, (nf, n)); MA = um(np.repeat(np.arange(na), 2), ar.ravel(), .5, (na, n))
    AF = um(inv.ravel(), np.repeat(np.arange(nf), 4), 1., (na, nf)); dentro = (c == 2)
    E_ = sparse.diags(np.where(dentro, .5, 1.)) @ MA + sparse.diags(np.where(dentro, .25, 0.)) @ AF @ F_
    VF = um(q.ravel(), np.repeat(np.arange(nf), 4), 1., (n, nf)); nF = np.asarray(VF.sum(1)).ravel()
    VA = um(ar.ravel(), np.repeat(np.arange(na), 2), 1., (n, na)); nA = np.asarray(VA.sum(1)).ravel()
    beira = np.zeros(n, bool); beira[ar[~dentro]] = True; VB = VA @ sparse.diags((~dentro).astype(float))
    meio = sparse.diags(1/nF**2) @ VF @ F_ + sparse.diags(2/(nF*nA)) @ VA @ MA + sparse.diags((nF - 3)/nF)
    fora = sparse.diags(np.full(n, .5)) + sparse.diags(.5/np.maximum(np.asarray(VB.sum(1)).ravel(), 1)) @ VB @ MA
    P = sparse.vstack([sparse.diags((~beira).astype(float)) @ meio + sparse.diags(beira.astype(float)) @ fora, E_, F_]).tocsr()
    e, f = n + inv, n + na + np.arange(nf)
    return P, np.concatenate([np.stack([q[:, i], e[:, i], f, e[:, i-1]], 1) for i in range(4)])


P, q = subdivide(q, len(V)); V = P @ V; mov = {k: P @ d for k, d in mov.items()}; n = normais(V, q)
x, y, z = np.abs(V[:, 0]), V[:, 1], V[:, 2]
liso = lambda a, b, t: (lambda k: k*k*(3 - 2*k))(np.clip((t - a)/(b - a), 0, 1))

# Dobra: quanto a superfície curva ali. É o que desenha pálpebras, narinas e lábios.
ar = np.unique(np.sort(np.concatenate([q[:, [i, (i+1) % 4]] for i in range(4)]), 1), axis=0); viz = sparse.coo_matrix((np.ones(2*len(ar)), (np.r_[ar[:, 0], ar[:, 1]], np.r_[ar[:, 1], ar[:, 0]])), (len(V),)*2).tocsr()
viz = sparse.diags(1/np.asarray(viz.sum(1)).ravel()) @ viz; tam = np.linalg.norm(V[ar[:, 0]] - V[ar[:, 1]], axis=1); passo = np.bincount(ar.ravel(), np.repeat(tam, 2))/np.bincount(ar.ravel())
curva = np.linalg.norm(viz @ n - n, axis=1)/np.maximum(passo, .008); dobra = np.clip(viz @ (viz @ curva)/9, 0, 1)
dobra *= (1 - .72*np.exp(-(x/.30)**4 - ((y + .65)/.11)**4))*(1 - .55*liso(.60, .68, x))*(1 - .45*np.exp(-(x/.22)**4 - ((y + .36)/.12)**4))*(1 - .45*np.exp(-((x - .266)/.20)**4 - (y/.12)**4))

# Barba e bigode: curtos, desenhados por posição em volta da boca.
bochecha = -.60 + .50*np.clip((x - .27)/.36, 0, 1)**1.8
barba = liso(.05, -.05, y - bochecha)*liso(-1.12, -.93, y)*liso(.30, .55, z + 1.0)
bigode = liso(.31, .25, x)*liso(-.43, -.475, y)*liso(-.72, -.60, y)*(.65 + .35*liso(0, .05, x))
barba = np.maximum(barba, bigode)*liso(.92, 1.12, np.hypot(x/.235, (y + .645)/.088))
barba *= 1 - .75*liso(.13, .08, x)*liso(-.80, -.76, y)*liso(-.70, -.74, y)*liso(.02, .05, x)
# Couro cabeludo: acima da linha do cabelo e em volta das orelhas.
linha = .53 - .05*liso(.12, .34, x) - .95*liso(.45, .60, x)
cabelo = liso(-.04, .05, y - linha)*(1 - liso(.60, .72, x)*liso(-.02, .06, .25 - np.abs(y + .12)))*liso(-.55, -.35, y)

print("pontos", len(V), "faces", len(q), "| dobra", np.quantile(dobra, [.5, .9, .99]).round(2)); assert len(V) < 65536
E16 = 10000; b16 = lambda a: np.round(a*E16).clip(-32767, 32767).astype("<i2").tobytes()
partes, campos = [], {}
def grava(nome, dados):
    pos = sum(map(len, partes)); partes.append(dados + b"\0"*(-len(dados) % 4)); campos[nome] = [pos, len(dados)]
grava("pos", b16(V)); grava("quad", q.astype("<u2").tobytes())
grava("marca", np.round(np.stack([dobra, barba, cabelo], 1).clip(0, 1)*255).astype("u1").tobytes())
for k, d in mov.items():
    i = np.nonzero(np.abs(d).max(1) > .0008)[0]; grava(k + "I", i.astype("<u2").tobytes()); grava(k + "D", b16(d[i]))
bruto = b"".join(partes)
open(SAIDA, "w").write("// Gerado por tools/rosto/gerar.py. Malha CC0 (MakeHuman; Face Units de Mika Suominen).\n"
    f"export const ESCALA = {E16}, OLHOS = {json.dumps(olhos.round(4).tolist())}, CAMPOS = {json.dumps(campos)};\nexport const DADOS = '{base64.b64encode(bruto).decode()}';\n")
print("tamanho", os.path.getsize(SAIDA)//1000, "KB; olhos", olhos.round(3).tolist())
if len(sys.argv) > 3:
    from PIL import Image
    luz = np.array([.35, .5, .8])/1.0; luz /= np.linalg.norm(luz); f = lambda a: a[q].mean(1); ims = []
    for a, g, m in ((f(np.clip(n@luz, 0, 1)*.85 + .1), .35, V), (f(dobra), 0, V), (f(barba)*.6 + f(cabelo) + .15*f(n@luz), 0, V), (f(np.clip(n@luz, 0, 1)*.85 + .1), 0, V + mov["pisca"] + .4*mov["abre"])):
        ims.append(pinta(m, q, np.clip(a, 0, 1), 560, g, 0, 560/2.7, np.array([0, -.15, 0]))[0])
    Image.fromarray((np.vstack([np.hstack(ims[:2]), np.hstack(ims[2:])])*255).astype(np.uint8)).save(sys.argv[3])
