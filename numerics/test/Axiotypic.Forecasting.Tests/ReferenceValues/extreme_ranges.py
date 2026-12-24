"""Regenerate extreme_ranges.json with uv run --locked extreme_ranges.py.

mpmath works out the total of a last season forecast and its range from the exact value of each double. The formulas are
in the README of the library. Numbers are written as text, because JSON has no infinity.
"""

import json
from importlib.metadata import version
from pathlib import Path

import mpmath
import numpy as np
from mpmath import mpf

# Enough to add the largest double to the smallest.
mpmath.mp.dps = 700
LARGEST = 1.7976931348623157e308
SMALLEST = 5e-324


def central_quantile(level, degrees_of_freedom):
    """Distance from zero that holds a Student t value with the given probability."""
    with mpmath.workdps(60):
        level, nu = mpf(level), mpf(degrees_of_freedom)
        peak = mpmath.gamma((nu + 1) / 2) / (mpmath.sqrt(nu * mpmath.pi) * mpmath.gamma(nu / 2))

        def outside(t):
            return mpmath.betainc(nu / 2, mpf(1) / 2, 0, nu / (nu + t * t), regularized=True)

        def inside(t):
            return mpmath.betainc(mpf(1) / 2, nu / 2, 0, t * t / (nu + t * t), regularized=True)

        # Solve for the logarithm of the smaller probability, which is close to a straight line in the logarithm of t.
        small = level < 0.5
        target = mpmath.log(level if small else 1 - level)
        x = mpmath.log(level / (2 * peak)) if small else mpf(0)
        for _ in range(200):
            t = mpmath.exp(x)
            probability = inside(t) if small else outside(t)
            density = 2 * peak * (1 + t * t / nu) ** (-(nu + 1) / 2)
            slope = (1 if small else -1) * density * t / probability
            step = (mpmath.log(probability) - target) / slope
            x -= max(min(step, 3), -3)
            if abs(step) < mpf(10) ** -45:
                return mpmath.exp(x)
        raise ValueError(f"No quantile for level {level} with {degrees_of_freedom} degrees of freedom")


def text(value):
    if value > LARGEST:
        return "Infinity"
    return "-Infinity" if value < -LARGEST else repr(float(value))


def entry(name, history, season, horizon, level):
    y = [mpf(v) for v in history]
    changes = [y[i] - y[i - season] for i in range(season, len(y))]
    variance = mpmath.fsum(c * c for c in changes) / len(changes)
    total, factor = mpf(0), 0
    for part in range(min(season, horizon)):
        n = (horizon - 1 - part) // season + 1
        total += n * y[len(y) - season + part]
        factor += n * (n + 1) * (2 * n + 1) // 6
    reach = central_quantile(level, len(changes)) * mpmath.sqrt(variance * factor)
    return {
        "name": name,
        "history": [repr(float(v)) for v in history],
        "season": season,
        "horizon": horizon,
        "level": repr(level),
        "total": text(total),
        "reach": text(reach),
        "lower": text(total - reach),
        "upper": text(total + reach),
    }


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(332))
    near_one = 1 - 2.0**-53
    cases = [
        entry("small_value_between_two_that_cancel", [1e16, 1, -1e16] * 2, 3, 3, 0.9),
        entry("two_sizes_that_cancel", [1e32, 1e16, 1, -1e32, -1e16] * 2, 5, 5, 0.9),
        entry("small_change_beside_a_large_value", [0, 1e200, 1, 1e200], 2, 1, 0.9),
        entry("large_values_that_fit", [1e308, 7e307], 1, 1, 0.8),
        entry("only_one_end_fits", [7e307, 1e308], 1, 1, 0.9),
        entry("change_too_large", [-1.5e308, 1.5e308], 1, 1, 0.01),
        entry("part_of_the_sum_is_too_large", [1.5e308, 1.5e308, -1.5e308] * 2, 3, 3, 0.9),
        entry("smallest_change", [SMALLEST, 0, 0, 0, 0, 0], 1, 1, 0.9),
        entry("smallest_values", [SMALLEST, -SMALLEST, 3 * SMALLEST, 0, SMALLEST], 1, 12, 0.9),
        entry("tiny_level", [1e20, 0], 1, 1, 1e-20),
        entry("tiniest_level", [1e300, -1e300, 0], 1, 4, SMALLEST),
        entry("level_next_to_one", [3, 4, 4.5], 1, 2, near_one),
        entry("level_next_to_one_with_one_change", [3, 4], 1, 2, near_one),
        entry("level_below_the_switch", [3, 4, 6, 2], 1, 2, 0.99e-10),
        entry("level_above_the_switch", [3, 4, 6, 2], 1, 2, 1.01e-10),
        entry("level_below_one_half", [3, 4, 6, 2], 1, 2, float(np.nextafter(0.5, 0))),
        entry("level_of_one_half", [3, 4, 6, 2], 1, 2, 0.5),
    ]
    levels = [1e-300, 1e-17, 1e-9, 1e-4, 0.1, 0.5, 0.9, 0.999999, 1 - 1e-12]
    for i in range(60):
        season, horizon = int(rng.integers(1, 5)), int(rng.integers(1, 9))
        length = season + int(rng.integers(1, 9))
        spread = [2, 30, 300][i % 3]
        history = rng.normal(size=length) * 10.0 ** rng.uniform(-spread, spread, length)
        cases.append(entry(f"random_{i}", history.tolist(), season, horizon, levels[i % len(levels)]))
    # A total outside the range of a double is an error in the library, and not a value to compare.
    cases = [case for case in cases if "Infinity" not in case["total"]]
    data = {"versions": {package: version(package) for package in ("mpmath", "numpy")}, "cases": cases}
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
