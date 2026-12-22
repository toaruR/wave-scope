"""呼吸らしい周期の判定が、周期を持たない揺らぎでどれだけ成立するかを測る。

判定 legacy() は an.py と extra.py の条件をそのまま関数にしたもの。
帰無データは分ごとに、実測の滑らかなスペクトル傾斜とサブキャリア間の相関だけを残した乱数。
実行: python work/breath_null.py 収録.jsonl [--reps 120] [--workers 6]
"""
import argparse, datetime as dt, json, os
os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
from concurrent.futures import ProcessPoolExecutor
import numpy as np

FS, N, CH = 5, 300, 52
HANN = np.hanning(N)[None, :, None]


def load(path):
    t, x = [], []
    with open(path) as f:
        for line in f:
            r = json.loads(line)
            t.append(r['t']); x.append(r['db'])
            if len(t) == 1: start = dt.datetime.fromisoformat(r['at'])
    t = np.array(t) - t[0]; x = np.array(x)
    x -= x.mean(1, keepdims=True)
    u = np.arange(int(t[-1]) * FS) / FS
    y = np.array([np.interp(u, t, v) for v in x.T]).T
    n = len(y) // N
    m = np.linalg.norm(y[FS:] - y[:-FS], axis=1) / np.sqrt(CH)
    y = y[:n * N]
    m = np.pad(m, (0, FS))[:n * N]
    mov = np.median(m.reshape(-1, FS), 1) > 1.5
    return start, y.reshape(n, N, CH), mov.reshape(n, 60)


def segments(mask):
    return np.split(np.arange(len(mask)), np.where(np.diff(mask))[0] + 1)


def ratio(p, lo, hi):
    """帯域 [lo,hi) の最大ピークと、隣接ビンを含む集中度。"""
    j = p[:, lo:hi].argmax(1) + lo
    return j, np.take_along_axis(p, j[:, None] + np.arange(-1, 2), axis=1).sum(1) / (1e-20 + p.sum(1))


def legacy(y, mov):
    n = len(y); motion = mov.sum(1)
    p = abs(np.fft.rfft((y - y.mean(1, keepdims=True)) * HANN, axis=1)[:, :61]) ** 2
    A = p[:, 4:61]
    k, q = ratio(A.sum(2), 4, 27)
    a = ratio(A[:, :, :26].sum(2), 4, 27)[0]; ctrl = ratio(A[:, :, 26:].sum(2), 4, 27)
    ok = (q > .5) & (abs(a - ctrl[0]) <= 1)
    chan = ratio(A[:, :, :26].transpose(0, 2, 1).reshape(-1, 57), 4, 27)[1].reshape(n, 26)
    top = chan.argsort(1)[:, -6:]
    adaptive = ratio(np.take_along_axis(A, top[:, None, :], axis=2).sum(2), 4, 27)
    axis = np.zeros((n, N)); z = y.reshape(n, 2, 150, CH).copy()
    for i in range(n):
        for seg in segments(np.repeat(mov[i], FS)):
            if mov[i, seg[0] // FS] or len(seg) < 50: continue
            u = y[i, seg, :26]; u = u - u.mean(0)
            axis[i, seg] = u @ np.linalg.eigh(u.T @ u)[1][:, -1]
        for h in range(2):
            mask = np.repeat(mov[i, h * 30:h * 30 + 30], FS)
            for seg in segments(mask):
                z[i, h, seg] -= z[i, h, seg].mean(0)
                if mask[seg[0]] or len(seg) < 25: z[i, h, seg] = 0
    ax = abs(np.fft.rfft((axis - axis.mean(1, keepdims=True)) * HANN[:, :, 0], axis=1)[:, 4:61]) ** 2
    local = ratio(ax, 4, 27)
    still = motion <= 3
    def choose(m): return (m[1] > .5) & (abs(m[0] - ctrl[0]) <= 1) & (ctrl[1] > .5) & still
    X, Y = choose(adaptive), choose(local)
    F = np.fft.rfft(z * np.hanning(150)[None, None, :, None], axis=2)[:, :, 2:31]
    T, V = F[:, 0, :, :26], F[:, 1, :, :26]
    B = ratio((abs(F[:, 1, :, 26:]) ** 2).sum(2), 2, 14)
    s30 = ratio((abs(T) ** 2).transpose(0, 2, 1).reshape(-1, 29), 2, 14)[1].reshape(n, 26)
    sel = np.eye(26)[s30.argsort(1)[:, -6:]].transpose(0, 2, 1)
    U = z[:, 0, :, :26]
    pc = np.linalg.eigh(U.transpose(0, 2, 1) @ U)[1][:, :, -1:]
    H = np.zeros(n, bool); L = H.copy()
    for W in (np.eye(26), sel, pc):
        (f, r), (g, s) = [ratio((abs(G @ W) ** 2).sum(2), 2, 14) for G in (T, V)]
        near = (abs(f - g) <= 1) & (abs(f - B[0]) <= 1) & (abs(g - B[0]) <= 1) & still
        low = np.minimum(np.minimum(r, s), B[1])
        H |= near & (low >= .5); L |= near & (low >= .4)
    res = ok | X | Y | H
    rate = np.where(ok, k + 4, np.where(X | Y, ctrl[0] + 4, B[0] * 2 + 4))
    return dict(old36=ok, mid43=ok | X | Y, res60=res, loose80=res | L), rate


LF = np.log(np.arange(2, 61))


def slope(P, degree=1):
    """2〜60回/分の対数パワーに直線(または2次)を当て、上に外れたピークを除いて再推定。"""
    D = np.vander(LF - LF.mean(), degree + 1)
    L = np.log(P[:, 2:61] + 1e-20); w = np.ones_like(L)
    for _ in range(4):
        G = np.einsum('fi,nf,fj->nij', D, w, D); b = np.einsum('fi,nf,nf->ni', D, w, L)
        c = np.linalg.solve(G, b[:, :, None])[:, :, 0]
        w = ((L - c @ D.T) < 1.2).astype(float)
    return c


def curve(c, f):
    return np.exp(np.vander(np.log(f) - LF.mean(), c.shape[1]) @ c.T).T


def model(y, degree=1):
    F = np.fft.rfft((y - y.mean(1, keepdims=True)) * HANN, axis=1)[:, :61]
    c = slope((abs(F) ** 2).mean(2), degree)
    A = F[:, 2:61] / np.sqrt(curve(c, np.arange(2, 61)))[:, :, None]
    cov = (A.conj().transpose(0, 2, 1) @ A).real / 59
    e, v = np.linalg.eigh(cov)
    M = np.sqrt(np.maximum(e, 0))[:, :, None] * v.transpose(0, 2, 1)
    f = np.maximum(np.arange(N + 1) / 2, 1.)      # 120秒を生成し中央60秒だけ使う
    g = np.sqrt(curve(c, f)); g[:, 0] = 0
    return M, g


def surrogate(M, g, rng):
    w = rng.standard_normal((len(M), 2 * N, M.shape[1]), dtype=np.float32)
    s = np.fft.irfft(np.fft.rfft(w, axis=1) * g[:, :, None], n=2 * N, axis=1)[:, N // 2:N // 2 + N]
    return s @ M


def _job(a):
    M, g, mov, seed, reps = a
    rng = np.random.default_rng(seed)
    return [np.array(list(legacy(surrogate(M, g, rng), mov)[0].values())) for _ in range(reps)]


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('jsonl')
    ap.add_argument('--reps', type=int, default=120); ap.add_argument('--workers', type=int, default=6)
    a = ap.parse_args()
    start, y, mov = load(a.jsonl)
    real, _ = legacy(y, mov)
    print('minutes', len(y), 'detected', {k: int(v.sum()) for k, v in real.items()})
    for degree in (1, 2):
        M, g = model(y, degree)
        jobs = [(M, g, mov, [2026, degree, s], a.reps // a.workers) for s in range(a.workers)]
        with ProcessPoolExecutor(a.workers) as ex: hit = np.array(sum(ex.map(_job, jobs), []))
        c = hit.sum(2)                             # reps, method
        print('null degree', degree, 'reps', len(hit))
        for j, name in enumerate(real):
            print(f'  {name}: real {real[name].sum()}  chance median {np.median(c[:, j]):.0f}'
                  f'  5-95% {np.percentile(c[:, j], 5):.0f}-{np.percentile(c[:, j], 95):.0f}'
                  f'  expected inside detected {hit[:, j][:, real[name]].mean(0).sum():.1f}')


if __name__ == '__main__': main()
