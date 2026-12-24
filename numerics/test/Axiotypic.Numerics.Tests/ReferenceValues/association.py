"""Writes the results that AssociationReferenceTests compares with.

SciPy gives Kendall's tau-b, and the correlation ratio from its one-way analysis of variance. NumPy gives the distance
correlation from its definition, with full tables of distances, and checks the correlation ratio. Run
`uv run --locked association.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats


def pairs():
    rng = np.random.default_rng(20261223)
    x = rng.normal(0, 1, 400)
    yield "ties", rng.integers(0, 6, 500), rng.integers(0, 4, 500)
    yield "related_ties", *np.round([x, x + rng.normal(0, 1, 400)], 1)
    yield "independent", x, rng.normal(0, 1, 400)
    yield "curve", x, x**2 + rng.normal(0, 0.5, 400)
    yield "falling", x, -np.exp(x) + rng.normal(0, 0.2, 400)
    yield "heavy_tails", rng.standard_cauchy(300), rng.standard_cauchy(300)
    yield "one_yes_in_ten", (rng.random(200) < 0.1).astype(int), rng.normal(0, 1, 200)
    yield "five", [1, 2, 4, 3, 5], [2, 1, 9, 9, 3]


def groups():
    rng = np.random.default_rng(1223)
    labels = rng.integers(0, 5, 300)
    yield "uneven", np.repeat([3, 1, 2], [2, 40, 9]), rng.normal(0, 1, 51)
    yield "unrelated", labels, rng.normal(0, 1, 300)
    yield "related", labels, (labels - 2) ** 2 + rng.normal(0, 1, 300)
    yield "far_apart", labels, 1e6 * labels + rng.normal(0, 1, 300)
    yield "many_small", rng.permutation(np.repeat(np.arange(60), 3)), rng.normal(50, 10, 180)


def distances(values):
    x = np.asarray(values, dtype=float)
    return np.abs(x[:, None] - x[None, :])


def distance_correlation(x, y):
    """The square root of the ratio, as in Székely, Rizzo and Bakirov (2007)."""
    a, b = (d - d.mean(0) - d.mean(1)[:, None] + d.mean() for d in (distances(x), distances(y)))
    return float(np.sqrt((a * b).mean() / np.sqrt((a * a).mean() * (b * b).mean())))


def corrected_square(x, y):
    """The bias-corrected square, from the U-centered distances of Székely and Rizzo (2014)."""

    def center(d):
        n = len(d)
        a = d - d.sum(0) / (n - 2) - d.sum(1)[:, None] / (n - 2) + d.sum() / ((n - 1) * (n - 2))
        np.fill_diagonal(a, 0)
        return a

    a, b = center(distances(x)), center(distances(y))
    return float((a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum()))


def correlation_ratio(labels, values):
    """From F, which is the ratio of the two parts of the variation, each over its degrees of freedom."""
    samples = [values[labels == label] for label in np.unique(labels)]
    k, n = len(samples), len(values)
    f = stats.f_oneway(*samples).statistic * (k - 1) / (n - k)
    ratio = float(np.sqrt(f / (f + 1)))

    between = sum(len(s) * (s.mean() - values.mean()) ** 2 for s in samples)
    direct = np.sqrt(between / ((values - values.mean()) ** 2).sum())
    np.testing.assert_allclose(ratio, direct, rtol=1e-12)
    return ratio


def numbers(values):
    return np.asarray(values).tolist()


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "pairs": [
        {
            "name": name,
            "x": numbers(x),
            "y": numbers(y),
            "kendall": float(stats.kendalltau(x, y).statistic),
            "distance": distance_correlation(x, y),
            "correctedSquare": corrected_square(x, y),
        }
        for name, x, y in pairs()
    ],
    "groups": [
        {"name": name, "labels": numbers(labels), "values": numbers(v), "ratio": correlation_ratio(labels, v)}
        for name, labels, v in groups()
    ],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "association.json").write_text(text, encoding="utf-8", newline="\n")
