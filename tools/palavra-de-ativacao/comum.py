"""Áudio → embeddings de fala, com o mesmo cálculo do aplicativo, e as variações usadas no treino."""
import glob
import numpy as np
import onnxruntime as ort
import soundfile as sf
from scipy.signal import fftconvolve

TAXA = 16000
PASSO = 0.08          # segundos por embedding
JANELA = 16           # embeddings que o classificador enxerga (cerca de 2 s)
ESCUTA = "../../assets/escuta"
_mel = _emb = _fundo = None


def _sessao(nome):
    o = ort.SessionOptions()
    o.intra_op_num_threads = o.inter_op_num_threads = 1
    return ort.InferenceSession(f"{ESCUTA}/{nome}.onnx", o, providers=["CPUExecutionProvider"])


def embeddings(x):
    """x em [-1, 1], 16 kHz. Devolve [n, 96], um vetor a cada 80 ms."""
    global _mel, _emb
    if _mel is None:
        _mel, _emb = _sessao("melspectrogram"), _sessao("embedding_model")
    m = _mel.run(None, {"input": (x * 32767).astype(np.float32)[None]})[0].squeeze() / 10 + 2
    n = (len(m) - 76) // 8 + 1
    if n <= 0:
        return np.zeros((0, 96), np.float32)
    j = np.stack([m[i * 8:i * 8 + 76] for i in range(n)])[..., None].astype(np.float32)
    return np.concatenate([_emb.run(None, {"input_1": j[i:i + 64]})[0].reshape(-1, 96) for i in range(0, n, 64)])


def _sala(r):
    n = int(r.uniform(.05, .45) * TAXA)
    h = r.standard_normal(n) * np.exp(-6 * np.arange(n) / n)
    h[0] = r.uniform(3, 14)
    return h / np.sqrt((h ** 2).sum())


def varia(x, r, pasta_fundo):
    """Sala, microfone, volume e ruído diferentes a cada cópia."""
    global _fundo
    if _fundo is None:
        _fundo = sorted(glob.glob(f"{pasta_fundo}/*.wav"))
    y = x.astype(np.float32)
    if r.random() < .55:
        y = fftconvolve(y, _sala(r))[:len(x)]
    if r.random() < .4:
        a = r.uniform(-.6, .6)
        y = np.append(y[0], y[1:] + a * y[:-1])
    y = y / max(1e-6, np.abs(y).max()) * 10 ** r.uniform(-1.5, -.05)
    if r.random() < .75:
        snr, p = r.uniform(3, 30), (y ** 2).mean()
        if _fundo and r.random() < .45:
            b = np.resize(sf.read(_fundo[r.integers(len(_fundo))], dtype="float32")[0], len(y))
            snr = max(snr, 8)
        else:
            k = r.integers(1, 24)
            b = np.convolve(r.standard_normal(len(y)), np.ones(k) / k, "same")
        y = y + b * np.sqrt(p / max(1e-9, (b ** 2).mean()) / 10 ** (snr / 10))
    return np.clip(y, -1, 1).astype(np.float32)
