"""Writes scaled_inference.json, which ScaledReferenceTests compares with. README.md says how to run this.

The models come from extended_models.py. This adds each estimate of the dispersion, and the tests and intervals that use it,
to 50 digits. The distributions are integrals of their densities, through the incomplete beta and gamma functions. The data are
synthetic.
"""

import json
from importlib.metadata import version
from pathlib import Path

from extended_models import DOSE, LAWS, LINKS, predict, read, solve
from mpmath import mp, mpf

LEVEL = mpf("0.99")
FIXED = mpf("1.7")

# The last predictor is the one that the reduced model omits.
CASES = [
    {
        "name": "poisson counts of case C34",
        "model": "poisson",
        "link": "log",
        "predictors": [[0, 0, 0, 1, 1]],
        "response": [1, 3, 6, 2, 9],
    },
    {
        "name": "grouped binomial counts with extra variation",
        "model": "binomial",
        "link": "logit",
        "predictors": [DOSE, [0, 1, 1, 0, 0, 1, 1, 0]],
        "response": [1, 9, 3, 4, 20, 7, 28, 25],
        "trials": [30, 35, 40, 30, 32, 38, 33, 29],
    },
    {
        "name": "grouped binomial counts with both weights",
        "model": "binomial",
        "link": "logit",
        "predictors": [DOSE, [0, 1, 1, 0, 0, 1, 1, 0]],
        "response": [1, 9, 3, 4, 20, 7, 28, 25],
        "trials": [30, 35, 40, 30, 32, 38, 33, 29],
        "frequencies": [1, 2, 1, 3, 1, 0, 2, 2],
        "precisions": [1, 0.5, 2, 1, 4, 0.25, 3, 1.5],
    },
    {
        "name": "gaussian with both weights",
        "model": "gaussian",
        "link": "identity",
        "law": "constant",
        "predictors": [DOSE, [0, 1, 1, 0, 0, 1, 1, 0]],
        "response": [-0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14],
        "frequencies": [1, 2, 1, 3, 1, 1, 0, 2],
        "precisions": [1, 0.5, 2, 1, 4, 0.25, 3, 1.5],
    },
    {
        "name": "gaussian without weights",
        "model": "gaussian",
        "link": "identity",
        "law": "constant",
        "predictors": [DOSE, [0, 1, 1, 0, 0, 1, 1, 0]],
        "response": [-0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14],
    },
    {
        "name": "gamma with a log link and exposures",
        "model": "gamma",
        "link": "log",
        "predictors": [DOSE, [0, 1, 0, 1, 1, 0, 0, 1]],
        "response": [0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14],
        "exposure": [1, 2, 1, 1, 1.5, 2, 0.5, 1],
        "precisions": [1, 0.5, 2, 1, 4, 0.25, 3, 1.5],
    },
    {
        "name": "gamma with a negative reciprocal link",
        "model": "gamma",
        "link": "negative reciprocal",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [9.5, 4, 3.5, 2.75, 2.5, 1.5, 1.75, 1.25],
    },
    {
        "name": "gamma with an identity link and an interval that starts at zero",
        "model": "gamma",
        "link": "identity",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [1.5, 1.25, 4.5, 3, 7.5, 4, 9, 8.25],
    },
    {
        "name": "probit with extra variation",
        "model": "binomial",
        "link": "probit",
        "predictors": [DOSE],
        "response": [1, 9, 3, 4, 20, 7, 28, 25],
        "trials": [30, 35, 40, 30, 32, 38, 33, 29],
    },
    {
        "name": "quasi power variance with a square root link",
        "model": "quasi",
        "link": "square root",
        "law": "power 1.5",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [1, 3, 0.5, 5, 9, 4, 12, 31],
        "frequencies": [1, 2, 1, 3, 1, 1, 2, 1],
    },
]


def upper(statistic, count, df):
    """Return the upper probability of an F statistic, or of a chi-squared statistic without denominator degrees of freedom."""
    if df is None:
        return mp.gammainc(mpf(count) / 2, statistic / 2, mp.inf, regularized=True)
    return mp.betainc(mpf(df) / 2, mpf(count) / 2, 0, df / (df + count * statistic), regularized=True)


def find_critical(df):
    """Return the number of standard errors on each side of an interval, by bisection of the two-sided probability."""
    low, high = mpf(0), mpf(200)
    for _ in range(200):
        middle = (low + high) / 2
        low, high = (middle, high) if upper(middle**2, 1, df) > 1 - LEVEL else (low, middle)
    return (low + high) / 2


def get_deviance(case, rows, beta):
    _, unit = LAWS[case.get("law", case["model"])]
    if unit is None:
        return None
    inverse = LINKS[case["link"]][1]
    return mp.fsum(
        row["frequency"] * row["precision"] * row["n"] * unit(row["y"], inverse(predict(row, beta)))
        for row in rows
        if row["frequency"]
    )


def get_limits(case, low, high):
    """Return the means at two linear predictors. A predictor without a mean gives the end of the range of the means."""
    inverse = LINKS[case["link"]][1]
    if case["model"] == "gaussian":
        return [low, high]
    if case["link"] == "negative reciprocal":
        return [inverse(low), inverse(high) if high < 0 else None]
    if case["link"] in ("identity", "square root"):
        return [inverse(low) if low > 0 else mpf(0), inverse(high)]
    return [inverse(low), inverse(high)]


def describe(case):
    rows = read(case)
    beta, (_, information, pearson) = solve(case, rows)
    size = len(beta)
    unit = information**-1
    deviance = get_deviance(case, rows, beta)
    df = int(mp.fsum(row["frequency"] for row in rows)) - size
    # Drop the last column.
    smaller = [{**row, "x": row["x"][:-1]} for row in rows]
    reduced = get_deviance(case, smaller, solve(case, smaller)[0])
    scales = {"Pearson": (pearson / df, df), "fixed": (FIXED, None)}
    if deviance is not None:
        scales["deviance"] = (deviance / df, df)
    results = []
    for method, (scale, own) in scales.items():
        critical = find_critical(own)
        tests = []
        for j in range(size):
            error = mp.sqrt(scale * unit[j, j])
            tests.append([float(v) for v in (beta[j], error, beta[j] / error, upper((beta[j] / error) ** 2, 1, own))])
        intervals = []
        for row in rows:
            eta = predict(row, beta)
            error = mp.sqrt(scale * mp.fsum(row["x"][i] * unit[i, j] * row["x"][j] for i in range(size) for j in range(size)))
            low, high = get_limits(case, eta - critical * error, eta + critical * error)
            intervals.append([float(low), None if high is None else float(high)])
        # All coefficients but the first are zero.
        block = mp.matrix([[unit[i, j] for j in range(1, size)] for i in range(1, size)])
        rest = mp.matrix([beta[j] for j in range(1, size)])
        wald = (rest.T * mp.lu_solve(block, rest))[0] / scale / (1 if own is None else size - 1)
        result = {
            "method": method,
            "dispersion": float(scale),
            "degreesOfFreedom": own,
            "scaledPearson": float(pearson / scale),
            "tests": tests,
            "intervals": intervals,
            "wald": [float(wald), float(upper(wald, size - 1, own))],
        }
        if deviance is not None:
            statistic = (reduced - deviance) / scale
            result["scaledDeviance"] = float(deviance / scale)
            result["comparison"] = [float(reduced - deviance), float(statistic), float(upper(statistic, 1, own))]
        results.append(result)
    return {
        "unitCovariance": [[float(unit[i, j]) for j in range(size)] for i in range(size)],
        "results": results,
    }


def main():
    document = {"versions": {"mpmath": version("mpmath")}, "level": float(LEVEL), "fixed": float(FIXED), "cases": []}
    for case in CASES:
        data = {key: value for key, value in case.items() if key != "name"}
        document["cases"].append({"name": case["name"], "data": data} | describe(case))
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("scaled_inference.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
