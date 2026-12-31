"""Regenerate structural_settings.json with uv run --locked structural_settings.py. It takes several minutes.

Each series has unknown variances. The script searches for the most likely setting and averages the forecasts over the
whole range of settings. It works on the readings themselves, with NumPy, evenly spread settings and no pilot, so it
shares no step with the library but the model. It runs twice with different settings and stops if the two disagree.
"""

import json
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize, special, stats

YEAR = 12
SETTINGS = 2**16
LARGEST_SLOPE, LARGEST_SEASON, DAMPING = 0.2, 0.5, (0.80, 0.98)


class Series:
    def __init__(self, history, trend, season):
        y = np.array([np.nan if v is None else v for v in history], dtype=float)
        y = y[np.flatnonzero(~np.isnan(y))[0] :]
        self.known = np.flatnonzero(~np.isnan(y))
        self.origin = y[self.known].mean()
        self.y = y[self.known] - self.origin
        self.trend, self.season = trend, season
        self.size = len(y) + YEAR
        self.future = np.arange(len(y), self.size)
        self.dimensions = 1 + (trend != "none") + (season > 1) + (trend == "damped")
        rows = np.arange(self.size)
        self.lag = np.subtract.outer(rows, rows)
        self.level = np.where(self.lag >= 0, 1.0, 0.0)[:, 1:]
        up = (self.lag >= 0) & (self.lag % season == 0)
        down = (self.lag >= 1) & ((self.lag - 1) % season == 0)
        self.seasonal = (up * 1.0 - down * 1.0)[:, 1:]
        self.effects = [
            ((rows + j) % season == 0) * 1.0 - ((rows + season - 1) % season == 0) * 1.0 for j in range(season - 1)
        ]
        self.degrees = len(self.known) - 1 - (trend != "none") - (season - 1)
        self.level_covariance = self.level @ self.level.T
        self.season_covariance = self.seasonal @ self.seasonal.T

    def setting(self, point):
        point = list(point)
        gain = point.pop(0)
        slope = LARGEST_SLOPE * point.pop(0) if self.trend != "none" else 0.0
        seasonal = LARGEST_SEASON * point.pop(0) if self.season > 1 else 0.0
        damping = DAMPING[0] + (DAMPING[1] - DAMPING[0]) * point.pop(0) if self.trend == "damped" else 1.0
        return gain, slope, seasonal, damping

    def evaluate(self, point):
        """Give the log likelihood at the best scale, and the center and scale of both forecasts."""
        gain, slope, seasonal, damping = self.setting(point)
        rows = np.arange(self.size)
        design = [np.ones(self.size)]
        covariance = gain**2 * self.level_covariance + seasonal**2 * self.season_covariance
        if self.trend != "none":
            total = np.concatenate([[0.0], np.cumsum(damping**rows)])
            response = np.where(self.lag > 0, total[np.maximum(self.lag, 0)], 0.0)[:, 1:]
            covariance = covariance + slope**2 * response @ response.T
            design.append(total[:-1])
        design = np.array(design + (self.effects if self.season > 1 else [])).T
        # Without measurement errors the first reading has no variance. A tiny one stands in for zero.
        covariance[np.diag_indices(self.size)] += max(1 - gain, 1e-12)
        k, f = self.known, self.future
        factor = np.linalg.cholesky(covariance[np.ix_(k, k)])
        whitened = np.linalg.solve(factor, np.column_stack([design[k], self.y, covariance[np.ix_(k, f)]]))
        p = design.shape[1]
        x, y, cross = whitened[:, :p], whitened[:, p], whitened[:, p + 1 :]
        q, r = np.linalg.qr(x)
        start = np.linalg.solve(r, q.T @ y)
        residual = y - x @ start
        squares = residual @ residual
        determinant = 2 * np.log(np.diag(factor)).sum() + 2 * np.log(np.abs(np.diag(r))).sum()
        m = self.degrees
        likelihood = -(len(k) * np.log(2 * np.pi) + determinant + m * np.log(squares / m) + m) / 2
        mean = design[f] @ start + cross.T @ residual
        loading = np.linalg.solve(r.T, (design[f] - cross.T @ x).T)
        joint = covariance[np.ix_(f, f)] - cross.T @ cross + loading.T @ loading
        scale = np.sqrt(squares / m * np.array([joint[0, 0], joint.sum()]))
        return likelihood, np.array([mean[0], mean.sum()]), scale

    def search(self):
        """Search from many places. A second method then finishes what the gradient leaves."""
        best = None
        for start in stats.qmc.Sobol(self.dimensions, seed=1).random(64):
            found = optimize.minimize(
                lambda u: -self.evaluate(u)[0], start, method="L-BFGS-B", bounds=[(0, 1)] * self.dimensions
            )
            if best is None or found.fun < best.fun:
                best = found
        polished = optimize.minimize(
            lambda u: -self.evaluate(np.clip(u, 0, 1))[0],
            best.x,
            method="Nelder-Mead",
            options={"fatol": 1e-11, "xatol": 1e-9},
        )
        point = np.clip(polished.x, 0, 1) if polished.fun < best.fun else best.x
        return self.setting(point), self.evaluate(point)[0]

    def average(self, seed):
        points = stats.qmc.Sobol(self.dimensions, seed=seed).random(SETTINGS)
        results = [self.evaluate(point) for point in points]
        weights = np.array([r[0] for r in results])
        weights = np.exp(weights - weights.max())
        weights /= weights.sum()
        center, scale = np.array([r[1] for r in results]), np.array([r[2] for r in results])
        settings = np.array([self.setting(point) for point in points])
        ranges = []
        for column, months in ((0, 1), (1, YEAR)):
            c, s = center[:, column], scale[:, column]
            ends = [
                optimize.brentq(
                    lambda v, c=c, s=s, q=q: weights @ special.stdtr(self.degrees, (v - c) / s) - q,
                    (c - 9 * s).min(),
                    (c + 9 * s).max(),
                )
                for q in (0.05, 0.95)
            ]
            ranges.append([float(v + months * self.origin) for v in (weights @ c, *ends)])
        near = [
            float(weights @ (settings[:, 1] > 0.9 * LARGEST_SLOPE)),
            float(weights @ (settings[:, 2] > 0.9 * LARGEST_SEASON)),
        ]
        return ranges, [float(v) for v in weights @ settings], near


def entry(case):
    name, history, trend, season = case
    series = Series(history, trend, season)
    setting, likelihood = series.search()
    ranges, mean, near = series.average(1)
    other, _, _ = series.average(2)
    for a, b in zip(ranges, other, strict=True):
        if np.abs(np.subtract(a, b)).max() > 0.001 * (a[2] - a[1]):
            raise ValueError(f"{name}: {a} is not {b}")
    return {
        "name": name,
        "trend": trend,
        "season": season,
        "history": history,
        "bestLogLikelihood": float(likelihood),
        "bestSetting": [float(v) for v in setting],
        "month": ranges[0],
        "year": ranges[1],
        "meanSetting": mean,
        "nearLimit": near,
    }


def simulate(rng, length, level, slope, seasonal, damping):
    """Give a monthly series with measurement errors of about 0.8 and starting values of its own."""
    state, growth, effects, y = 200.0, 1.0, list(rng.normal(0, 6, 11)), []
    for _ in range(length):
        y.append(round(state + effects[0] + rng.normal(0, 0.8), 3))
        state, growth = state + growth + rng.normal(0, level), damping * growth + rng.normal(0, slope)
        effects = [-sum(effects) + rng.normal(0, seasonal), *effects[:-1]]
    return y


def main():
    saved = json.loads(Path(__file__).with_name("structural.json").read_text(encoding="utf-8"))["cases"]
    cases = [
        (c["name"], c["history"], {None: "none", 1.0: "linear"}.get(c["damping"], "damped"), c["season"])
        for c in saved
        if c["name"] in ("trend", "damped_trend", "season_quarters", "trend_season_months", "damped_season_months")
    ]
    rng = np.random.Generator(np.random.PCG64DXSM(2352))
    cases.append(("two_years", simulate(rng, 24, 0.3, 0.02, 0.05, 0.95), "damped", 12))
    cases.append(("ten_years", simulate(rng, 120, 0.3, 0.05, 0.1, 0.9), "damped", 12))
    # The slope changes by twice the upper end of its range.
    cases.append(("fast_slope", simulate(rng, 72, 0.2, 0.4, 0.1, 1.0), "linear", 12))
    with ProcessPoolExecutor() as pool:
        entries = list(pool.map(entry, cases))
    data = {"versions": {package: version(package) for package in ("numpy", "scipy")}, "cases": entries}
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
