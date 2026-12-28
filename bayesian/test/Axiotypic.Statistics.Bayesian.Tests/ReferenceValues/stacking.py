"""Write stacking.json from ArviZ Stats with uv run --locked --group arviz stacking.py.

With --check, compare the file with new results instead, and write nothing.
"""

import argparse
import json
import math
import sys
from importlib.metadata import version
from pathlib import Path

import mpmath as mp
import numpy as np
from arviz_stats import compare
from arviz_stats.utils import ELPDDataLOO
from published_posteriors import write
from xarray import DataArray

FILENAME = "stacking.json"

# The optimizer in ArviZ stops when a step changes the total by less than 1e-6, which leaves an error in the weights.
# This script finds that error from weights calculated at 40 digits, and stops if it is larger. The .NET tests allow
# the same difference from ArviZ.
ARVIZ_TOLERANCE = 1e-5

# Another processor can change the path of the optimizer in ArviZ. The other values differ only by rounding.
CHECK_TOLERANCES = {"arvizWeights": ARVIZ_TOLERANCE}
ROUNDING = 1e-12


def normal(value, center, scale):
    return -0.5 * math.log(2 * math.pi) - math.log(scale) - 0.5 * ((value - center) / scale) ** 2


def observations(count):
    # A formula instead of a random generator. The values spread over about -2 to 2 without a pattern in the order.
    return [2 * math.sin(1 + 7.3 * i * i) for i in range(count)]


# Each model gives a center and a scale for the normal density of each observation.
CASES = {
    "two models that both help": (30, [lambda i: (-0.8, 0.9), lambda i: (0.9, 0.8)]),
    "one model that wins outright": (25, [lambda i: (4, 1), lambda i: (0, 1.4), lambda i: (0, 9)]),
    "five models": (
        60,
        [
            lambda i: (0, 3),
            lambda i: (-1.2, 0.7),
            lambda i: (1.3, 0.6),
            lambda i: (0.1, 0.5),
            lambda i: (math.cos(i), 1.1),
        ],
    ),
    # Each model is hopeless for the other half. The ratio of two densities is as small as 1e-250.
    "models that each fail for some rows": (
        24,
        [lambda i: (0, 1) if i % 3 else (34, 1), lambda i: (34, 1) if i % 3 else (0, 1), lambda i: (0, 30)],
    ),
}


def exact_weights(scores):
    """Solve the stacking problem at 40 digits, and prove that no other weights give a larger total."""
    ratios = [[mp.exp(mp.mpf(value) - max(row)) for value in row] for row in zip(*scores, strict=True)]
    count = len(ratios)
    models = range(len(scores))

    def slopes(weights):
        totals = [mp.fsum(w * r for w, r in zip(weights, row, strict=True)) for row in ratios]
        shares = [[r / total for r in row] for row, total in zip(ratios, totals, strict=True)]
        return totals, [mp.fsum(column) / count for column in zip(*shares, strict=True)]

    # Expectation maximization is slow and safe. It only needs to find which weights are positive.
    weights = [mp.mpf(1) / len(scores)] * len(scores)
    for _ in range(3000):
        weights = [w * slope for w, slope in zip(weights, slopes(weights)[1], strict=True)]
    used = [k for k in models if weights[k] > 1e-6]
    weights = [weights[k] if k in used else mp.mpf(0) for k in models]

    # Newton's method then sets the slope of each positive weight to one. The weights add up to one as a result.
    for _ in range(8):
        totals, slope = slopes(weights)
        curvature = mp.matrix(len(used))
        for a, first in enumerate(used):
            for b, second in enumerate(used):
                curvature[a, b] = (
                    mp.fsum(row[first] * row[second] / t**2 for row, t in zip(ratios, totals, strict=True)) / count
                )
        step = mp.lu_solve(curvature, mp.matrix([slope[k] - 1 for k in used]))
        for a, k in enumerate(used):
            weights[k] += step[a]

    # The function is concave, so these conditions are enough.
    slope = slopes(weights)[1]
    assert all(weights[k] > 0 and abs(slope[k] - 1) < 1e-30 for k in used)
    assert all(slope[k] < 1 for k in models if k not in used)
    assert abs(mp.fsum(weights) - 1) < 1e-30
    return [float(w) for w in weights]


def stacking_case(name, count, models):
    data = observations(count)
    scores = [[normal(y, *model(i)) for i, y in enumerate(data)] for model in models]
    results = {}
    for k, values in enumerate(scores):
        results[f"model {k}"] = ELPDDataLOO(
            elpd=float(np.sum(values)),
            se=float(np.sqrt(count * np.var(values, ddof=1))),
            p=0.0,
            n_samples=1000,
            n_data_points=count,
            scale="log",
            warning=False,
            good_k=0.67,
            elpd_i=DataArray(values),
            pareto_k=DataArray(np.zeros(count)),
        )
    table = compare(results, round_to="none")
    exact = exact_weights(scores)
    arviz = [float(table.loc[label, "weight"]) for label in results]
    error = max(abs(a - b) for a, b in zip(arviz, exact, strict=True))
    if error > ARVIZ_TOLERANCE:
        sys.exit(f"{name}: ArviZ is {error:.1e} from the exact weights.")
    print(f"{name}: ArviZ is {error:.1e} from the exact weights.")
    return {
        "name": name,
        "scores": scores,
        "order": [int(label.split()[1]) for label in table.index],
        "differences": [float(table.loc[label, "elpd_diff"]) for label in results],
        "standardErrors": [float(table.loc[label, "dse"]) for label in results],
        "arvizWeights": arviz,
        "exactWeights": exact,
    }


def flatten(value):
    return [x for item in value for x in flatten(item)] if isinstance(value, list) else [value]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare without writing")
    check = parser.parse_args().check

    mp.mp.dps = 40
    versions = {package: version(package) for package in ("arviz-stats", "numpy", "scipy", "mpmath")}
    cases = [stacking_case(name, *case) for name, case in CASES.items()]
    if check:
        saved = json.loads(Path(__file__).with_name(FILENAME).read_text(encoding="utf-8"))
        if saved["versions"] != versions or saved["arvizTolerance"] != ARVIZ_TOLERANCE:
            sys.exit(f"{FILENAME} has other versions or another tolerance.")
        for old, new in zip(saved["cases"], cases, strict=True):
            for key in old.keys() | new.keys():
                pairs = zip(flatten(old[key]), flatten(new[key]), strict=True)
                limit = CHECK_TOLERANCES.get(key, ROUNDING)
                if not all(a == b or math.isclose(a, b, rel_tol=ROUNDING, abs_tol=limit) for a, b in pairs):
                    sys.exit(f"{FILENAME} differs in {key} of '{new['name']}'.")
        print(f"{FILENAME} matches.")
    else:
        write(FILENAME, cases, versions=versions, arvizTolerance=ARVIZ_TOLERANCE)
