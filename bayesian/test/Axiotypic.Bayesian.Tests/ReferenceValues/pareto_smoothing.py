"""Write pareto_smoothing.json from ArviZ Stats with uv run --locked --group arviz pareto_smoothing.py.

With --check, compare the file with new results instead, and write nothing.
"""

import argparse
import json
import math
import sys
from importlib.metadata import version
from pathlib import Path

import numpy as np
from arviz_stats.base import array_stats
from published_posteriors import write

FILENAME = "pareto_smoothing.json"

# The .NET tests find a case by these values, so they must match exactly.
KEYS = {"draws", "power", "relativeEfficiency"}

# NumPy picks its code to suit the processor, which changes the last one or two digits. This limit allows for that.
# Every tolerance in the .NET tests is more than ten times larger.
ROUNDING = 1e-13

# The number of draws, the power, the relative efficiency, and whether to record the weights. ArviZ Stats rounds
# the smaller of 3√(draws / efficiency) and a fifth of the draws down, as in Vehtari et al. (2024), Appendix H.
CASES = [
    (400, 0.33, 1, False),
    # The shape is above 0.7, the limit for a reliable estimate.
    (900, 0.82, 1, False),
    # A fifth of the draws. The efficiency would otherwise give 100.
    (400, 0.33, 0.36, False),
    # Fractions: 64.8, 42.6 and 121.7 draws.
    (467, 0.58, 1, False),
    (213, 0.41, 0.3, False),
    (1037, 0.45, 0.63, False),
    # The ratios have an upper limit, so the shape is negative.
    (400, -0.24, 1, False),
    # A fifth of the draws, which is exactly 25.
    (125, 0.82, 1, True),
]


def smoothing_case(draws, power, efficiency, keep_weights):
    # Another math library can round a logarithm differently, so the tests read these values and do not calculate them.
    log_likelihood = np.array([power * math.log((i + 0.5) / draws) for i in range(draws)])
    # ArviZ Stats negates the log likelihoods to get the log importance ratios.
    log_weights, shape = array_stats.psislw(log_likelihood, r_eff=efficiency)
    result = {
        "draws": draws,
        "power": power,
        "relativeEfficiency": efficiency,
        "logLikelihood": log_likelihood.tolist(),
        "paretoK": float(shape),
        "elpd": float(np.logaddexp.reduce(log_weights + log_likelihood)),
    }
    if keep_weights:
        weights = np.exp(log_weights)
        result["effectiveSampleSize"] = float(1 / np.sum(weights**2))
        result["weights"] = weights.tolist()
        # Predictions repeat 0 through 6. The continuous predictive CDF at 2 includes all ties at 2.
        result["looPit"] = math.fsum(weight for i, weight in enumerate(weights) if i % 7 <= 2)
    return result


def differences(saved, computed, path="", exact=False):
    """Describe each difference in structure or type, and each calculated value that differs by more than rounding."""
    if isinstance(saved, dict) and isinstance(computed, dict):
        for key in sorted(saved.keys() | computed.keys()):
            place = f"{path}.{key}".removeprefix(".")
            if key not in computed:
                yield f"{place}: only the file has this"
            elif key not in saved:
                yield f"{place}: the file does not have this"
            else:
                yield from differences(saved[key], computed[key], place, key in KEYS)
    elif isinstance(saved, list) and isinstance(computed, list):
        if len(saved) != len(computed):
            yield f"{path}: the file has {len(saved)} items, this run gives {len(computed)}"
        else:
            for i, (old, new) in enumerate(zip(saved, computed, strict=True)):
                yield from differences(old, new, f"{path}[{i}]")
    elif type(saved) is float and type(computed) is float and not exact:
        # An infinity or a NaN in the file is a difference, because the script never writes one.
        if not math.isclose(computed, saved, rel_tol=ROUNDING):
            size = abs(computed - saved) / abs(saved) if saved else math.inf
            yield f"{path}: the file has {saved!r}, this run gives {computed!r}, relative difference {size:.1e}"
    elif type(saved) is not type(computed) or saved != computed:
        yield f"{path}: the file has {saved!r}, this run gives {computed!r}"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare without writing")
    check = parser.parse_args().check

    versions = {package: version(package) for package in ("arviz-stats", "numpy", "scipy")}
    versions["python"] = f"{sys.version_info.major}.{sys.version_info.minor}"
    cases = [smoothing_case(*case) for case in CASES]
    if check:
        text = Path(__file__).with_name(FILENAME).read_text(encoding="utf-8")
        found = list(differences(json.loads(text), {"versions": versions, "cases": cases}))
        if found:
            sys.exit("\n".join([f"{FILENAME} differs in {len(found)} places.", *found]))
        print(f"{FILENAME} matches.")
    else:
        write(FILENAME, cases, versions=versions)
