"""Writes the results that AgreementReferenceTests compares with.

NumPy gives Lin's concordance correlation from its covariance matrix. It gives the intraclass correlations from the mean
squares of two least-squares fits, with and without the raters. SciPy's one-way analysis of variance checks the first
fit, and Cronbach's alpha checks the second. Run `uv run --locked agreement.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats


def pairs():
    rng = np.random.default_rng(20261224)
    x = rng.normal(100, 15, 300)
    yield "close", x, x + rng.normal(0, 3, 300)
    yield "one_reads_high", x, 1.1 * x + 4 + rng.normal(0, 3, 300)
    yield "opposite", x, 200 - x + rng.normal(0, 8, 300)
    yield "unrelated", x, rng.normal(100, 15, 300)
    yield "ties", rng.integers(1, 6, 400), rng.integers(1, 6, 400)
    yield "far_from_zero", 1e7 + x, 1e7 + 3 + x + rng.normal(0, 5, 300)


def tables():
    rng = np.random.default_rng(1979)

    def ratings(n, k, subject, rater, error):
        return (
            50
            + rng.normal(0, subject, (n, 1))
            + rng.normal(0, rater, (1, k))
            + rng.normal(0, error, (n, k))
        )

    yield "reliable", ratings(80, 4, 10, 1, 3)
    yield "raters_differ", ratings(60, 5, 5, 8, 2)
    yield "unrelated", ratings(100, 3, 0, 0, 1)
    yield "two_raters", ratings(150, 2, 3, 1, 3)
    yield "many_raters", ratings(6, 40, 2, 2, 2)
    yield "five_points", np.clip(np.round(ratings(200, 3, 1, 0.3, 0.7) - 47), 1, 5).astype(int)
    yield "far_from_zero", 1e7 + ratings(50, 3, 2, 1, 1)


def concordance(x, y):
    covariance = np.cov(x, y, bias=True)
    gap = np.mean(x) - np.mean(y)
    return float(2 * covariance[0, 1] / (np.trace(covariance) + gap**2))


def intraclass(table):
    n, k = table.shape
    # Subtracting a number close to all of them changes no result and keeps the digits of the fits.
    y = (table - np.round(table.mean())).astype(float).ravel()
    subjects = np.kron(np.eye(n), np.ones((k, 1)))
    raters = np.kron(np.ones((n, 1)), np.eye(k)[:, 1:])

    def squares_left(design):
        fit = np.linalg.lstsq(design, y, rcond=None)[0]
        return float(((y - design @ fit) ** 2).sum())

    total = squares_left(np.ones((n * k, 1)))
    within = squares_left(subjects)
    residual = squares_left(np.hstack([subjects, raters]))

    bms = (total - within) / (n - 1)
    wms = within / (n * (k - 1))
    jms = (within - residual) / (k - 1)
    ems = residual / ((n - 1) * (k - 1))

    np.testing.assert_allclose(bms / wms, stats.f_oneway(*y.reshape(n, k)).statistic, rtol=1e-10)
    covariance = np.cov(y.reshape(n, k), rowvar=False)
    alpha = k / (k - 1) * (1 - np.trace(covariance) / covariance.sum())
    np.testing.assert_allclose((bms - ems) / bms, alpha, rtol=1e-10)

    return {
        "OneWaySingle": (bms - wms) / (bms + (k - 1) * wms),
        "AgreementSingle": (bms - ems) / (bms + (k - 1) * ems + k * (jms - ems) / n),
        "ConsistencySingle": (bms - ems) / (bms + (k - 1) * ems),
        "OneWayAverage": (bms - wms) / bms,
        "AgreementAverage": (bms - ems) / (bms + (jms - ems) / n),
        "ConsistencyAverage": (bms - ems) / bms,
    }


def numbers(values):
    return np.asarray(values).ravel().tolist()


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "pairs": [
        {"name": name, "x": numbers(x), "y": numbers(y), "concordance": concordance(x, y)} for name, x, y in pairs()
    ],
    "tables": [
        {"name": name, "raterCount": table.shape[1], "values": numbers(table), "intraclass": intraclass(table)}
        for name, table in tables()
    ],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "agreement.json").write_text(text, encoding="utf-8", newline="\n")
