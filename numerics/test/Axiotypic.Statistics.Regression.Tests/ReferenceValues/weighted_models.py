"""Writes weighted_models.json, the fits that WeightedReferenceTests compares with. README.md says how to run this.

mpmath solves the weighted score equations with Newton's method to 50 digits. The sums name the frequency and the
precision of each row, and use neither repeated rows nor scaled ones. The data are synthetic.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import mp, mpf

mp.dps = 50

CASES = [
    {
        "name": "gaussian with both weights",
        "family": "gaussian",
        "predictors": [[0.1, 0.7, 1.3, 1.9, 2.2, 2.9, 3.1, 3.3], [0, 0, 1, 1, 0, 1, 0, 1]],
        "response": [2.1, 2.8, 3.0, 2.3, 9.5, 3.9, 2.4, 3.6],
        "offset": [1, 1, 1, 2, 2, 2, 3, 3],
        "frequencies": [3, 1, 2, 5, 0, 1, 4, 2],
        "precisions": [1, 0.5, 2.75, 4, 100, 0.1, 1.5, 0.3],
    },
    {
        "name": "gaussian far from zero",
        "family": "gaussian",
        "predictors": [[2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009]],
        "response": [1000002.1, 1000002.8, 1000003, 1000002.3, 1000003.1, 1000003.9, 1000002.4, 1000003.6, 1000004.1],
        "precisions": [1, 3, 0.2, 5, 1, 7, 0.4, 2, 1.1],
    },
    {
        "name": "gaussian with unequal precisions and no intercept",
        "family": "gaussian",
        "intercept": False,
        "predictors": [[3, 1, 4, 1, 5, 9, 2], [2, 7, 1, 8, 2, 8, 1]],
        "response": [1.5, -2.25, 4.75, 0.5, 3, 6.5, -1],
        "precisions": [1e-6, 1e6, 1, 1e3, 1e-3, 10, 0.1],
    },
    {
        "name": "binomial with frequencies",
        "family": "binomial",
        "predictors": [[-1.5, -1, -0.5, 0, 0.5, 1, 1.5], [1, 0, 1, 0, 1, 0, 1]],
        "response": [1, 0, 3, 5, 0, 7, 9],
        "trials": [10, 4, 8, 10, 0, 9, 10],
        "offset": [0.2, -0.1, 0, 0.3, 0, -0.2, 0.1],
        "frequencies": [2, 7, 1, 3, 0, 1, 2],
    },
    {
        "name": "binomial with both weights",
        "family": "binomial",
        "predictors": [[-1.5, -1, -0.5, 0, 0.5, 1, 1.5]],
        "response": [1, 0, 3, 5, 6, 7, 9],
        "trials": [10, 4, 8, 10, 7, 9, 10],
        "frequencies": [2, 7, 1, 3, 1, 1, 2],
        "precisions": [0.5, 0.25, 1, 2, 0.75, 0.3, 0.6],
    },
    {
        "name": "poisson with both weights",
        "family": "poisson",
        "predictors": [[-1, 0, 1, 2, -1, 0, 1, 2], [0, 0, 0, 0, 1, 1, 1, 1]],
        "response": [0, 2, 4, 3, 1, 5, 7, 10],
        "exposure": [1, 2, 1, 1, 1, 2, 2, 1],
        "frequencies": [1, 4, 2, 1, 3, 1, 1, 2],
        "precisions": [1, 0.8, 0.5, 3, 1.25, 0.9, 2, 0.4],
    },
    {
        # One row for each reading and outcome. The readings are invented.
        "name": "failures by temperature",
        "family": "binomial",
        "predictors": [[48, 55, 55, 60, 60, 62, 65, 65, 70, 70, 74, 74, 80]],
        "response": [1, 1, 0, 1, 0, 1, 1, 0, 1, 0, 1, 0, 0],
        "trials": [1] * 13,
        "frequencies": [1, 2, 1, 1, 2, 1, 1, 4, 1, 5, 1, 3, 4],
    },
]


def log_ratio(y, mean):
    return y * mp.log(y / mean) if y else mpf(0)


def describe(family, y, n, eta):
    """Return the mean on the count scale, its derivative by eta, the variance and the unit deviance."""
    if family == "gaussian":
        return eta, mpf(1), mpf(1), (y - eta) ** 2
    if family == "poisson":
        mean = mp.exp(eta)
        return mean, mean, mean, 2 * (log_ratio(y, mean) - (y - mean))
    p = 1 / (1 + mp.exp(-eta))
    mean, variance = n * p, n * p * (1 - p)
    return mean, variance, variance, 2 * (log_ratio(y, mean) + log_ratio(n - y, n - mean))


def log_likelihood(family, rows, beta, deviance):
    count = mp.fsum(row["frequency"] for row in rows)
    if family == "gaussian":
        # The variance of row i is s / precision. The best s is the deviance divided by the number of observations.
        s = deviance / count
        total = mpf(0)
        for row in rows:
            variance = s / row["precision"]
            error = row["y"] - predict(row, beta)
            total -= row["frequency"] * (mp.log(2 * mp.pi * variance) + error**2 / variance) / 2
        return total
    if any(row["precision"] != 1 for row in rows):
        return None
    total = mpf(0)
    for row in rows:
        if not row["frequency"]:
            continue
        y, n, eta = row["y"], row["n"], predict(row, beta)
        if family == "poisson":
            total += row["frequency"] * (y * eta - mp.exp(eta) - mp.log(mp.factorial(y)))
        else:
            p = 1 / (1 + mp.exp(-eta))
            total += row["frequency"] * (mp.log(mp.binomial(n, y)) + y * mp.log(p) + (n - y) * mp.log(1 - p))
    return total


def predict(row, beta):
    return row["offset"] + mp.fsum(a * b for a, b in zip(row["x"], beta, strict=True))


def read(case):
    size = len(case["response"])
    columns = [[1] * size] if case.get("intercept", True) else []
    columns += case["predictors"]
    offset = [mp.log(mpf(e)) for e in case["exposure"]] if "exposure" in case else case.get("offset", [0] * size)
    return [
        {
            "x": [mpf(column[i]) for column in columns],
            "y": mpf(case["response"][i]),
            "n": mpf(case["trials"][i]) if "trials" in case else None,
            "offset": mpf(offset[i]),
            "frequency": mpf(case.get("frequencies", [1] * size)[i]),
            "precision": mpf(case.get("precisions", [1] * size)[i]),
        }
        for i in range(size)
    ]


def evaluate(family, rows, beta):
    size = len(beta)
    score, information, deviance = mp.zeros(size, 1), mp.zeros(size), mpf(0)
    for row in rows:
        if not row["frequency"]:
            continue
        weight = row["frequency"] * row["precision"]
        mean, slope, variance, unit = describe(family, row["y"], row["n"], predict(row, beta))
        deviance += weight * unit
        for i in range(size):
            score[i] += weight * row["x"][i] * slope * (row["y"] - mean) / variance
            for j in range(size):
                information[i, j] += weight * row["x"][i] * row["x"][j] * slope**2 / variance
    return score, information, deviance


def fit(case):
    family, rows = case["family"], read(case)
    beta = mp.zeros(len(rows[0]["x"]), 1)
    for _ in range(100):
        score, information, deviance = evaluate(family, rows, beta)
        step = mp.lu_solve(information, score)
        # Halve a step that raises the deviance. Newton's method converges from zero on every case here.
        while evaluate(family, rows, beta + step)[2] > deviance + mpf(10) ** -30 * (1 + deviance):
            step /= 2
        beta += step
        if mp.norm(step, mp.inf) < mpf(10) ** -35:
            break
    else:
        raise ArithmeticError("Newton's method did not converge.")
    _, information, deviance = evaluate(family, rows, beta)
    size = len(beta)
    count = mp.fsum(row["frequency"] for row in rows)
    dispersion = deviance / (count - size) if family == "gaussian" else mpf(1)
    covariance = dispersion * information**-1
    means = [describe(family, row["y"], 1 if row["n"] is not None else None, predict(row, beta))[0] for row in rows]
    likelihood = log_likelihood(family, rows, beta, deviance)
    return {
        "coefficients": [float(b) for b in beta],
        "covariance": [[float(covariance[i, j]) for j in range(size)] for i in range(size)],
        "fittedValues": [float(mean) for mean in means],
        "deviance": float(deviance),
        "dispersion": float(dispersion),
        "logLikelihood": None if likelihood is None else float(likelihood),
    }


def main():
    document = {"versions": {"mpmath": version("mpmath")}, "cases": []}
    for case in CASES:
        data = {key: value for key, value in case.items() if key != "name"}
        document["cases"].append({"name": case["name"], "data": data} | fit(case))
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("weighted_models.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
