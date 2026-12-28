"""Regenerate precision.json with uv run --locked --group arviz precision.py."""

from importlib.metadata import version

import numpy as np
from arviz_stats.base import array_stats
from published_posteriors import write


def measure(draws, method, estimate, prob=None):
    options = {"method": method}
    if prob is not None:
        options["prob"] = prob
    return [
        float(estimate),
        float(array_stats.ess(draws, **options)),
        float(array_stats.mcse(draws, **options)),
    ]


def reference(values):
    # Store the input integers so .NET does not depend on the generator or its version.
    chains = np.rint(10000 * values).astype(np.int64)
    x = chains / 10000
    above = (x > 0.5).astype(float)
    return {
        "chains": chains.tolist(),
        "aboveHalf": measure(above, "mean", above.mean()),
        "lower": measure(x, "quantile", np.quantile(x, 0.1), 0.1),
        "median": measure(x, "median", np.median(x)),
        "upper": measure(x, "quantile", np.quantile(x, 0.9), 0.9),
        "sd": measure(x, "sd", np.std(x, ddof=1)),
    }


if __name__ == "__main__":
    rng = np.random.default_rng(720)
    independent = rng.normal(size=(4, 128))
    correlated = rng.normal(size=(4, 129))
    for i in range(1, correlated.shape[1]):
        correlated[:, i] += 0.65 * correlated[:, i - 1]
    # Exactly five draws in each nominal tail. The permutation gives both indicators ESS above 50.
    boundary = (7 * np.arange(50) % 50).reshape(2, 25) / 50
    # Six hits per chain followed by nine misses. Positive lag pairs reach the end of the seven-draw halves.
    odd = (37 * np.arange(180) % 181).reshape(12, 15) / 400
    odd[:, :6] += 0.55
    write("precision.json", [reference(x) for x in (independent, correlated, boundary, odd)],
          arvizStats=version("arviz-stats"), numpy=version("numpy"), scipy=version("scipy"))
