"""Writes the results that MultivariateKernelDensityReferenceTests compares with.

mpmath calculates each log density from its definition, with 60 digits and the exact values of the doubles in the file.
It forms the sample covariance, multiplies it by the square of the bandwidth factor, and averages one normal density
for each observation. The script stops if SciPy's gaussian_kde disagrees. SciPy takes one variable in each row, so it
gets the transpose of each matrix. Run `uv run --locked multivariate_kernel_density.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import cholesky, exp, log, matrix, mp, mpf, pi
from scipy import stats

DIGITS = 60

# The largest difference from SciPy in the log density, as a fraction of its size or of one. SciPy forms the covariance,
# so it loses more digits than we ask of the library if the columns nearly determine each other.
AGREEMENT = {"nearly_dependent": 1e-4}


def cases():
    """Yields a name, a matrix with one observation in each row, a factor or None for Scott's rule, and points."""
    cross = np.array([[1.0, 0], [-1, 0], [0, 1], [0, -1]])
    yield "cross", cross, 1.0, [[0, 0], [1, 0], [0.5, -2]]

    rng = np.random.default_rng(1618)
    normal = rng.normal(0, 1, (60, 4))
    # The correlation of the population is 0.8.
    pair = np.column_stack([normal[:, 0], 0.8 * normal[:, 0] + 0.6 * normal[:, 1]])
    near = [[0, 0], [1, 1], [1, -1], [-2.5, 0.5], pair[7]]
    far = [[30, -40], [1e3, 1e3], [-1e8, 1e8]]
    yield "correlated", pair, None, near + far
    yield "narrow", pair, 0.05, near + far
    yield "wide", pair, 3.0, near + far

    people = [170, 68] + pair * [9, 12]
    yield "height_and_mass", np.round(people, 1), None, [[170, 68], [185, 90], [185, 50], [150, 45]]
    yield "far_from_zero", pair + [1e8, -1e8], None, [[1e8, -1e8], [1e8 + 1, 1 - 1e8], [1e8 + 3, -1e8 - 3]]
    yield "uneven_units", normal[:, :3] * [1e-6, 1, 1e9], None, [[0, 0, 0], [1e-6, -1, 1e9], [1e-5, 10, -1e10]]
    yield "repeated_rows", np.repeat(pair[:12], rng.integers(1, 5, 12), axis=0), None, near
    yield "one_more_row_than_columns", normal[:5], None, [[0, 0, 0, 0], normal[2], [1, 2, 3, 4]]
    yield "two_groups", np.concatenate([pair[:30] - 4, pair[30:] + 4]), 0.2, [[-4, -4], [0, 0], [4, 4]]
    yield "one_variable", normal[:, :1], None, [[0], [1.5], [-40]]

    total = normal[:, 0] - normal[:, 1] + 1e-5 * normal[:, 2]
    dependent = np.column_stack([normal[:, :2], total])
    yield "nearly_dependent", dependent, None, [dependent[3], [0.5, 0.25, 0.25], [0.5, 0.25, 0.2501]]


def covariance(rows):
    """Gets the exact sample covariance of the doubles, apart from rounding to the working precision."""
    size, count = len(rows), len(rows[0])
    means = [sum(row[j] for row in rows) / size for j in range(count)]
    return matrix(
        [
            [sum((row[i] - means[i]) * (row[j] - means[j]) for row in rows) / (size - 1) for j in range(count)]
            for i in range(count)
        ]
    )


def log_densities(observations, factor, points):
    rows = [[mpf(float(value)) for value in row] for row in observations]
    size, count = len(rows), len(rows[0])
    lower = cholesky(covariance(rows) * factor**2)
    constant = -mpf(count) / 2 * log(2 * pi) - sum(log(lower[i, i]) for i in range(count)) - log(size)
    for point in points:
        halves = []
        for row in rows:
            solution = []
            for i in range(count):
                left = mpf(float(point[i])) - row[i] - sum(lower[i, j] * solution[j] for j in range(i))
                solution.append(left / lower[i, i])
            halves.append(sum(value**2 for value in solution) / 2)
        nearest = min(halves)
        yield constant - nearest + log(sum(exp(nearest - half) for half in halves))


def case(name, observations, factor, points):
    size, count = observations.shape
    exact = mpf(size) ** (mpf(-1) / (count + 4)) if factor is None else mpf(factor)
    expected = [float(value) for value in log_densities(observations, exact, points)]
    # SciPy does not subtract the mean before it solves for the distances, so it loses digits far from zero. Only the
    # distances between points matter, and here each subtraction is exact or rounds in the last place.
    shift = np.round(observations.mean(axis=0))
    density = stats.gaussian_kde((observations - shift).T, bw_method=factor)
    np.testing.assert_allclose(density.factor, float(exact), rtol=1e-15)
    allowed = AGREEMENT.get(name, 1e-9) * np.maximum(1, np.abs(expected))
    difference = np.abs(density.logpdf((np.array(points, dtype=float) - shift).T) - expected)
    assert np.all(difference <= allowed), (name, difference, allowed)
    return {
        "name": name,
        "columnCount": count,
        "observations": observations.ravel().tolist(),
        "bandwidthFactor": factor,
        "expectedFactor": float(exact),
        "points": np.array(points, dtype=float).ravel().tolist(),
        "logDensities": expected,
    }


mp.dps = DIGITS
document = {
    "versions": {package: version(package) for package in ("mpmath", "numpy", "scipy")},
    "cases": [case(*arguments) for arguments in cases()],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "multivariate_kernel_density.json").write_text(text, encoding="utf-8", newline="\n")
