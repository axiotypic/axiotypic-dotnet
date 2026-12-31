"""Writes extended_models.json, which ExtendedReferenceTests compares with. README.md says how to run this.

mpmath evaluates the links and solves the score equations to 50 digits. Each link and variance law is its definition,
with no rearrangement for small or large values. The data are synthetic.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import mp, mpf

mp.dps = 50


def normal(eta):
    return mp.erfc(-eta / mp.sqrt(2)) / 2


# The link, its inverse and the derivative of the inverse.
LINKS = {
    "identity": (lambda m: m, lambda e: e, lambda e: mpf(1)),
    "log": (mp.log, mp.exp, mp.exp),
    "logit": (
        lambda m: mp.log(m / (1 - m)),
        lambda e: 1 / (1 + mp.exp(-e)),
        lambda e: mp.exp(-e) / (1 + mp.exp(-e)) ** 2,
    ),
    "probit": (lambda m: mp.sqrt(2) * mp.erfinv(2 * m - 1), normal, mp.npdf),
    "cloglog": (lambda m: mp.log(-mp.log(1 - m)), lambda e: -mp.expm1(-mp.exp(e)), lambda e: mp.exp(e - mp.exp(e))),
    "negative reciprocal": (lambda m: -1 / m, lambda e: -1 / e, lambda e: 1 / e**2),
    "square root": (mp.sqrt, lambda e: e**2, lambda e: 2 * e),
}


def log_ratio(y, mean):
    return y * mp.log(y / mean) if y else mpf(0)


# The variance and the unit deviance of an observation y with the mean m.
LAWS = {
    "constant": (lambda m: mpf(1), lambda y, m: (y - m) ** 2),
    "binomial": (lambda m: m * (1 - m), lambda y, m: 2 * (log_ratio(y, m) + log_ratio(1 - y, 1 - m))),
    "poisson": (lambda m: m, lambda y, m: 2 * (log_ratio(y, m) - (y - m))),
    "gamma": (lambda m: m**2, lambda y, m: 2 * ((y - m) / m - mp.log(y / m))),
    "negative binomial 4": (
        lambda m: m + m**2 / 4,
        lambda y, m: 2 * (log_ratio(y, m) - (y + 4) * mp.log((y + 4) / (m + 4))),
    ),
    "power 1.5": (lambda m: m ** mpf(1.5), None),
}

PREDICTORS = {
    "logit": [-740, -40, -8, -1.5, -1e-9, 0, 0.3, 5, 36],
    "log": [-740, -30, -1, 0, 0.25, 12, 700],
    "probit": [-37, -20, -8, -3, -1, -1e-9, 0, 0.5, 1.96, 5, 8],
    "cloglog": [-740, -40, -20, -5, -1, -0.36651292058166435, 0, 1, 2, 3.4],
    "negative reciprocal": [-1e150, -20, -1, -0.3333333333333333, -1e-150],
    "identity": [-3, 0, 2.5],
}

DOSE = [-1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2]
CASES = [
    {
        "name": "probit with trials, offsets and frequencies",
        "model": "binomial",
        "link": "probit",
        "predictors": [DOSE, [1, 0, 1, 0, 1, 0, 1, 0]],
        "response": [1, 0, 3, 5, 0, 7, 9, 11],
        "trials": [10, 4, 8, 10, 0, 9, 10, 11],
        "offset": [0.2, -0.1, 0, 0.3, 0, -0.2, 0.1, 0],
        "frequencies": [2, 7, 1, 3, 0, 1, 2, 1],
    },
    {
        "name": "cloglog with exposures",
        "model": "binomial",
        "link": "cloglog",
        "predictors": [DOSE],
        "response": [1, 0, 3, 5, 6, 7, 9, 11],
        "trials": [10, 4, 8, 10, 7, 9, 10, 12],
        "exposure": [1, 2, 1, 1, 1.5, 2, 0.5, 1],
    },
    {
        "name": "cloglog with both weights",
        "model": "binomial",
        "link": "cloglog",
        "predictors": [DOSE],
        "response": [1, 0, 3, 5, 6, 7, 9, 11],
        "trials": [10, 4, 8, 10, 7, 9, 10, 12],
        "frequencies": [2, 7, 1, 3, 1, 1, 2, 1],
        "precisions": [0.5, 0.25, 1, 2, 0.75, 0.3, 0.6, 1],
    },
    {
        "name": "gamma with a log link and exposures",
        "model": "gamma",
        "link": "log",
        "predictors": [DOSE, [0, 1, 0, 1, 1, 0, 0, 1]],
        "response": [0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14],
        "exposure": [1, 2, 1, 1, 1.5, 2, 0.5, 1],
        "frequencies": [1, 2, 1, 3, 1, 1, 0, 2],
        "precisions": [1, 0.5, 2, 1, 4, 0.25, 3, 1.5],
    },
    {
        "name": "gamma with an identity link",
        "model": "gamma",
        "link": "identity",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [1.5, 1.25, 4.5, 3, 7.5, 4, 9, 8.25],
        "precisions": [1, 3, 1, 0.5, 2, 1, 1, 0.25],
    },
    {
        "name": "gamma with a negative reciprocal link",
        "model": "gamma",
        "link": "negative reciprocal",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [9.5, 6, 3.5, 2.75, 2.5, 1.5, 1.75, 1.25],
        "frequencies": [1, 2, 1, 3, 1, 1, 2, 2],
    },
    {
        "name": "gamma in small units without an intercept",
        "model": "gamma",
        "link": "identity",
        "intercept": False,
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8], [3, 1, 4, 1, 5, 9, 2, 6]],
        "response": [1.5e-9, 1.25e-9, 4.5e-9, 3e-9, 7.5e-9, 4e-9, 9e-9, 8.25e-9],
    },
    {
        "name": "exponential with a log link",
        "model": "exponential",
        "link": "log",
        "predictors": [DOSE],
        "response": [0.05, 1.9, 0.8, 0.1, 6.5, 2.75, 0.3, 14],
        "frequencies": [1, 2, 1, 3, 1, 1, 2, 1],
    },
    {
        "name": "exponential means of several waits with an identity link",
        "model": "exponential",
        "link": "identity",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [1.5, 1.25, 4.5, 3, 7.5, 4, 9, 8.25],
        "precisions": [1, 3, 1, 5, 2, 1, 1, 4],
    },
    {
        "name": "quasi poisson with an identity link",
        "model": "quasi",
        "link": "identity",
        "law": "poisson",
        "predictors": [[1, 2, 3, 4, 5, 6, 7, 8]],
        "response": [1, 3, 0, 5, 9, 4, 12, 16],
    },
    {
        "name": "quasi poisson with its own link",
        "model": "quasi",
        "link": "log",
        "law": "poisson",
        "predictors": [[0, 0, 0, 0, 1, 1, 1, 1]],
        "response": [1, 3, 6, 2, 9, 0, 14, 5],
        "exposure": [1, 2, 1, 1, 1, 2, 2, 1],
    },
    {
        "name": "quasi binomial for fractions with a probit link",
        "model": "quasi",
        "link": "probit",
        "law": "binomial",
        "predictors": [DOSE],
        "response": [0, 0.125, 0.0625, 0.5, 0.375, 0.75, 0.9, 1],
        "precisions": [1, 3, 1, 5, 2, 1, 1, 4],
    },
    {
        "name": "quasi binomial with a log link",
        "model": "quasi",
        "link": "log",
        "law": "binomial",
        "predictors": [DOSE],
        "response": [1, 0, 3, 3, 2, 5, 5, 8],
        "trials": [10, 4, 12, 10, 7, 11, 10, 12],
    },
    {
        "name": "quasi constant variance with a log link",
        "model": "quasi",
        "link": "log",
        "law": "constant",
        "predictors": [DOSE],
        "response": [-0.25, 1.9, 0.8, 1.4, 6.5, 2.75, 9, 14],
        "precisions": [1, 3, 1, 5, 2, 1, 1, 4],
    },
    {
        "name": "quasi negative binomial",
        "model": "quasi",
        "link": "log",
        "law": "negative binomial 4",
        "predictors": [DOSE],
        "response": [1, 3, 0, 5, 9, 4, 12, 31],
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


def read(case):
    size = len(case["response"])
    columns = [[1] * size] if case.get("intercept", True) else []
    columns += case["predictors"]
    offset = [mp.log(mpf(e)) for e in case["exposure"]] if "exposure" in case else case.get("offset", [0] * size)
    trials = case.get("trials", [1] * size)
    return [
        {
            "x": [mpf(column[i]) for column in columns],
            "count": mpf(case["response"][i]),
            # A row without trials has a frequency of zero.
            "y": mpf(case["response"][i]) / max(trials[i], 1),
            "n": mpf(trials[i]),
            "offset": mpf(offset[i]),
            "frequency": mpf(case.get("frequencies", [1] * size)[i]),
            "precision": mpf(case.get("precisions", [1] * size)[i]),
        }
        for i in range(size)
    ]


def predict(row, beta):
    return row["offset"] + mp.fsum(a * b for a, b in zip(row["x"], beta, strict=True))


def is_possible(case, eta):
    link, law = case["link"], case.get("law", case["model"])
    if link in ("identity", "square root"):
        return law == "constant" or eta > 0
    if link == "negative reciprocal":
        return eta < 0
    return eta < 0 if link == "log" and law == "binomial" else True


def evaluate(case, rows, beta):
    """Return the score, the expected information and the Pearson statistic, or None for an impossible mean."""
    size = len(beta)
    _, inverse, derivative = LINKS[case["link"]]
    variance, _ = LAWS[case.get("law", "gamma" if case["model"] == "exponential" else case["model"])]
    score, information, pearson = mp.zeros(size, 1), mp.zeros(size), mpf(0)
    for row in rows:
        if not row["frequency"]:
            continue
        eta = predict(row, beta)
        if not is_possible(case, eta):
            return None
        mean, slope = inverse(eta), derivative(eta)
        weight = row["frequency"] * row["precision"] * row["n"] / variance(mean)
        pearson += weight * (row["y"] - mean) ** 2
        for i in range(size):
            score[i] += weight * row["x"][i] * slope * (row["y"] - mean)
            for j in range(size):
                information[i, j] += weight * row["x"][i] * row["x"][j] * slope**2
    return score, information, pearson


def start(case, rows):
    """Return the least-squares coefficients for the link of means halfway between the data and their average."""
    size = len(rows[0]["x"])
    link = LINKS[case["link"]][0]
    used = [row for row in rows if row["frequency"]]
    average = mp.fsum(row["y"] for row in used) / len(used)
    normal_matrix, right = mp.zeros(size), mp.zeros(size, 1)
    for row in used:
        target = link((row["y"] + average) / 2) - row["offset"]
        for i in range(size):
            right[i] += row["x"][i] * target
            for j in range(size):
                normal_matrix[i, j] += row["x"][i] * row["x"][j]
    return mp.lu_solve(normal_matrix, right)


def solve(case, rows):
    beta = start(case, rows)
    current = evaluate(case, rows, beta)
    for _ in range(2000):
        score, information, _ = current
        step = mp.lu_solve(information, score)
        # Stay where every mean is possible, and make the score smaller in the units of its own standard deviation.
        length = (score.T * step)[0]
        while True:
            following = evaluate(case, rows, beta + step)
            if following is not None:
                new_score, new_information, _ = following
                if (new_score.T * mp.lu_solve(new_information, new_score))[0] <= length * (1 + mpf(10) ** -10):
                    break
            step /= 2
            if mp.norm(step, mp.inf) < mpf(10) ** -45 * mp.norm(beta, mp.inf):
                break
        beta += step
        current = evaluate(case, rows, beta)
        if mp.norm(step, mp.inf) < mpf(10) ** -35 * mp.norm(beta, mp.inf):
            return beta, current
    raise ArithmeticError("Scoring did not converge.")


def log_likelihood(case, rows, means, deviance):
    model = case["model"]
    used = [(row, mean) for row, mean in zip(rows, means, strict=True) if row["frequency"]]
    if model == "quasi" or (model == "binomial" and "precisions" in case):
        return None
    if model == "binomial":
        return mp.fsum(
            row["frequency"]
            * (
                mp.log(mp.binomial(row["n"], row["count"]))
                + row["count"] * mp.log(mean)
                + (row["n"] - row["count"]) * mp.log(1 - mean)
            )
            for row, mean in used
        )

    def total(shape):
        result = mpf(0)
        for row, mean in used:
            own = shape * row["precision"]
            rate = own / mean
            density = own * mp.log(rate) - mp.loggamma(own) + (own - 1) * mp.log(row["y"]) - rate * row["y"]
            result += row["frequency"] * density
        return result

    if model == "exponential":
        return total(mpf(1))

    def slope(shape):
        parts = (
            r["frequency"] * r["precision"] * (mp.log(shape * r["precision"]) - mp.digamma(shape * r["precision"]))
            for r, _ in used
        )
        return mp.fsum(parts) - deviance / 2

    guess = mp.fsum(row["frequency"] for row, _ in used) / deviance
    return total(mp.findroot(slope, (guess, 2 * guess), solver="anderson", tol=mpf(10) ** -60, maxsteps=200))


def fit(case):
    rows = read(case)
    beta, (_, information, pearson) = solve(case, rows)
    size = len(beta)
    _, inverse, _ = LINKS[case["link"]]
    _, unit = LAWS[case.get("law", "gamma" if case["model"] == "exponential" else case["model"])]
    means = [inverse(predict(row, beta)) for row in rows]
    deviance = None
    if unit is not None:
        deviance = mp.fsum(
            row["frequency"] * row["precision"] * row["n"] * unit(row["y"], mean)
            for row, mean in zip(rows, means, strict=True)
            if row["frequency"]
        )
    count = mp.fsum(row["frequency"] for row in rows)
    dispersion = mpf(1) if case["model"] in ("binomial", "exponential") else pearson / (count - size)
    covariance = dispersion * information**-1
    likelihood = log_likelihood(case, rows, means, deviance)
    return {
        "coefficients": [float(b) for b in beta],
        "covariance": [[float(covariance[i, j]) for j in range(size)] for i in range(size)],
        "fittedValues": [float(mean) for mean in means],
        "deviance": None if deviance is None else float(deviance),
        "pearson": float(pearson),
        "dispersion": float(dispersion),
        "logLikelihood": None if likelihood is None else float(likelihood),
    }


def describe_link(name):
    link, inverse, derivative = LINKS[name]
    points = []
    for value in PREDICTORS[name]:
        # The tails need more digits than the result, because one minus a mean cancels.
        with mp.workdps(700):
            eta = mpf(value)
            mean, slope = inverse(eta), derivative(eta)
            point = {"predictor": value, "mean": float(mean), "derivative": float(slope)}
            if 0 < mean < 1:
                point |= {
                    "complement": float(1 - mean),
                    "rate": float(slope / mean),
                    "complementRate": float(slope / (1 - mean)),
                    "log": float(mp.log(mean)),
                    "logComplement": float(mp.log(1 - mean)),
                }
            points.append(point)
    # The quantile of a mean that a double holds exactly.
    means = [0.5, 1e-300, 1e-12, 0.1, 0.25, 0.5000001, 0.75, 0.99, 1 - 2**-40]
    if name == "identity":
        means = [-2.5, 0, 4]
    with mp.workdps(700):
        inverses = (
            [{"mean": mean, "predictor": float(link(mpf(mean)))} for mean in means]
            if name != "probit"
            else [{"mean": mean, "predictor": float(find_quantile(mpf(mean)))} for mean in means]
        )
    return {"name": name, "points": points, "inverses": inverses}


def find_quantile(p):
    """Return the standard normal quantile by bisection, because erfinv is slow at many digits."""
    if p == 0.5:
        return mpf(0)
    with mp.workdps(60):
        low, high = mpf(-40), mpf(40)
        for _ in range(240):
            middle = (low + high) / 2
            low, high = (middle, high) if normal(middle) < p else (low, middle)
        return (low + high) / 2


def main():
    links = [describe_link(name) for name in PREDICTORS]
    document = {"versions": {"mpmath": version("mpmath")}, "links": links, "cases": []}
    for case in CASES:
        data = {key: value for key, value in case.items() if key != "name"}
        document["cases"].append({"name": case["name"], "data": data} | fit(case))
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("extended_models.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
