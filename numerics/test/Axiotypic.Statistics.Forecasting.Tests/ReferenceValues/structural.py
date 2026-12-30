"""Regenerate structural.json with uv run --locked structural.py.

statsmodels filters simulated series that have a level, a trend or a damped trend, and a season, with an exact diffuse
start. mpmath solves each series again as one regression with 60 digits and no filter. The script stops if the two
disagree. Null stands for a missing value.
"""

import json
from importlib.metadata import version
from pathlib import Path

import mpmath as mp
import numpy as np
from statsmodels.tsa.statespace.mlemodel import MLEModel

HORIZON = 12
TOLERANCE = 1e-9


def check(name, actual, expected):
    """Raise unless two results agree. Python can skip an assert statement, but not this."""
    actual, expected = np.asarray(actual, dtype=float), np.asarray(expected, dtype=float)
    limit = TOLERANCE * np.maximum(1, np.abs(expected))
    if actual.shape != expected.shape or not np.all(np.abs(actual - expected) <= limit):
        raise ValueError(f"{name}: {actual} is not {expected}")


def system(damping, season, variances):
    """Order the state as the level, the slope if there is one, and the latest season - 1 seasonal effects."""
    level, slope, seasonal, _ = variances
    trend = damping is not None
    first = 2 if trend else 1
    n = first + season - 1
    transition, change, design = np.zeros((n, n)), np.zeros((n, n)), np.zeros(n)
    transition[0, 0] = design[0] = 1
    change[0, 0] = level
    if trend:
        transition[0, 1] = 1
        transition[1, 1] = damping
        change[1, 1] = slope
    if season > 1:
        transition[first, first:] = -1
        transition[np.arange(first + 1, n), np.arange(first, n - 1)] = 1
        change[first, first] = seasonal
        design[first] = 1
    return transition, change, design


def simulate(rng, damping, season, variances, start, missing, length):
    transition, change, design = system(damping, season, variances)
    state = np.array(start, dtype=float)
    y = np.empty(length)
    for row in range(length):
        y[row] = design @ state + rng.normal(0, np.sqrt(variances[3]))
        state = transition @ state + rng.normal(size=len(state)) * np.sqrt(np.diag(change))
    y[missing] = np.nan
    return np.round(y, 3)


def filtered(y, damping, season, variances):
    transition, change, design = system(damping, season, variances)
    n = len(design)
    model = MLEModel(y, k_states=n, k_posdef=n)
    model["design"] = design[None, :]
    model["transition"] = transition
    model["selection"] = np.eye(n)
    model["state_cov"] = change
    model["obs_cov"] = [[variances[3]]]
    model.ssm.initialize_diffuse()
    result = model.ssm.filter()
    # The row whose reading ends the diffuse phase. The filter counts the rows that start with a diffuse part.
    return result, result.nobs_diffuse - 1


def regression(y, damping, season, variances):
    """Treat the starting state as unknown coefficients and every change and error as part of one covariance."""
    transition, change, design = system(damping, season, variances)
    n, rows = len(design), len(y) + HORIZON
    transition, design = mp.matrix(transition.tolist()), mp.matrix(design.tolist()).T
    powers = [design]
    for _ in range(rows):
        powers.append(powers[-1] * transition)
    loading = mp.matrix(rows, n)
    for i in range(rows):
        for j in range(n):
            loading[i, j] = powers[i][0, j]
    covariance = mp.matrix(rows, rows)
    for i in range(rows):
        for j in range(i + 1):
            shared = mp.fsum(
                powers[i - k][0, e] * mp.mpf(change[e, e]) * powers[j - k][0, e]
                for k in range(1, j + 1)
                for e in range(n)
                if change[e, e]
            )
            covariance[i, j] = covariance[j, i] = shared + (mp.mpf(variances[3]) if i == j else 0)
    known = [i for i in range(len(y)) if not np.isnan(y[i])]
    future = list(range(len(y), rows))

    def pick(matrix, left, right):
        return mp.matrix([[matrix[i, j] for j in right] for i in left])

    everything = list(range(n))
    v, x = pick(covariance, known, known), pick(loading, known, everything)
    cross, ahead = pick(covariance, future, known), pick(loading, future, everything)
    readings = mp.matrix([mp.mpf(float(y[i])) for i in known])
    inverse = v**-1
    information = x.T * inverse * x
    spread = information**-1
    coefficients = spread * (x.T * (inverse * readings))
    residual = readings - x * coefficients
    quadratic = (residual.T * inverse * residual)[0]
    likelihood = -(len(known) * mp.log(2 * mp.pi) + mp.log(mp.det(v)) + mp.log(mp.det(information)) + quadratic) / 2
    mean = ahead * coefficients + cross * (inverse * residual)
    error = ahead - cross * inverse * x
    joint = pick(covariance, future, future) - cross * inverse * cross.T + error * spread * error.T
    return (
        float(likelihood),
        [float(v) for v in mean],
        [float(joint[i, i]) for i in range(HORIZON)],
        float(mp.fsum(mean)),
        float(mp.fsum(joint)),
    )


def entry(name, y, damping, season, variances):
    result, last_diffuse = filtered(y, damping, season, variances)
    likelihood, points, spread, total, total_spread = regression(y, damping, season, variances)
    forecast = result.predict(start=len(y), end=len(y) + HORIZON)
    check(f"{name}: likelihood", result.llf_obs.sum(), likelihood)
    check(f"{name}: points", forecast.forecasts[0], points)
    check(f"{name}: variances", forecast.forecasts_error_cov[0, 0], spread)
    transition, change, _ = system(damping, season, variances)
    # Rounding leaves the two triangles slightly different, and .NET refuses such a covariance.
    covariance = result.filtered_state_cov[:, :, last_diffuse]
    covariance = np.tril(covariance) + np.tril(covariance, -1).T
    return {
        "name": name,
        "season": season,
        "damping": damping,
        "variances": dict(zip(("level", "slope", "season", "measurement"), variances, strict=True)),
        "history": [None if np.isnan(v) else float(v) for v in y],
        "transition": transition.tolist(),
        "changeVariances": np.diag(change).tolist(),
        "logLikelihood": likelihood,
        "lastDiffuseRow": last_diffuse,
        "diffuseLogLikelihood": float(result.llf_obs[: last_diffuse + 1].sum()),
        "diffuseMean": result.filtered_state[:, last_diffuse].tolist(),
        "diffuseCovariance": covariance.tolist(),
        "points": points,
        "pointVariances": spread,
        "total": total,
        "totalVariance": total_spread,
    }


def main():
    mp.mp.dps = 60
    rng = np.random.Generator(np.random.PCG64DXSM(235))
    months = [-6.0, -9, 4, 3, 8, 1, -7, -8, 5, 4, 2]
    gaps = [0, 1, 9, 20, 21, 22, 40, 58, 59]
    settings = [
        # Name, damping or None for no trend, season, variances, starting state, missing rows and length.
        ("trend", 1.0, 1, (0.4, 0.05, 0.0, 1.5), [20, 0.5], [0, 1, 6, 7, 8, 23], 24),
        ("damped_trend", 0.85, 1, (0.4, 0.05, 0.0, 1.5), [20, 0.5], [6, 7, 8, 23], 24),
        ("season_quarters", None, 4, (0.3, 0.0, 0.1, 0.8), [50, 5, -3, 8], [0, 3, 11, 12], 28),
        ("trend_season_months", 1.0, 12, (0.6, 0.02, 0.1, 2.0), [100, 0.8, *months], gaps, 60),
        ("damped_season_months", 0.9, 12, (0.6, 0.02, 0.1, 2.0), [100, 0.8, *months], gaps, 60),
        ("fixed_season_months", 1.0, 12, (0.6, 0.02, 0.0, 2.0), [100, 0.8, *months], gaps, 60),
        ("small_season", 1.0, 3, (0.5, 0.1, 0.2, 1.0), [4, 0.5, 1, -2], [0, 2, 6], 10),
    ]
    data = {
        "versions": {package: version(package) for package in ("mpmath", "numpy", "statsmodels")},
        "cases": [
            entry(name, simulate(rng, damping, season, variances, start, missing, length), damping, season, variances)
            for name, damping, season, variances, start, missing, length in settings
        ],
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
