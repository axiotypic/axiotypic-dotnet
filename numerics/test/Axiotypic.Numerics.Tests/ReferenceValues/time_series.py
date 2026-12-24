"""Regenerate time_series.json with uv run --locked time_series.py.

pandas gives the lags, changes and rolling statistics. NumPy checks each rolling window on its own, because pandas
updates a running sum. Null stands for a missing value.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
import pandas as pd


def column(values):
    return [None if np.isnan(v) else float(v) for v in values]


def rolling(x, y, window):
    variance = x.rolling(window).var()
    correlation = x.rolling(window).corr(y)
    largest = variance.fillna(0).max()
    for end in range(window, len(x) + 1):
        a, b = x.iloc[end - window : end].to_numpy(), y.iloc[end - window : end].to_numpy()
        # A running sum keeps the rounding of earlier windows, so its error depends on the largest one.
        np.testing.assert_allclose(variance.iloc[end - 1], np.var(a, ddof=1), rtol=0, atol=1e-13 * largest)
        np.testing.assert_allclose(correlation.iloc[end - 1], np.corrcoef(a, b)[0, 1], rtol=0, atol=1e-12)
    return {"window": window, "variance": column(variance), "correlation": column(correlation)}


def entry(name, x, y):
    x, y = pd.Series(x, dtype=float), pd.Series(y, dtype=float)
    return {
        "name": name,
        "x": column(x),
        "y": column(y),
        "changes": [
            {
                "rows": rows,
                "lag": column(x.shift(rows)),
                "difference": column(x.diff(rows)),
                "relativeChange": column(x.pct_change(rows)),
            }
            for rows in (1, 3, 12, len(x), len(x) + 5)
        ],
        "rolling": [rolling(x, y, window) for window in (2, 3, 12, len(x), len(x) + 5)],
    }


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(233))
    months = np.arange(60)
    income = 1000 + 5 * months + 200 * np.sin(np.pi * months / 6) + rng.normal(0, 30, 60)
    costs = 0.6 * income + rng.normal(0, 40, 60)
    gaps = income.copy()
    gaps[[5, 6, 30]] = np.nan
    signs = rng.normal(0, 1, 40)
    data = {
        "versions": {package: version(package) for package in ("numpy", "pandas")},
        "series": [
            entry("income_and_costs", income, costs),
            entry("missing_months", gaps, costs),
            entry("both_signs", signs, rng.normal(0, 1, 40) - signs),
        ],
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
