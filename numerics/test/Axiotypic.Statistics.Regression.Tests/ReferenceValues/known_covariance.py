"""Writes known_covariance.json, the fits that KnownCovarianceTests compares with. README.md says how to run this.

mpmath inverts the covariance of the errors and solves the normal equations to 60 digits. The library whitens the rows
and never forms those equations. Only the whitened residuals need a Cholesky factor here too. Every number of the data
is read as the double nearest to it. The data are synthetic, except those of Longley, which come from the NIST file of
the Numerics tests.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import mp, mpf

mp.dps = 60

HERE = Path(__file__).parent
NIST = HERE / "../../Axiotypic.Numerics.Tests/ReferenceValues/nist_least_squares.json"


def decaying(size, correlation, deviations=None):
    """Return a covariance whose correlation falls by the same factor for each row between two errors."""
    d = deviations or [1.0] * size
    return [[correlation ** abs(i - j) * (d[i] * d[j]) for j in range(size)] for i in range(size)]


def diagonal(variances):
    """Return the covariance of independent errors."""
    return [[v if i == j else 0 for j in range(len(variances))] for i, v in enumerate(variances)]


def smooth(size, width):
    """Return the covariance of a smooth curve at whole numbers. A larger width brings it closer to a singular one."""
    return [[1 / (1 + (i - j) ** 2 / width) for j in range(size)] for i in range(size)]


# This width puts the covariance just above the limit of the library.
SMOOTH_WIDTH = 80.0

# Small fixed errors, so that no random generator is needed.
NOISE = [0.31, -0.84, 0.52, 1.13, -0.27, -0.66, 0.95, -1.21, 0.08, 0.74, -0.45, 0.19]


def longley():
    cases = json.loads(NIST.read_text(encoding="utf-8"))["cases"]
    data = next(case for case in cases if case["name"] == "Longley")
    size = len(data["y"])
    count = len(data["x"]) // size
    return {
        "name": "Longley with correlated years",
        "predictors": [[data["x"][i * count + j] for i in range(size)] for j in range(count)],
        "response": data["y"],
        "covariance": decaying(size, 0.5),
    }


def time_stamps():
    start = 1.7e9
    seconds = [0, 60, 125, 180, 260, 300, 355, 420, 490, 540, 610, 660]
    level = [2, 5, 3, 7, 1, 4, 6, 2, 5, 8, 3, 6]
    return {
        "predictors": [[start + s for s in seconds], level],
        "response": [
            20 + 0.003 * s + 0.0002 * z + 1e-6 * e for s, z, e in zip(seconds, level, NOISE, strict=True)
        ],
        "covariance": decaying(12, 0.5, [1e-6 if i % 3 else 4e-6 for i in range(12)]),
    }


def cases():
    yield {
        "name": "small with an offset",
        "predictors": [[0, 1, 2, 4]],
        "response": [1, 4, 4, 9],
        "offset": [0, 1, 0, 2],
        "covariance": [[4, 2, 0, 0], [2, 5, 2, 0], [0, 2, 2, 1], [0, 0, 1, 3]],
    }
    yield longley()
    yield {
        "name": "no intercept and unequal units",
        "intercept": False,
        "predictors": [[3, 1, 4, 1, 5, 9, 2], [2, 7, 1, 8, 2, 8, 1]],
        "response": [1.5, -2.25, 4.75, 0.5, 3, 6.5, -1],
        "covariance": decaying(7, -0.5, [1e-3, 1e3, 1, 30, 0.1, 3, 0.5]),
    }
    yield {
        "name": "independent errors",
        "predictors": [[2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009]],
        "response": [1000002.1, 1000002.8, 1000003, 1000002.3, 1000003.1, 1000003.9, 1000002.4, 1000003.6, 1000004.1],
        "covariance": diagonal([1, 3, 0.25, 5, 1, 7, 0.5, 2, 1.5]),
    }
    yield {
        "name": "as many coefficients as rows",
        "predictors": [[0, 1, 3], [1, 0, 2]],
        "response": [2, 5, 4],
        "covariance": [[2, 1, 0.5], [1, 3, 1], [0.5, 1, 4]],
    }
    first = [0.3, 1.1, 2.4, 2.9, 4.2, 5.3, 6.1]
    yield {
        "name": "nearly repeated predictors",
        "predictors": [first, [v + 1e-10 * e for v, e in zip(first, NOISE, strict=False)]],
        "response": [1.2, 3.4, 2.2, 5.1, 4.8, 7.7, 6.3],
        "covariance": decaying(7, 0.6, [0.3, 1.7, 0.9, 2.3, 0.1, 1.3, 0.7]),
    }
    full = time_stamps()
    yield {"name": "time stamps"} | full
    yield {"name": "time stamps without the second predictor"} | full | {"predictors": full["predictors"][:1]}
    # The reciprocal condition number is given in the results. The limit of the library is 1e-10.
    size = 12
    covariance = smooth(size, SMOOTH_WIDTH)
    root = mp.cholesky(mp.matrix(covariance))
    errors = root * mp.matrix([mpf(e) for e in NOISE])
    x = [0, 3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5]
    yield {
        "name": "nearly singular",
        "predictors": [x],
        "response": [float(1 + 2 * mpf(x[i]) + errors[i]) for i in range(size)],
        "covariance": covariance,
    }


def fit(case):
    size = len(case["response"])
    columns = ([[1] * size] if case.get("intercept", True) else []) + case["predictors"]
    x = mp.matrix([[mpf(column[i]) for column in columns] for i in range(size)])
    offset = mp.matrix([mpf(v) for v in case.get("offset", [0] * size)])
    y = mp.matrix([mpf(v) for v in case["response"]]) - offset
    covariance = mp.matrix([[mpf(v) for v in row] for row in case["covariance"]])
    precision = covariance**-1
    inverse = (x.T * precision * x) ** -1
    beta = inverse * (x.T * precision * y)
    mean = x * beta
    residuals = y - mean
    squares = (residuals.T * precision * residuals)[0]
    count, rank = size, len(columns)
    saturated = count == rank
    profile = None if saturated else count + count * mp.log(squares / count)
    constant = count * mp.log(2 * mp.pi) + mp.log(mp.det(covariance))
    roots = [mp.sqrt(covariance[i, i]) for i in range(size)]
    correlation = mp.matrix(size)
    for i in range(size):
        for j in range(size):
            correlation[i, j] = covariance[i, j] / roots[i] / roots[j]
    whitened = mp.lu_solve(mp.cholesky(covariance), residuals)
    return {
        "coefficients": [float(b) for b in beta],
        "inverseInformation": [[float(inverse[i, j]) for j in range(rank)] for i in range(rank)],
        "standardErrors": [float(mp.sqrt(inverse[i, i])) for i in range(rank)],
        "fittedValues": [float(mean[i] + offset[i]) for i in range(size)],
        "residuals": [0.0 if saturated else float(r) for r in residuals],
        "whitenedResiduals": [0.0 if saturated else float(w) for w in whitened],
        "sumOfSquares": 0.0 if saturated else float(squares),
        "scale": None if saturated else float(squares / (count - rank)),
        "logLikelihoodKnown": float(-(constant + (0 if saturated else squares)) / 2),
        "logLikelihoodEstimated": None if saturated else float(-(constant + profile) / 2),
        "reciprocalCondition": float(1 / (mp.mnorm(correlation, 1) * mp.mnorm(correlation**-1, 1))),
    }


def main():
    document = {"versions": {"mpmath": version("mpmath")}, "cases": []}
    results = {}
    for case in cases():
        data = {key: value for key, value in case.items() if key != "name"}
        results[case["name"]] = fit(case)
        document["cases"].append({"name": case["name"], "data": data} | results[case["name"]])
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (HERE / "known_covariance.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
