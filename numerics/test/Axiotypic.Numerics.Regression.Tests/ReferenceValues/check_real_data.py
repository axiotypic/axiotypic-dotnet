"""Check real_data.json against separate fits that mpmath makes to 50 digits. README.md says how to run this.

It writes nothing. It stops with an error if a result of glm is further from the mpmath one than `ALLOWED`.
"""

import json
from pathlib import Path

from mpmath import mp, mpf

mp.dps = 50

# The largest difference allowed. The unit is the standard error for a coefficient or a standard error, and the size of
# the value for the deviance and the log likelihood. real_data.R and RealDataTests.cs use the same units.
ALLOWED = 5e-13


def indicators(values, levels):
    """Return a column of zeros and ones for each level after the first."""
    return [[int(value == level) for value in values] for level in levels[1:]]


def product(left, right):
    return [a * b for a, b in zip(left, right, strict=True)]


def binomial(design, successes, trials):
    return {"design": design, "y": successes, "n": trials, "offset": [mpf(0)] * len(successes)}


def poisson(design, counts, offset):
    return {"design": design, "y": counts, "n": None, "offset": offset}


def model(name, data):
    """Return the rows of a fit. The columns follow the order of the terms in the file."""
    if name == "smallpoxHampstead":
        [sex] = indicators(data["sex"], ["male", "female"])
        [vaccinated] = indicators(data["vaccinated"], ["no", "yes"])
        [older] = indicators(data["age"], ["younger", "older"])
        return binomial([sex, vaccinated, older, product(vaccinated, older)], data["deaths"], data["cases"])
    if name == "typhoidOfficers":
        # One row for each officer, with the cases first in each group.
        groups = list(zip(data["inoculated"], data["age"], data["officers"], data["cases"], strict=True))
        rows = [(status, age, int(i < cases)) for status, age, officers, cases in groups for i in range(officers)]
        status, age, attacked = zip(*rows, strict=True)
        return binomial([*indicators(status, ["never", "once", "twice"]), age], attacked, [1] * len(rows))
    if name == "smallpoxIndia":
        return binomial([data["year"]], data["deaths"], data["cases"])
    if name == "smallpoxEgypt":
        years = [year - 1882 for year in data["year"]]
        return poisson([years], data["admissions"], [mp.log(strength) for strength in data["strength"]])
    if name == "yeastCells":
        groups = zip(data["distribution"], data["cells"], data["squares"], strict=True)
        rows = [(distribution, cells) for distribution, cells, squares in groups for _ in range(squares)]
        distribution, cells = zip(*rows, strict=True)
        return poisson(indicators(distribution, ["I", "II", "III", "IV"]), cells, [mpf(0)] * len(rows))
    if name == "alphaParticles":
        particles = data["particles"]
        experiments = indicators(data["experiment"], ["I", "II", "III", "IV"])
        return poisson([*experiments, particles, *(product(e, particles) for e in experiments)], data["intervals"],
                       [-mp.log(mp.factorial(k)) for k in particles])
    raise ValueError(f"No model for {name}.")


def group_rows(rows):
    """Count equal rows once, because the yeast has 1,600 of them. The sums that follow use the counts."""
    columns = [[1] * len(rows["y"]), *rows["design"]]
    trials = rows["n"] or [None] * len(rows["y"])
    counts = {}
    for key in zip(zip(*columns, strict=True), rows["y"], trials, rows["offset"], strict=True):
        counts[key] = counts.get(key, 0) + 1
    return counts


def log_ratio(y, mean):
    return y * mp.log(mpf(y) / mean) if y else mpf(0)


def fit(rows):
    """Maximize the likelihood with Newton's method, from coefficients of zero apart from the intercept."""
    groups = group_rows(rows)
    size = len(next(iter(groups))[0])
    beta = mp.zeros(size, 1)
    total = mp.fsum(count * y for (_, y, _, _), count in groups.items())
    if rows["n"] is None:
        beta[0] = mp.log(total / mp.fsum(count * mp.exp(offset) for (_, _, _, offset), count in groups.items()))
    else:
        beta[0] = mp.log(total / (sum(rows["n"]) - total))
    # A step can overshoot, so halve it until the likelihood does not fall.
    current = evaluate(groups, beta)
    for _ in range(100):
        step = mp.lu_solve(current["information"], current["score"])
        while True:
            following = evaluate(groups, beta + step)
            if following["logLikelihood"] >= current["logLikelihood"] - mpf(10) ** -40:
                break
            step /= 2
        beta, current = beta + step, following
        if mp.norm(step, mp.inf) < mpf(10) ** -35:
            covariance = current["information"] ** -1
            return {
                "coefficients": list(beta),
                "standardErrors": [mp.sqrt(covariance[i, i]) for i in range(size)],
                "deviance": current["deviance"],
                "logLikelihood": current["logLikelihood"],
            }
    raise ArithmeticError("Newton's method did not converge.")


def evaluate(groups, beta):
    size = len(beta)
    score, information = mp.zeros(size, 1), mp.zeros(size)
    deviance = likelihood = mpf(0)
    for (x, y, n, offset), count in groups.items():
        eta = offset + mp.fsum(a * b for a, b in zip(x, beta, strict=True))
        if n is None:
            mean = weight = mp.exp(eta)
            deviance += 2 * count * (log_ratio(y, mean) - (y - mean))
            likelihood += count * (y * eta - mean - mp.log(mp.factorial(y)))
        else:
            p = 1 / (1 + mp.exp(-eta))
            mean, weight = n * p, n * p * (1 - p)
            deviance += 2 * count * (log_ratio(y, mean) + log_ratio(n - y, n - mean))
            likelihood += count * (mp.log(mp.binomial(n, y)) + y * mp.log(p) + (n - y) * mp.log(1 - p))
        for i in range(size):
            score[i] += count * x[i] * (y - mean)
            for j in range(size):
                information[i, j] += count * x[i] * x[j] * weight
    return {"score": score, "information": information, "deviance": deviance, "logLikelihood": likelihood}


def differences(saved, exact):
    """Return the largest difference of each kind of result, in the units that `ALLOWED` describes."""
    errors = exact["standardErrors"]
    result = {}
    for key in ("coefficients", "standardErrors"):
        pairs = zip(saved[key], exact[key], errors, strict=True)
        result[key] = max(abs(mpf(old) - new) / error for old, new, error in pairs)
    for key in ("deviance", "logLikelihood"):
        result[key] = abs((mpf(saved[key]) - exact[key]) / exact[key])
    return result


def main():
    path = Path(__file__).with_name("real_data.json")
    failed = []
    for case in json.loads(path.read_text(encoding="utf-8"))["cases"]:
        found = differences(case, fit(model(case["name"], case["data"])))
        print(case["name"], *(f"{key} {float(value):.1e}" for key, value in found.items()))
        failed += [f"{case['name']}.{key}" for key, value in found.items() if not value <= ALLOWED]
    if failed:
        raise SystemExit(f"These differ by more than {ALLOWED}: {', '.join(failed)}.")


if __name__ == "__main__":
    main()
