"""Offline LTE PSS smoke test, synthetic 1.92 MS/s IQ only."""
import cmath
import random


def pss(root):
    bins = [(k - 31, cmath.exp(-1j * cmath.pi * root * k * (k + 1) / 63))
            for k in range(63) if k != 31]
    return [sum(z * cmath.exp(2j * cmath.pi * f * t / 128)
                for f, z in bins) / 62**0.5 for t in range(128)]


def detect(iq, refs):
    def score(i, ref):
        block = iq[i:i+128]
        power = sum(abs(z)**2 for z in block)
        return abs(sum(z * r.conjugate() for z, r in zip(block, ref)))**2 / (128 * power) if power else 0
    return max((score(i, ref), idx, i) for idx, ref in enumerate(refs)
               for i in range(len(iq) - 127))


if __name__ == "__main__":
    rng = random.Random(4)
    refs = [pss(u) for u in (25, 29, 34)]
    for idx, offset in enumerate((17, 73, 121, None)):
        iq = [complex(rng.gauss(0, .5), rng.gauss(0, .5)) for _ in range(256)]
        if offset is not None:
            for i, sample in enumerate(refs[idx]):
                iq[offset + i] += sample * 1j
        score, found, pos = detect(iq, refs)
        result = (found, pos) if score > .4 else None
        print(result, round(score, 3))
        assert result == (None if offset is None else (idx, offset))
