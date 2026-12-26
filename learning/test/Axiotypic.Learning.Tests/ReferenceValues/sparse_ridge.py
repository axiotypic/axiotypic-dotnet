"""Write exact ridge fits to small sparse problems, and exact predictions from cross-validation.

Every input is a double, and so a fraction. Elimination with fractions gives the slopes and the intercept without
rounding, and each is rounded once at the end. scikit-learn's Ridge minimizes the same loss, so it checks the meaning of
the penalty and the intercept.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import sparse
from sklearn.linear_model import Ridge
from sklearn.model_selection import KFold, cross_val_predict

FOLDS = 4


def solve(matrix, right):
    """Solve a positive definite system of fractions, which needs no pivoting."""
    size = len(right)
    rows = [[*row, value] for row, value in zip(matrix, right, strict=True)]
    for k in range(size):
        for i in range(k + 1, size):
            if rows[i][k]:
                factor = rows[i][k] / rows[k][k]
                rows[i] = [a - factor * b for a, b in zip(rows[i], rows[k], strict=True)]
    solution = [Fraction(0)] * size
    for k in reversed(range(size)):
        known = sum(rows[k][j] * solution[j] for j in range(k + 1, size))
        solution[k] = (rows[k][size] - known) / rows[k][k]
    return solution


def exact_fit(x, y, penalty):
    count, width = x.shape
    columns = [[Fraction(value) for value in column] for column in x.T.tolist()]
    targets = [Fraction(value) for value in y.tolist()]
    means = [sum(column) / count for column in columns]
    mean = sum(targets) / count
    centered = [[value - m for value in column] for column, m in zip(columns, means, strict=True)]
    matrix = [[sum(a * b for a, b in zip(u, v, strict=True)) for v in centered] for u in centered]
    for j in range(width):
        matrix[j][j] += Fraction(penalty)
    right = [sum(a * b for a, b in zip(u, targets, strict=True)) for u in centered]
    slopes = solve(matrix, right)
    return mean - sum(m * w for m, w in zip(means, slopes, strict=True)), slopes


def problems():
    """Yield a name, dense features, targets and a penalty. The seed only fixes the example data."""
    rng = np.random.default_rng(31)

    def counts(rows, columns):
        return np.where(rng.random((rows, columns)) < 0.3, rng.integers(1, 5, (rows, columns)), 0).astype(float)

    def targets(x):
        return (40 + x @ rng.normal(size=x.shape[1]) + rng.normal(size=len(x))).round(2)

    x = counts(24, 7)
    yield "more rows than columns", x, targets(x), 1.0
    x = counts(7, 24)
    yield "more columns than rows", x, targets(x), 0.5
    x = counts(24, 7)
    y = targets(x)
    yield "columns on different scales", x * 10.0 ** np.arange(-3, 4), y, 0.25
    x = counts(15, 6)
    x[:, 1], x[:, 4] = 7, 0
    yield "a constant column and an empty one", x, targets(x), 2.0
    x = counts(12, 6)
    x[:, 3] = -2 * x[:, 0]
    yield "a column that is a multiple of another", x, targets(x), 0.125


def held_out_predictions(x, y, penalty):
    """Predict each row from an exact fit to the other folds. Each fold is a block of neighboring rows."""
    folds = KFold(FOLDS)
    predictions = np.empty(len(y))
    for train, test in folds.split(x):
        intercept, slopes = exact_fit(x[train], y[train], penalty)
        for row in test:
            terms = zip(x[row].tolist(), slopes, strict=True)
            predictions[row] = float(intercept + sum(Fraction(value) * slope for value, slope in terms))
    peer = cross_val_predict(Ridge(alpha=penalty, solver="cholesky"), x, y, cv=folds)
    np.testing.assert_allclose(peer, predictions, rtol=1e-8)
    return predictions.tolist()


def case(name, x, y, penalty):
    intercept, slopes = exact_fit(x, y, penalty)
    features = sparse.csr_array(x)
    for settings in ({"solver": "cholesky"}, {"solver": "sparse_cg", "tol": 1e-13}):
        peer = Ridge(alpha=penalty, **settings).fit(x if settings["solver"] == "cholesky" else features, y)
        np.testing.assert_allclose(peer.coef_, np.array(slopes, float), rtol=1e-8, atol=1e-10)
        np.testing.assert_allclose(peer.intercept_, float(intercept), rtol=1e-8)
    return {
        "name": name, "rows": x.shape[0], "columns": x.shape[1], "penalty": penalty,
        "offsets": features.indptr.tolist(), "indices": features.indices.tolist(), "values": features.data.tolist(),
        "targets": y.tolist(), "intercept": float(intercept), "slopes": [float(slope) for slope in slopes],
        "folds": FOLDS, "held_out": held_out_predictions(x, y, penalty),
    }


def main():
    rows = [json.dumps(case(*problem), allow_nan=False) for problem in problems()]
    versions = json.dumps({package: version(package) for package in ("numpy", "scikit-learn", "scipy")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "problems": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
