"""傾斜を除いたピークの強さと前後の分の連続性で周期を判定し、偽発見率で閾値を決める。

実行: python work/breath_fdr.py 収録.jsonl [--csv 出力.csv]
  1. 分ごとの乱数(breath_null.py)から p 値を出し、Benjamini-Hochberg で採否を決める
  2. 呼吸では出にくい 34〜56回/分 で同じ判定を行い、実データ上の誤りの目安にする
  3. --inject を付けると、乱数に既知の周期を足し、旧判定と検出率を比べる
"""
import argparse, csv, datetime as dt, os
os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from breath_null import CH, FS, HANN, N, curve, legacy, load, model, slope, surrogate

BAND, CONTROL = (8, 31), (34, 57)


def contrast(y, degree=1):
    """ピーク3ビンの平均 / 傾斜曲線 の対数。形は [分, 0..59]。"""
    P = (abs(np.fft.rfft((y - y.mean(1, keepdims=True)) * HANN, axis=1)[:, :61]) ** 2).sum(2)
    W = P[:, 2:61] / curve(slope(P, degree), np.arange(2, 61))
    out = np.full((len(y), 61), -9.)
    out[:, 3:60] = np.log((W[:, :-2] + W[:, 1:-1] + W[:, 2:]) / 3 + 1e-20)
    return out


def scores(c, still, band):
    """単独の強さと、前後1分の±1回/分まで含めた強さ。大きな動きのある分は0点。"""
    lo, hi = band
    d = np.where(still[:, None], np.maximum(c, 0), 0)
    wide = np.maximum(np.maximum(d[:, lo - 1:hi - 1], d[:, lo + 1:hi + 1]), d[:, lo:hi])
    pad = np.pad(wide, ((1, 1), (0, 0)))
    own = d[:, lo:hi]
    run = own + (pad[:-2] + pad[2:]) / 2
    return own.max(1), run.max(1), run.argmax(1) + lo


def _null(a):
    M, g, still, degree, seed, reps = a
    rng = np.random.default_rng(seed); out = []
    for _ in range(reps):
        c = contrast(surrogate(M, g, rng), degree)
        out.append([scores(c, still, b)[:2] for b in (BAND, CONTROL)])
    return np.array(out, np.float32)              # reps, band, stat, minute


def bh(p, q):
    s = np.sort(p); k = np.where(s <= q * np.arange(1, len(p) + 1) / len(p))[0]
    return p <= (s[k[-1]] if len(k) else -1)


def pvals(real, null):
    return (1 + (null >= real).sum(0)) / (1 + len(null))


def decide(own, run, null, still, q):
    """連続性の p 値で BH。隣の分だけが強い場合を除くため、単独でも p<0.05 を求める。"""
    po, pr = pvals(own, null[:, 0]), pvals(run, null[:, 1])
    hit = np.zeros(len(own), bool); hit[still] = bh(pr[still], q)
    return hit & (po < .05), pr


def inject(M, g, rng, axis, level):
    """毎分10〜20回、3分ごとに周期が変わり約5%揺れる波を足す。level は 8〜30回/分 の背景との電力比。"""
    n = len(M); base = surrogate(M, g, rng)
    f = np.repeat(rng.uniform(10, 20, n // 3 + 1), 3)[:n]
    walk = np.cumsum(rng.standard_normal((n, N)), 1) / np.sqrt(N) * .05
    ph = 2 * np.pi * np.cumsum(f[:, None] / 60 / FS * (1 + walk), 1) + rng.uniform(0, 6.283, (n, 1))
    F = abs(np.fft.rfft(base - base.mean(1, keepdims=True), axis=1)[:, 8:31]) ** 2
    amp = np.sqrt(level * 4 * F.sum((1, 2)) / N ** 2)
    return base + (amp[:, None] * np.sin(ph))[:, :, None] * axis[:, None, :], f


def _power(a):
    M, g, mov, still, axis, null, level, seed, reps = a
    rng = np.random.default_rng(seed); r = []
    for _ in range(reps):
        y, f = inject(M, g, rng, axis, level)
        old, rate = legacy(y, mov)
        own, run, k = scores(contrast(y), still, BAND)
        new = (pvals(run, null[:, 1]) <= .01) & (pvals(own, null[:, 0]) < .05)
        ok = lambda h, v, tol: (h & (abs(v - f) <= tol))[still].mean()
        r.append([ok(old['old36'], rate, 2), ok(old['res60'], rate, 2), ok(old['loose80'], rate, 2), ok(new, k, 2),
                  (new & (abs(k - f) > 2))[still].mean()])
    return level, np.mean(r, 0)


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('jsonl'); ap.add_argument('--csv'); ap.add_argument('--html')
    ap.add_argument('--inject', action='store_true')
    ap.add_argument('--reps', type=int, default=300); ap.add_argument('--workers', type=int, default=6)
    ap.add_argument('--q', type=float, default=.05); ap.add_argument('--degree', type=int, default=1)
    a = ap.parse_args()
    start, y, mov = load(a.jsonl); still = mov.sum(1) <= 3
    old, _ = legacy(y, mov)
    M, g = model(y, a.degree); c = contrast(y, a.degree)
    with ProcessPoolExecutor(a.workers) as ex:
        jobs = [(M, g, still, a.degree, [7, a.degree, s], a.reps // a.workers) for s in range(a.workers)]
        null = np.concatenate(list(ex.map(_null, jobs)))
        print('still', still.sum(), 'null reps', len(null), 'degree', a.degree)
        own, run, k = scores(c, still, BAND)
        for q in (.01, .05, .1):
            h, _ = decide(own, run, null[:, 0], still, q)
            print(f'q={q}: {h.sum()} min; overlap', {n: int((h & v).sum()) for n, v in old.items()})
        hit, pr = decide(own, run, null[:, 0], still, a.q)
        o2, r2, k2 = scores(c, still, CONTROL)
        # 対照帯は、呼吸側で決めた p の線をそのまま当てる
        line = pr[hit].max(); pc = pvals(r2, null[:, 1, 1])
        ch = (pc <= line) & (pvals(o2, null[:, 1, 0]) < .05) & still
        harm = np.min([abs(k2 - m * k) for m in (2, 3, 4)], axis=0) <= 3
        print('p line', round(line, 4), 'control band hits', ch.sum(), 'near harmonic of breath peak', (ch & hit & harm).sum(),
              'outside breath hits', (ch & ~hit).sum())
        print('rates', dict(zip(*np.unique(k[hit], return_counts=True))))
        edge = np.where(np.diff(np.r_[0, hit, 0]))[0].reshape(-1, 2)
        clock = lambda i: (start + dt.timedelta(minutes=int(i))).strftime('%H:%M')
        print('runs>=5', [(clock(i), int(j - i)) for i, j in edge if j - i >= 5])
        d = abs(np.diff(k.astype(int))); pair = hit[1:] & hit[:-1]
        print('adjacent agreement <=1/min', round((d[pair] <= 1).mean(), 2), 'pairs', pair.sum())
        ref = old['res60'] & hit; print('rate diff vs legacy max', np.abs(k - legacy(y, mov)[1])[ref].max())
        # 独立な確認: 隣の分を使わず単独で選び、隣り合う分の周期が偶然以上に一致するか
        alone = np.zeros(len(y), bool); po = pvals(own, null[:, 0, 0]); alone[still] = bh(po[still], a.q)
        k1 = np.where(still[:, None], c, -9)[:, 8:31].argmax(1) + 8; p1 = alone[1:] & alone[:-1]
        same = (abs(np.diff(k1)) <= 1)[p1].mean()
        rng = np.random.default_rng(5); idx = np.where(alone)[0]
        mix = [(abs(k1[rng.permutation(idx)] - k1[idx]) <= 1).mean() for _ in range(500)]
        print('own-minute only', alone.sum(), 'pairs', p1.sum(), 'agree', round(same, 2), 'if shuffled', np.round(np.percentile(mix, [50, 95]), 2),
              'inside main', (alone & hit).sum(), 'rates', np.percentile(k1[alone], [5, 50, 95]))
        und = still & ~hit; print('undetected peaks 11-17/min', round(((k1 >= 11) & (k1 <= 17))[und].mean(), 2), 'flat expectation', round(7 / 23, 2))
        hour = np.arange(len(y)) // 60; print('per hour', [f'{hit[hour == h].sum()}/{(hour == h).sum()}' for h in range(hour[-1] + 1)])
        vec = np.linalg.svd(y[old['old36']].reshape(-1, CH), full_matrices=False)[2][0] if old['old36'].any() else np.eye(CH)[0]
        axis = np.repeat(vec[None], len(y), 0)
        if a.inject:
            print('injection: level, old36, res60, loose80, new(p<=.01), new wrong rate')
            for lv, r in ex.map(_power, [(M, g, mov, still, axis, null[:, 0], lv, [9, i], 4) for i, lv in enumerate((0, .25, .5, 1, 2, 4))]):
                print(' ', lv, r.round(3))
    if a.csv:
        with open(a.csv, 'w', encoding='utf-8-sig', newline='') as f:
            w = csv.writer(f); w.writerow(['開始JST', '判定', 'ピーク毎分', 'p値', '前回60分', '大変化秒'])
            for i in range(len(y)):
                w.writerow([clock(i), '周期あり' if hit[i] else '動きあり' if not still[i] else '保留', k[i] if hit[i] else '',
                            round(float(pr[i]), 4), int(old['res60'][i]), int(mov[i].sum())])

    if a.html:
        X = lambda i: 45 + i * 2.57
        v = '<svg viewBox="0 0 1060 235" role="img" aria-label="時刻ごとの周期">'
        for r in (8, 12, 16, 20, 24):
            v += f'<path stroke="#294158" d="M45 {195 - (r - 8) * 11}h967"/><text x="12" y="{200 - (r - 8) * 11}">{r}</text>'
        for i in range(47, len(y), 60): v += f'<path stroke="#294158" d="M{X(i)} 12v185"/><text x="{X(i)}" y="222" text-anchor="middle">{clock(i)}</text>'
        for i in np.where(~still)[0]: v += f'<rect x="{X(i) - 1.2}" y="190" width="2.4" height="7" fill="#feb778"><title>{clock(i)} 大きな動き</title></rect>'
        for i in np.where(hit)[0]:
            v += f'<circle cx="{X(i)}" cy="{195 - (min(k[i], 24) - 8) * 11}" r="3.4" fill="{"#59ebc4" if old["res60"][i] else "#80afff"}"><title>{clock(i)} 毎分{k[i]}回</title></circle>'
        v += '</svg>'
        doc = f'''<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>WaveScope | 呼吸周期の再判定</title>
<style>body{{background:#0a1420;color:#e4eef9;font:16px/1.8 'Yu Gothic UI',sans-serif;max-width:1090px;margin:3% auto;padding:0 3%}}svg{{background:#122439;width:100%;border-radius:10px}}text{{fill:#c1d3e2;font-size:14px}}p{{color:#bed1df}}strong{{font-size:35px}}</style>
<h1>一晩の呼吸らしい周期</h1><strong>{old['res60'].sum()} → {hit.sum()} 分</strong>　全{len(y)}分の{hit.mean():.0%}
<p>縦軸は1分あたりの回数。<b style="color:#59ebc4">● 前回も検出</b>　<b style="color:#80afff">● 今回追加</b>　<b style="color:#feb778">▌大きな動きがあり対象外</b>。空白は判定保留で、呼吸の停止を意味しません。</p>{v}
<p>呼吸センサーとの照合はしていません。周期が誰のものか、呼吸そのものかは、この記録だけでは確定できません。医学的な判定には使えません。</p>'''
        with open(a.html, 'w', encoding='utf-8') as f: f.write(doc)


if __name__ == '__main__': main()
