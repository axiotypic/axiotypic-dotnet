"""Regenerate cosine_errors.json with uv run --locked cosine_errors.py.

The equal-weighted cosine errors of five regressions, and the number of terms for each length of series. SciPy's
discrete cosine transform projects the scores, where the library adds up cosines itself.
"""

import json
from importlib.metadata import version
from pathlib import Path

import mpmath
import numpy as np
from scipy import fft, stats


def terms(rows):
    """Round 0.4 n^(2/3) down, with 50 digits and room for the last one."""
    with mpmath.workdps(50):
        return int(mpmath.floor(mpmath.mpf(2) / 5 * mpmath.cbrt(rows) ** 2 + mpmath.mpf(10) ** -40))


def autoregression(rng, rows, correlation):
    values = [rng.normal()]
    for _ in range(rows - 1):
        values.append(correlation * values[-1] + np.sqrt(1 - correlation**2) * rng.normal())
    return np.array(values)


def estimate(design, response, offset, family, trials):
    """Return the coefficients, the scores of the rows and the inverse information."""
    if family == "gaussian":
        coefficients = np.linalg.lstsq(design, response - offset)[0]
        residuals = response - offset - design @ coefficients
        return coefficients, design * residuals[:, None], np.linalg.inv(design.T @ design)

    coefficients = np.zeros(design.shape[1])
    for _ in range(100):
        predictor = design @ coefficients + offset
        if family == "poisson":
            mean = weight = np.exp(predictor)
        else:
            probability = 1 / (1 + np.exp(-predictor))
            mean, weight = trials * probability, trials * probability * (1 - probability)
        information = design.T @ (design * weight[:, None])
        step = np.linalg.solve(information, design.T @ (response - mean))
        if np.max(np.abs(step)) < 1e-13:
            return coefficients, design * (response - mean)[:, None], np.linalg.inv(information)
        coefficients = coefficients + step
    raise RuntimeError("The iterations did not converge.")


def case(name, x, z, response, *, family="gaussian", offset=None, trials=None, exposure=None, intercept=True):
    rows = len(x)
    columns = [np.ones(rows), x, z] if intercept else [x, z]
    known = np.zeros(rows) if offset is None else offset
    if exposure is not None:
        known = np.log(exposure)
    coefficients, scores, bread = estimate(np.column_stack(columns), response, known, family, trials)

    # With norm="ortho", term j of the transform is sqrt(2 / n) times the sum of cos(pi j (t + 1/2) / n) s(t).
    count = terms(rows)
    projections = fft.dct(scores, type=2, norm="ortho", axis=0)[1 : count + 1]
    covariance = bread @ (rows * (projections.T @ projections) / count) @ bread
    errors = np.sqrt(np.diag(covariance))

    # Two restrictions: both slopes are zero.
    slopes = coefficients[-2:]
    square = slopes @ np.linalg.solve(covariance[-2:, -2:], slopes)
    denominator = count - 1
    statistic = denominator / count * square / 2
    data = {"x": x, "z": z, "y": response, "offset": offset, "trials": trials, "exposure": exposure}
    result = {
        "name": name,
        "data": {key: value.tolist() for key, value in data.items() if value is not None},
        "terms": count,
        "coefficients": coefficients.tolist(),
        "covariance": covariance.tolist(),
        "standardErrors": errors.tolist(),
        "pValues": (2 * stats.t.sf(np.abs(coefficients / errors), count)).tolist(),
        "quantile": float(stats.t.ppf(0.975, count)),
        "joint": {
            "statistic": float(statistic),
            "denominator": denominator,
            "pValue": float(stats.f.sf(statistic, 2, denominator)),
        },
    }
    if not np.all(np.isfinite(covariance)):
        raise ValueError(f"{name} has a covariance that is not finite.")
    return result


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(236))
    x = autoregression(rng, 120, 0.8).round(2)
    z = autoregression(rng, 120, 0.5).round(2)
    errors = autoregression(rng, 120, 0.8).round(2)
    offset = rng.normal(0, 1, 120).round(2)
    trials = rng.integers(5, 15, 60)
    chance = 1 / (1 + np.exp(-0.4 * x[:60] - 0.3 * errors[:60]))
    exposure = rng.integers(1, 4, 100)
    rate = exposure * np.exp(1 + 0.3 * x[:100] + 0.2 * errors[:100])
    data = {
        "versions": {package: version(package) for package in ("mpmath", "numpy", "scipy")},
        # The number of terms for 1 row, 2 rows and so on.
        "terms": [terms(rows) for rows in range(1, 1332)],
        "cases": [
            case("gaussian", x, z, 1 + 0.5 * x + errors),
            case("gaussianNoInterceptOffset", x, z, 0.5 * z + errors + offset, offset=offset, intercept=False),
            case("short", x[:14], z[:14], x[:14] + errors[:14]),
            case("binomial", x[:60], z[:60], rng.binomial(trials, chance), family="binomial", trials=trials),
            case("poisson", x[:100], z[:100], rng.poisson(rate), family="poisson", exposure=exposure),
        ],
    }
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(data, allow_nan=False) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
