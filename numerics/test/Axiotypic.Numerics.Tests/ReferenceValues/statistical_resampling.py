"""Write statistical_resampling.json with uv run --locked statistical_resampling.py."""

import json
import math
from importlib.metadata import version
from itertools import combinations, permutations, product
from pathlib import Path

import numpy as np
from scipy import stats

ENGINES = (np.random.PCG64DXSM, np.random.Philox)
ALTERNATIVES = ("two-sided", "less", "greater")
# Keep ties exact across implementations. Variance uses small integers and a power-of-two length.
SAMPLES = [
    ("mean", np.mean, [3, 1, -5, 3, 12, 2, 9, 17, 39], 0.95, None),
    ("median", np.median, [1, 5, 3, -1, 11, 13, 3, 16], 0.90, None),
    ("variance", np.var, [2, 2, 1, 5, 3, 8, 1, 2], 0.99, None),
    ("left-skew", np.mean, [-15, -3, 0, 2, 2, 4, 5], 0.80, 0),
    ("low-level", np.mean, [-1, 0, 1, 4, 7, 9], 0.25, 37),
    ("small", np.mean, [2, 6], 0.95, 5),
]


def generator(engine, seed, stream):
    child = () if stream is None else (stream,)
    return np.random.Generator(engine(np.random.SeedSequence(seed, spawn_key=child)))


def next_word(rng):
    return int(rng.integers(0, 2**32, dtype=np.uint32))


def bootstrap(engine, name, statistic, sample, level, stream):
    iterations = 1999 if stream is None else 317
    values = np.asarray(sample, dtype=float)
    estimate = statistic(values)
    rng = generator(engine, 811, stream)
    indices = rng.integers(len(values), size=(iterations, len(values)))
    draws = statistic(values[indices], axis=1)
    case = {
        "name": f"{name}-{engine.__name__}",
        "engine": engine.__name__,
        "stream": stream,
        "statistic": statistic.__name__,
        "sample": sample,
        "estimate": float(estimate),
        "iterations": iterations,
        "level": level,
        "standardError": float(draws.std(ddof=1)),
        "first": draws[:12].tolist(),
        "trailing": next_word(rng),
    }
    for method in ("percentile", "basic", "bca"):
        case[method] = {}
        for alternative in ALTERNATIVES:
            rng = generator(engine, 811, stream)
            result = stats.bootstrap(
                (values,), statistic, n_resamples=iterations, method=method,
                confidence_level=level, alternative=alternative, rng=rng,
            )
            np.testing.assert_array_equal(result.bootstrap_distribution, draws)
            assert next_word(rng) == case["trailing"]
            low, high = result.confidence_interval
            if method != "bca":
                tail = (1 - level) / 2 if alternative == "two-sided" else 1 - level
                bounds = np.quantile(draws, [tail, 1 - tail])
                if method == "basic":
                    bounds = 2 * estimate - bounds[::-1]
                if alternative != "less":
                    np.testing.assert_allclose(low, bounds[0], atol=1e-13)
                if alternative != "greater":
                    np.testing.assert_allclose(high, bounds[1], atol=1e-13)
            # JSON has no infinity. Null indicates the open end of a one-sided interval.
            case[method][alternative] = [
                None if np.isneginf(low) else float(low),
                None if np.isposinf(high) else float(high),
            ]
    return case


def jackknife(name, statistic, sample):
    values = np.asarray(sample, dtype=float)
    n = len(values)
    estimates = np.array([statistic(np.delete(values, i)) for i in range(n)])
    estimate = statistic(values)
    bias = (n - 1) * (estimates.mean() - estimate)
    return {
        "name": name,
        "statistic": statistic.__name__,
        "sample": sample,
        "estimate": float(estimate),
        "replicates": estimates.tolist(),
        "standardError": float(np.sqrt(n - 1) * estimates.std()),
        "bias": float(bias),
        "corrected": float(estimate - bias),
    }


def assignments(kind, x, y, exact, iterations, rng):
    # Enumerate positions (including repeated values) or draw one assignment at a time.
    n = len(x)
    if kind == "independent":
        pool = np.concatenate((x, y))
        if exact:
            for group in combinations(range(len(pool)), n):
                yield pool[list(group)], np.delete(pool, group)
        else:
            for _ in range(iterations):
                draw = rng.permutation(pool)
                yield draw[:n], draw[n:]
    elif kind == "samples":
        if exact:
            swaps = product((False, True), repeat=n)
        else:
            swaps = (rng.integers(2**32, size=n, dtype=np.uint32) % 2 == 0 for _ in range(iterations))
        for swap in swaps:
            yield np.where(swap, y, x), np.where(swap, x, y)
    else:
        orders = permutations(y) if exact else (rng.permutation(y) for _ in range(iterations))
        for order in orders:
            yield x, order


def permutation(engine, kind, iterations, x, y, statistic, stream=None):
    a = np.asarray(x, dtype=float)
    b = np.asarray(y, dtype=float)
    if kind == "pairings":
        # Shuffle just y. Permuting both samples would enumerate n! redundant copies.
        data = (b,)
        space = math.factorial(len(x))

        def evaluate(values, axis):
            return stats.pearsonr(a, values, axis=axis).statistic
    else:
        data = (a, b)
        space = 2**len(x) if kind == "samples" else math.comb(len(x) + len(y), len(x))

        def evaluate(first, second, axis):
            return statistic(first, axis=axis) - statistic(second, axis=axis)

    exact = iterations >= space
    rng = generator(engine, 292, stream)
    first, second = map(np.array, zip(*assignments(kind, a, b, exact, iterations, rng), strict=True))
    if kind == "pairings":
        draws = np.array([np.corrcoef(u, v)[0, 1] for u, v in zip(first, second, strict=True)])
    else:
        draws = statistic(first, axis=1) - statistic(second, axis=1)
    case = {
        "name": f"{engine.__name__}-{kind}-{iterations}-{statistic.__name__}",
        "engine": engine.__name__,
        "stream": stream,
        "kind": kind,
        "exact": exact,
        "statistic": statistic.__name__,
        "iterations": iterations,
        "x": x,
        "y": y,
        "count": len(draws),
        "first": [] if exact else draws[:12].tolist(),
        "trailing": next_word(rng),
    }
    for alternative in ALTERNATIVES:
        rng = generator(engine, 292, stream)
        result = stats.permutation_test(
            data, evaluate, permutation_type=kind, alternative=alternative,
            n_resamples=iterations, rng=rng,
        )
        if exact:
            np.testing.assert_allclose(np.sort(result.null_distribution), np.sort(draws), atol=1e-14)
        else:
            np.testing.assert_allclose(result.null_distribution, draws, atol=1e-14)
        assert next_word(rng) == case["trailing"]
        case["observed"] = float(result.statistic)
        case[alternative] = float(result.pvalue)
    return case


def permutation_cases(engine):
    # Matched budgets either side of the exact-enumeration threshold, with ties.
    for budget in (34, 35, 999):
        yield permutation(engine, "independent", budget, [4, 3, 9, 2], [1, 2, 4], np.mean)
    for budget in (15, 16, 999):
        yield permutation(engine, "samples", budget, [4, 9, 1, 5], [2, 2, 1, 3], np.mean)
    for budget in (119, 120, 999):
        yield permutation(engine, "pairings", budget, [1, 2, 3, 4, 5], [8, 7, 4, 4, 1], stats.pearsonr)
    x = [3, 8, 1, 5, 2, -1, 11, 7, 6, 3, 17]
    y = [9, 8, -2, 5, 5, 18, 9, 16, 2, 1, 5]
    for kind in ("independent", "samples"):
        yield permutation(engine, kind, 487, x, y, np.median)
        yield permutation(engine, kind, 997, x, y, np.mean, stream=0)
    yield permutation(engine, "pairings", 997, x, y, stats.pearsonr, stream=37)


# Permanent operation numbers in RandomStreamOperation.cs. Each replicate draws from its own child stream.
BOOTSTRAP, PERMUTATION = 512, 513


def replicate_streams(operation, seed, count):
    return [generator(np.random.Philox, (operation << 96) | seed, i) for i in range(count)]


def seeded_bootstrap(name, statistic, sample, seed):
    values = np.asarray(sample, dtype=float)
    indices = [rng.integers(len(values), size=len(values)) for rng in replicate_streams(BOOTSTRAP, seed, 99)]
    draws = statistic(values[np.array(indices)], axis=1)
    return {
        "name": name,
        "statistic": statistic.__name__,
        "sample": sample,
        "seed": seed,
        "replicates": draws.tolist(),
        "standardError": float(draws.std(ddof=1)),
        "percentile": np.quantile(draws, [0.025, 0.975]).tolist(),
    }


def seeded_permutation(kind, x, y, statistic, seed):
    a = np.asarray(x, dtype=float)
    b = np.asarray(y, dtype=float)
    draws = [
        statistic(first, second)
        for rng in replicate_streams(PERMUTATION, seed, 99)
        for first, second in assignments(kind, a, b, False, 1, rng)
    ]
    observed = statistic(a, b)
    # The tolerance and the added one follow SciPy, which has no test with a stream per draw.
    tolerance = 100 * np.finfo(float).eps * abs(observed)
    less, greater = ((1 + np.count_nonzero(tail)) / (1 + len(draws)) for tail in (
        np.array(draws) <= observed + tolerance, np.array(draws) >= observed - tolerance,
    ))
    return {
        "name": kind,
        "x": x,
        "y": y,
        "seed": seed,
        "draws": [float(draw) for draw in draws],
        "observed": float(observed),
        "two-sided": min(1.0, 2 * min(less, greater)),
        "less": less,
        "greater": greater,
    }


def seeded_cases():
    x = [3, 8, 1, 5, 2, -1, 11, 7, 6, 3, 17]
    y = [9, 8, -2, 5, 5, 18, 9, 16, 2, 1, 5]

    def difference(a, b):
        return a.mean() - b.mean()

    def correlation(a, b):
        return stats.pearsonr(a, b).statistic

    return {
        "bootstrap": [
            seeded_bootstrap("mean", np.mean, x, 811),
            # The seed uses every bit of its field.
            seeded_bootstrap("median", np.median, y, 2**64 - 2),
        ],
        "permutation": [
            seeded_permutation("independent", x, y[:7], difference, 292),
            seeded_permutation("samples", x, y, difference, 292),
            seeded_permutation("pairings", x, y, correlation, 2**64 - 2),
        ],
    }


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "bootstrap": [bootstrap(engine, *case) for case in SAMPLES for engine in ENGINES],
    "jackknife": [jackknife(name, statistic, sample) for name, statistic, sample, _, _ in SAMPLES],
    "permutation": [case for engine in ENGINES for case in permutation_cases(engine)],
    "seeded": seeded_cases(),
}
Path(__file__).with_name("statistical_resampling.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
