"""無人の収録と、人がいた収録を同じ長さの区間どうしで比べる。

実行: python work/breath_compare.py 無人.jsonl 在室.jsonl --first 1 --minutes 22
  判定は breath_fdr.py と同じ p 値。区間の長さで線が動かないよう p<=0.01 固定で数え、BH の結果も併記する。
"""
import argparse, os
os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from breath_null import CH, FS, HANN, N, curve, load, model, slope
from breath_fdr import BAND, CONTROL, _null, bh, contrast, pvals, scores


def size(y, k):
    """検出ピークの大きさ。背景を引いた3ビンから求めた、サブキャリア平均の振幅(dB)。"""
    P = (abs(np.fft.rfft((y - y.mean(1, keepdims=True)) * HANN, axis=1)[:, :61]) ** 2).sum(2)
    ex = P - np.pad(curve(slope(P), np.arange(2, 61)), ((0, 0), (2, 0)))
    s = np.take_along_axis(ex, k[:, None] + np.arange(-1, 2), axis=1).sum(1)
    return np.sqrt(np.maximum(s, 0) / (N ** 2 / 4 * .375) / CH), np.sqrt(P[:, 8:31].sum(1) / (N ** 2 / 4) / CH)


def judge(y, still, null, band=BAND, b=0):
    own, run, k = scores(contrast(y), still, band)
    po, pr = pvals(own, null[:, b, 0]), pvals(run, null[:, b, 1])
    return (pr <= .01) & (po < .05) & still, po, pr, k


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('empty'); ap.add_argument('night')
    ap.add_argument('--first', type=int, default=1); ap.add_argument('--minutes', type=int, default=22)
    ap.add_argument('--reps', type=int, default=600); ap.add_argument('--workers', type=int, default=8)
    a = ap.parse_args(); L = a.minutes; out = {}
    with ProcessPoolExecutor(a.workers) as ex:
        for name in ('empty', 'night'):
            _, y, mov = load(getattr(a, name))
            if name == 'empty': y, mov = y[a.first:a.first + L], mov[a.first:a.first + L]
            still = mov.sum(1) <= 3; M, g = model(y)
            null = np.concatenate(list(ex.map(_null, [(M, g, still, 1, [11, s], a.reps // a.workers) for s in range(a.workers)])))
            hit, po, pr, k = judge(y, still, null); ctl = judge(y, still, null, CONTROL, 1)[0]
            amp, bg = size(y, k)
            out[name] = y, still, null, hit, po, pr, k, amp, bg
            print(f'{name}: {len(y)} min, still {still.sum()}, hits {hit.sum()} ({hit.sum() / max(1, still.sum()):.0%}), control band {ctl.sum()}')
            print('  rates', dict(zip(*np.unique(k[hit], return_counts=True))), ' p<.05:', (pr[still] < .05).mean().round(2),
                  ' band rms dB 5/50/95%', np.percentile(bg[still], [5, 50, 95]).round(3), ' hit amp dB 5/25/50/75%', np.percentile(amp[hit], [5, 25, 50, 75]).round(3) if hit.any() else '-')
    y, still, null, hit, po, pr, k, amp, bg = out['night']
    c = []; f = []
    for i in range(len(y) - L + 1):
        s = still[i:i + L]
        if s.sum() < L * .8: continue
        c.append(hit[i:i + L].sum()); h = bh(pr[i:i + L][s], .05) & (po[i:i + L][s] < .05); f.append(h.sum())
    c, f = np.array(c), np.array(f); e = out['empty']
    eh = (bh(e[5][e[1]], .05) & (e[4][e[1]] < .05)).sum()
    print(f'night {L}-min windows {len(c)} (about {len(y) // L} independent): hits min/5/50/95% {c.min()} {np.percentile(c, [5, 50, 95])}; windows <= empty {(c <= e[3].sum()).mean():.3f}')
    print(f'BH q=.05: empty {eh}; night windows min/5/50/95% {f.min()} {np.percentile(f, [5, 50, 95])}; windows <= empty {(f <= eh).mean():.3f}')
    # 感度: 昨晩検出した大きさの波を無人の実データに足し、見つかる割合を測る
    vec = np.linalg.svd(y[hit].reshape(-1, CH), full_matrices=False)[2][0]; vec = vec * np.sqrt(CH)
    rng = np.random.default_rng(3); ye, se, ne = e[0], e[1], e[2]
    for label, scale in (('same', 1), ('half', .5), ('quarter', .25)):
        r = []
        for _ in range(60):
            rate = np.repeat(rng.uniform(10, 18, L // 3 + 1), 3)[:L]; A = rng.choice(amp[hit], L) * scale
            ph = 2 * np.pi * np.arange(N)[None] / FS * rate[:, None] / 60 + rng.uniform(0, 6.283, (L, 1))
            h, *_, kk = judge(ye + (A[:, None] * np.sin(ph))[:, :, None] * vec, se, ne)
            r.append((h & (abs(kk - rate) <= 2))[se].mean())
        print('sensitivity in empty room, night amplitude', label, np.mean(r).round(3))


if __name__ == '__main__': main()
