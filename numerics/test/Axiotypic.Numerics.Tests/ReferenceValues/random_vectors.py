"""Write random_sequences.json with uv run --locked random_vectors.py.

Generate the test vectors directly from NumPy. Distribution samples use SciPy
quantiles of the uniform stream because Numerics samples by inverse transform.
"""

import hashlib
import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats

WIDE = 0x0123456789ABCDEFFEDCBA9876543210
SEEDS = [
    (0, None), (1, None), (42, None), (2**32 - 1, None), (2**32, None),
    (2**64 - 1, None), (2**64, None), (WIDE, None), (2**128 - 1, None),
    (0, 0), (42, 0), (42, 1), (WIDE, 1234), (2**128 - 1, 2**32 - 1),
]
ENGINES = (np.random.PCG64DXSM, np.random.Philox)


def raw(engine, seed, stream):
    entropy = seed if stream is None else np.random.SeedSequence(seed, spawn_key=(stream,))
    words = engine(entropy).random_raw(10_005)
    return {
        "name": f"{engine.__name__}-{seed}-{stream}",
        "engine": engine.__name__,
        "seed": str(seed),
        "stream": stream,
        "first": words[:17].tolist(),
        "after10000": words[10_000:].tolist(),
        "sha256": hashlib.sha256(words.astype("<u8", copy=False).tobytes()).hexdigest(),
    }


def jumps(engine):
    deltas = [0, 1, 17, 2**64 - 1, 2**64, 2**127 + 123, 2**128 - 1]
    if engine is np.random.Philox:
        deltas += [2**128, 2**192 + WIDE, 2**256 - 1]
    for delta in deltas:
        for partial in (False, True):
            bitgen = engine(42)
            if partial:
                # Leave a cached 32-bit half and, for Philox, a partly used block.
                rng = np.random.Generator(bitgen)
                rng.integers(0, 2**32, dtype=np.uint32)
                bitgen.random_raw()
            bitgen.advance(delta)
            rng = np.random.Generator(bitgen)
            yield {
                "name": f"{engine.__name__}-{delta}-{partial}",
                "engine": engine.__name__,
                "low": str(delta % 2**128),
                "high": str(delta >> 128),
                "partial": partial,
                "next32": int(rng.integers(0, 2**32, dtype=np.uint32)),
                "words": bitgen.random_raw(9).tolist(),
            }


def mixed(engine):
    rng = np.random.Generator(engine(12345))
    # Each field continues the preceding stream, including the saved half words.
    result = {
        "name": engine.__name__,
        "unsigned": rng.integers(0, 2**32, 11, dtype=np.uint32).tolist(),
        "doubles": rng.random(19).tolist(),
        "singles": rng.random(16, dtype=np.float32).tolist(),
        "raw": rng.bit_generator.random_raw(7).tolist(),
        "small": rng.integers(-11, 23, 17, dtype=np.int32).tolist(),
        "unit": int(rng.integers(5, 6)),
        "reject32": rng.integers(-(2**31), 1, 31, dtype=np.int32).tolist(),
        "int32": rng.integers(-(2**31), 2**31 - 1, 13, dtype=np.int32).tolist(),
        "small64": rng.integers(-2**62, -2**62 + 12345, 7).tolist(),
        "exact32": rng.integers(0, 2**32, 17).tolist(),
        "reject64": rng.integers(0, 2**63 + 1, 37, dtype=np.uint64).tolist(),
        "int64": rng.integers(-(2**63), 2**63 - 1, 13).tolist(),
    }
    items = np.arange(39)
    rng.shuffle(items)
    result["shuffle"] = items.tolist()
    result["trailing"] = rng.integers(0, 2**32, 11, dtype=np.uint32).tolist()
    return result


def samples(engine):
    rng = np.random.Generator(engine(9876))
    return {
        "name": engine.__name__,
        "normal": stats.norm(100, 15).ppf(rng.random(19)).tolist(),
        "student": stats.t(7.5).ppf(rng.random(19)).tolist(),
        "chiSquared": stats.chi2(3.5).ppf(rng.random(19)).tolist(),
        "f": stats.f(5, 11).ppf(rng.random(19)).tolist(),
    }


def bootstrap(engine):
    rng = np.random.Generator(engine(123))
    sample = np.array([1, 3, -2, 7, 0, 12, -1, 4, 6])
    indices = rng.integers(0, len(sample), size=(31, len(sample)))
    return {
        "name": engine.__name__,
        "sample": sample.tolist(),
        "means": sample[indices].mean(axis=1).tolist(),
        "trailing": int(rng.integers(0, 2**32, dtype=np.uint32)),
    }


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "raw": [raw(engine, seed, stream) for engine in ENGINES for seed, stream in SEEDS],
    "jumps": [case for engine in ENGINES for case in jumps(engine)],
    "mixed": [mixed(engine) for engine in ENGINES],
    "samples": [samples(engine) for engine in ENGINES],
    "bootstrap": [bootstrap(engine) for engine in ENGINES],
}
Path(__file__).with_name("random_sequences.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
