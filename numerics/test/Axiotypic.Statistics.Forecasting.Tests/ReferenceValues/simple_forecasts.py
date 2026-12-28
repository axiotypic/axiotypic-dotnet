"""Regenerate simple_forecasts.json with uv run --locked simple_forecasts.py.

statsmodels fits each series as a random walk, or as one random walk for each part of the season, with a Kalman filter
that skips missing values. StatsForecast, a port of R's forecast package, checks the series with no missing values.
Neither gives the error of a total, so NumPy lists the steps in the error of each period and adds them up.
The script stops if two results disagree. Null stands for a missing value.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats
from statsforecast.models import Naive, SeasonalNaive
from statsmodels.tsa.statespace.sarimax import SARIMAX

LEVEL = 0.9


def check(name, actual, expected, tolerance):
    """Raise unless two results agree. Python can skip an assert statement, but not this."""
    actual, expected = np.asarray(actual, dtype=float), np.asarray(expected, dtype=float)
    if actual.shape != expected.shape or not np.all(np.abs(actual - expected) <= tolerance * np.abs(expected)):
        raise ValueError(f"{name}: {actual} is not {expected}")


def errors_by_step(y, season, horizon):
    """Count how often each seasonal step after the last known value enters the error of each future period."""
    steps = {}
    rows = []
    for target in range(len(y), len(y) + horizon):
        source = target - season
        row = {}
        while source >= len(y) or np.isnan(y[source]):
            row[steps.setdefault(source + season, len(steps))] = 1.0
            source -= season
        row[steps.setdefault(source + season, len(steps))] = 1.0
        rows.append(row)
    matrix = np.zeros((horizon, len(steps)))
    for i, row in enumerate(rows):
        for step, weight in row.items():
            matrix[i, step] = weight
    return matrix


def entry(name, y, season, horizon):
    y = np.asarray(y, dtype=float)
    order = {"order": (0, 1, 0)} if season == 1 else {"order": (0, 0, 0), "seasonal_order": (0, 1, 0, season)}
    model = SARIMAX(y, **order, use_exact_diffuse=True)

    # The filter with a step variance of one gives each one-step error and its variance, which is the number of steps
    # since the last known value. The mean of their ratio estimates the variance.
    unit = model.filter([1.0])
    error, variance = unit.filter_results.forecasts_error[0], unit.filter_results.forecasts_error_cov[0, 0]
    diffuse = unit.filter_results.forecasts_error_diffuse_cov
    known = ~np.isnan(y) & (np.abs(diffuse[0, 0]) < 1e-8)
    step_variance = float(np.mean(error[known] ** 2 / variance[known]))
    degrees_of_freedom = int(known.sum())

    forecast = model.filter([step_variance]).get_forecast(horizon)
    point, standard_error = forecast.predicted_mean, forecast.se_mean
    steps = errors_by_step(y, season, horizon)
    check(f"{name}: standard errors", np.sqrt(step_variance * np.sum(steps**2, axis=1)), standard_error, 1e-9)
    total_error = float(np.sqrt(step_variance * np.sum(np.sum(steps, axis=0) ** 2)))

    if not np.isnan(y).any():
        simple = Naive() if season == 1 else SeasonalNaive(season)
        other = simple.forecast(y, horizon, level=[100 * LEVEL])
        upper = next(value for key, value in other.items() if key.startswith("hi-"))
        check(f"{name}: points", other["mean"], point, 1e-9)
        check(f"{name}: ranges", (upper - other["mean"]) / stats.norm.ppf(0.5 + LEVEL / 2), standard_error, 1e-9)

    def interval(center, error):
        reach = stats.t.ppf(0.5 + LEVEL / 2, degrees_of_freedom) * error
        return [float(center - reach), float(center + reach)]

    return {
        "name": name,
        "season": season,
        "history": [None if np.isnan(v) else float(v) for v in y],
        "degreesOfFreedom": degrees_of_freedom,
        "points": [float(v) for v in point],
        "standardErrors": [float(v) for v in standard_error],
        "intervals": [interval(p, e) for p, e in zip(point, standard_error, strict=True)],
        "total": float(np.sum(point)),
        "totalStandardError": total_error,
        "totalInterval": interval(np.sum(point), total_error),
    }


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(234))
    walk = 100 + np.cumsum(rng.normal(0, 3, 48))
    walk_gaps = walk.copy()
    walk_gaps[[0, 7, 8, 9, 30, 46, 47]] = np.nan
    months = np.arange(60)
    income = 1000 + 4 * months + 200 * np.sin(np.pi * months / 6) + rng.normal(0, 30, 60)
    income_gaps = income.copy()
    income_gaps[[3, 15, 20, 47, 50, 59]] = np.nan
    quarters = 50 + np.tile([5.0, -3, 8, -10], 6) + np.cumsum(rng.normal(0, 1, 24))
    data = {
        "versions": {package: version(package) for package in ("numpy", "scipy", "statsforecast", "statsmodels")},
        "level": LEVEL,
        "cases": [
            entry("last_value", walk, 1, 12),
            entry("last_value_short", walk[:5], 1, 6),
            entry("last_value_missing", walk_gaps, 1, 12),
            entry("last_season_months", income, 12, 30),
            entry("last_season_part_of_a_year", income, 12, 5),
            entry("last_season_missing", income_gaps, 12, 30),
            entry("last_season_quarters", quarters, 4, 10),
        ],
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
