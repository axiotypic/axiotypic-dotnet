"""Print the reference values for the YearlySurplus sample with uv run --locked yearly_surplus.py.

NumPy forecasts the income of the next year as one regression, with no filter. SciPy integrates the normal distribution
of the income over both costs, with no simulation. The history and the costs repeat those in YearlySurplus.cs.
"""

import numpy as np
from scipy import optimize, stats

HISTORY = [
    *(361.0, 365, 405, 391, 415, 386, 341, 349, 427, 434, 451, 486),
    *(367, 388, 433, 419, 446, 417, 377, 383, 451, 453, 488, 521),
    *(404, 414, 454, 446, 455, 426, 392, 376, 455, 449, 483, 518),
    *(387, 406, 453, 434, 463, 436, 394, 392, 480, 481, 497, 513),
]
LEVEL_VARIANCE = 16
MEASUREMENT_VARIANCE = 36
HORIZON = 12


def income():
    """Return the mean and standard deviation of the total of the next 12 months."""
    known, rows = len(HISTORY), len(HISTORY) + HORIZON
    month = np.arange(rows)
    # A starting level, a fixed slope and 11 seasonal effects. The effect of December is minus the sum of the others.
    season = np.vstack([np.eye(11), -np.ones(11)])[month % 12]
    design = np.column_stack([np.ones(rows), month, season])
    # Two months share every change of the level up to the earlier one.
    covariance = LEVEL_VARIANCE * np.minimum.outer(month, month) + MEASUREMENT_VARIANCE * np.eye(rows)
    x, ahead = design[:known], design[known:]
    v, cross = covariance[:known, :known], covariance[known:, :known]
    spread = np.linalg.inv(x.T @ np.linalg.solve(v, x))
    coefficients = spread @ x.T @ np.linalg.solve(v, HISTORY)
    mean = ahead @ coefficients + cross @ np.linalg.solve(v, HISTORY - x @ coefficients)
    error = ahead - cross @ np.linalg.solve(v, x)
    joint = covariance[known:, known:] - cross @ np.linalg.solve(v, cross.T) + error @ spread @ error.T
    return mean.sum(), np.sqrt(joint.sum())


def surplus(mean, deviation, high=5400, factor=1):
    """Return the mean, the ends of the 90% range and the percentage below zero."""
    running = stats.triang((5000 - 4800) / (high - 4800), 4800, high - 4800)
    sigma = np.log(400 / 100) / (2 * stats.norm.ppf(0.95))
    repairs = stats.lognorm(sigma, scale=factor * np.sqrt(100 * 400))
    # Gauss-Legendre points on the probabilities of both costs.
    points, weights = np.polynomial.legendre.leggauss(400)
    points, weights = (points + 1) / 2, weights / 2
    costs = np.add.outer(running.ppf(points), repairs.ppf(points))

    def below(value):
        return weights @ stats.norm.cdf(value + costs, mean, deviation) @ weights

    ends = [optimize.brentq(lambda value, p=p: below(value) - p, -5000, 5000) for p in (0.05, 0.95)]
    return mean - running.mean() - repairs.mean(), *ends, 100 * below(0)


def main():
    mean, deviation = income()
    print(f"Income {mean:.4f} {deviation:.4f}")
    cases = {
        "As planned": surplus(mean, deviation),
        "Income 5% lower": surplus(0.95 * mean, 0.95 * deviation),
        "Running costs up to 5800": surplus(mean, deviation, high=5800),
        "Repairs twice as high": surplus(mean, deviation, factor=2),
    }
    for name, values in cases.items():
        print(name, *(f"{value:.2f}" for value in values))


if __name__ == "__main__":
    main()
