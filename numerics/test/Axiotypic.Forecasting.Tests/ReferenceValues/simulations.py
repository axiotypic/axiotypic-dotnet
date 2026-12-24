"""Regenerate simulations.json with uv run --locked simulations.py.

The first part gives the errors to expect in the random walk trial of docs/forecasting-plan.md. Every error there is a
weighted sum of normal steps, so its variance is exact, and so is the standard error of a mean square. Only the choice
of the shuffled folds is random. The second part counts how often a 90% range holds the outcome when its assumption is
false. It forecasts and draws with NumPy alone.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats

MONTHS, HORIZON = 60, 12
TRIAL_SERIES = 2_000
SERIES, BATCHES = 400_000, 8
LEVEL = 0.9


def root_mean_square(covariances):
    """Expected root mean squared error over the trial, and its standard error."""
    size = covariances[0].shape[0]
    mean = np.mean([np.trace(c) / size for c in covariances])
    deviation = np.sqrt(np.mean([2 * np.trace(c @ c) / size**2 for c in covariances]))
    root = np.sqrt(mean)
    return {"error": float(root), "standardError": float(deviation / np.sqrt(TRIAL_SERIES) / (2 * root))}


def trial(rng):
    month = np.arange(1.0, MONTHS + HORIZON + 1)
    walk = np.minimum.outer(month, month)
    design = np.column_stack([np.ones_like(month), month])
    past, future = design[:MONTHS], design[MONTHS:]

    line = np.hstack([-future @ np.linalg.pinv(past), np.eye(HORIZON)])
    last_value = np.hstack([np.zeros((HORIZON, MONTHS)), np.eye(HORIZON)])
    last_value[:, MONTHS - 1] = -1

    shuffled = []
    for _ in range(400):
        fold = rng.permutation(MONTHS) % 5
        weights = np.eye(MONTHS)
        for held_out in range(5):
            test, training = fold == held_out, fold != held_out
            weights[np.ix_(test, training)] = -past[test] @ np.linalg.pinv(past[training])
        shuffled.append(weights @ walk[:MONTHS, :MONTHS] @ weights.T)

    return {
        "shuffledFiveFold": root_mean_square(shuffled),
        "straightLine": root_mean_square([line @ walk @ line.T]),
        "lastValue": root_mean_square([last_value @ walk @ last_value.T]),
    }


def shares(rng, season, create):
    held = np.zeros(3)
    for _ in range(BATCHES):
        y = create(rng.standard_normal((SERIES // BATCHES, MONTHS + HORIZON)))
        changes = y[:, season:MONTHS] - y[:, : MONTHS - season]
        reach = stats.t.ppf(0.5 + LEVEL / 2, changes.shape[1]) * np.sqrt(np.mean(changes**2, axis=1))
        past, future = y[:, :MONTHS], y[:, MONTHS:]
        if season == 1:
            errors, last, total = future - past[:, -1:], HORIZON, sum(n**2 for n in range(1, HORIZON + 1))
        else:
            # One season ahead, each month is one change away.
            errors, last, total = future - past[:, -HORIZON:], 1, HORIZON
        held += [
            np.mean(np.abs(errors[:, 0]) <= reach),
            np.mean(np.abs(errors[:, -1]) <= reach * np.sqrt(last)),
            np.mean(np.abs(errors.sum(axis=1)) <= reach * np.sqrt(total)),
        ]
    return dict(zip(("first", "last", "total"), (held / BATCHES).tolist(), strict=True))


def correlated_walk(draws):
    steps = draws.copy()
    steps[:, 0] /= np.sqrt(0.75)
    for i in range(1, steps.shape[1]):
        steps[:, i] += 0.5 * steps[:, i - 1]
    return np.cumsum(steps, axis=1)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(234))
    data = {
        "versions": {package: version(package) for package in ("numpy", "scipy")},
        "trial": trial(rng),
        "series": SERIES,
        "shares": [
            {"name": "fixed_level", "season": 1, **shares(rng, 1, lambda draws: draws)},
            {"name": "trend", "season": 1, **shares(rng, 1, lambda draws: np.cumsum(draws + 0.5, axis=1))},
            {"name": "correlated_steps", "season": 1, **shares(rng, 1, correlated_walk)},
            {"name": "moving_level", "season": 12, **shares(rng, 12, lambda draws: np.cumsum(draws, axis=1))},
        ],
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
