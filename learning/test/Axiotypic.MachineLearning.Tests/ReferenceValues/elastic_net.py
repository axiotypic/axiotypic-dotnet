"""Write elastic net, lasso and ridge fits to small problems, and predictions from cross-validation, from 60 digits.

If we know which slopes are zero and the signs of the others, the rest follow from linear equations. Every fit here
solves those equations and then checks the conditions that only a best fit meets, so it does not matter how the script
found the signs. scikit-learn's ElasticNet and Lasso minimize the same loss divided by the number of rows, and check the
meaning of the penalty, the ratio and the intercept.
"""

import json
from decimal import Context, Decimal, setcontext
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn.linear_model import ElasticNet, Lasso, Ridge
from sklearn.model_selection import KFold
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler

FOLDS = 4
RATIOS = (0.0, 0.25, 1.0)
ROUNDING = Decimal("1e-45")

setcontext(Context(60))


def dot(u, v):
    return sum((a * b for a, b in zip(u, v, strict=True)), Decimal(0))


def solve(matrix, right):
    """Solve a positive definite system, which needs no pivoting. Return None if the matrix is singular."""
    size = len(right)
    rows = [[*row, value] for row, value in zip(matrix, right, strict=True)]
    for k in range(size):
        if rows[k][k] <= ROUNDING * matrix[k][k]:
            return None
        for i in range(k + 1, size):
            factor = rows[i][k] / rows[k][k]
            rows[i] = [a - factor * b for a, b in zip(rows[i], rows[k], strict=True)]
    solution = [Decimal(0)] * size
    for k in reversed(range(size)):
        known = dot(rows[k][k + 1:size], solution[k + 1:])
        solution[k] = (rows[k][size] - known) / rows[k][k]
    return solution


def exact_fit(x, y, penalty, ratio, scaled=False):
    """Return the intercept, the slopes, the smallest loss and whether only these slopes reach it.

    The loss is ½ Σ residual² + penalty × (ratio × Σ|w| + (1 − ratio) × ½ Σ w²). With scaled columns, w is the slope
    times the standard deviation of its column.
    """
    count, width = x.shape
    columns = [[Decimal(value) for value in column] for column in x.T.tolist()]
    targets = [Decimal(value) for value in y.tolist()]
    means = [sum(column) / count for column in columns]
    mean = sum(targets) / count
    scales = [Decimal(1)] * width
    if scaled:
        scales = [(sum((v - m) ** 2 for v in column) / count).sqrt() or Decimal(1)
                  for column, m in zip(columns, means, strict=True)]
    centered = [[(v - m) / s for v in column] for column, m, s in zip(columns, means, scales, strict=True)]
    response = [value - mean for value in targets]
    products = [[dot(u, v) for v in centered] for u in centered]
    right = [dot(u, response) for u in centered]
    absolute = Decimal(penalty) * Decimal(ratio)
    squared = Decimal(penalty) * (1 - Decimal(ratio))

    # Start with no slopes. Add the column that breaks its condition most, then drop slopes that change their sign.
    signs, slopes = {}, [Decimal(0)] * width
    for _ in range(100 * width):
        gradient = [b - dot(row, slopes) - squared * w for b, row, w in zip(right, products, slopes, strict=True)]
        worst = max((j for j in range(width) if j not in signs and products[j][j] > 0),
                    key=lambda j: abs(gradient[j]), default=None)
        if worst is None or abs(gradient[worst]) <= absolute + ROUNDING:
            break
        signs[worst] = 1 if gradient[worst] > 0 else -1
        while True:
            active = sorted(signs)
            matrix = [[products[i][j] + (squared if i == j else 0) for j in active] for i in active]
            found = solve(matrix, [right[j] - absolute * signs[j] for j in active])
            if found is not None:
                direction = {j: v - slopes[j] for j, v in zip(active, found, strict=True)}
                share = Decimal(1)
            else:
                # The new column depends on the others. Give it a slope and change theirs so that no prediction
                # changes.
                others = [j for j in active if j != worst]
                found = solve([[products[i][j] for j in others] for i in others],
                              [-products[j][worst] * signs[worst] for j in others])
                direction = dict(zip(others, found, strict=True)) | {worst: Decimal(signs[worst])}
                share = Decimal("Infinity")
            # Move towards the solution and stop at the first slope that reaches zero.
            stop = None
            for j, change in direction.items():
                if absolute and change * signs[j] < 0 and -slopes[j] / change < share:
                    share, stop = -slopes[j] / change, j
            for j, change in direction.items():
                slopes[j] += share * change
            if stop is None:
                break
            slopes[stop] = Decimal(0)
            del signs[stop]

    # These conditions hold for a best fit only. A gradient below its limit also shows that the slope must be zero.
    gradient = [b - dot(row, slopes) - squared * w for b, row, w in zip(right, products, slopes, strict=True)]
    unique = True
    for j in range(width):
        if slopes[j]:
            assert abs(gradient[j] - absolute.copy_sign(slopes[j])) <= ROUNDING * 1000
        else:
            assert abs(gradient[j]) <= absolute + ROUNDING * 1000
            unique = unique and (squared > 0 or products[j][j] == 0 or abs(gradient[j]) < absolute - ROUNDING * 1000)

    residual = [t - dot(slopes, row) for t, row in zip(response, zip(*centered, strict=True), strict=True)]
    loss = dot(residual, residual) / 2 + absolute * sum(abs(w) for w in slopes) + squared * dot(slopes, slopes) / 2
    slopes = [w / s for w, s in zip(slopes, scales, strict=True)]
    return mean - dot(means, slopes), slopes, loss, unique


def problems():
    """Yield a name, features, targets and a penalty. The seed only fixes the example data."""
    rng = np.random.default_rng(1502)

    def blocks(rows, columns, correlation):
        """Each block of three columns shares one source, which gives any two of them this correlation."""
        shared = np.repeat(rng.normal(size=(rows, (columns + 2) // 3)), 3, axis=1)[:, :columns]
        own = rng.normal(size=(rows, columns))
        return np.sqrt(correlation) * shared + np.sqrt(1 - correlation) * own

    def targets(x):
        """A few columns matter, one from each of several blocks."""
        slopes = np.where(np.arange(x.shape[1]) % 4 == 0, rng.choice([-2.0, 2.0], x.shape[1]), 0)
        return (40 + (x - x.mean(axis=0)) @ (slopes / (x.std(axis=0) + 1e-9)) + rng.normal(size=len(x))).round(2)

    x = blocks(40, 9, 0.9).round(3)
    yield "correlated columns", x, targets(x), 6.0
    x = blocks(15, 36, 0.9).round(3)
    yield "more columns than rows", x, targets(x), 2.0
    x = blocks(30, 7, 0.5)
    y = targets(x)
    yield "columns on different scales", (x * 10.0 ** np.arange(-3, 4)).round(6), y, 5.0
    x = blocks(24, 6, 0.5).round(3)
    x[:, 1], x[:, 4] = 7.1, np.arange(24) % 12 + 2001
    yield "a constant column and a column of years", x, targets(x), 3.0
    x = blocks(24, 6, 0.5).round(3)
    x[:, 3], x[:, 5] = x[:, 0], -2 * x[:, 4]
    yield "a repeated column and a multiple of another", x, targets(x), 4.0
    x = blocks(32, 12, 0.9999).round(5)
    yield "columns that are almost the same", x, targets(x), 1.0


def peer(penalty, ratio, rows):
    """Return the scikit-learn estimator with the same loss. ElasticNet does not support a ratio of zero."""
    if ratio == 0:
        return Ridge(alpha=penalty, solver="cholesky")
    settings = {"alpha": penalty / rows, "tol": 1e-13, "max_iter": 10_000_000}
    return Lasso(**settings) if ratio == 1 else ElasticNet(l1_ratio=ratio, **settings)


def held_out_predictions(x, y, penalty, ratio, scaled):
    """Predict each row from a fit to the other folds. Each fold is a block of neighboring rows."""
    folds = KFold(FOLDS)
    predictions = np.empty(len(y))
    for train, test in folds.split(x):
        intercept, slopes, _, _ = exact_fit(x[train], y[train], penalty, ratio, scaled)
        for row in test:
            predictions[row] = float(intercept + dot([Decimal(value) for value in x[row].tolist()], slopes))
        plan = peer(penalty, ratio, len(train))
        plan = make_pipeline(StandardScaler(), plan) if scaled else plan
        np.testing.assert_allclose(plan.fit(x[train], y[train]).predict(x[test]), predictions[test], rtol=2e-6)
    return predictions.tolist()


def fit(x, y, penalty, ratio):
    intercept, slopes, loss, unique = exact_fit(x, y, penalty, ratio)
    model = peer(penalty, ratio, len(y)).fit(x, y)
    fitted = float(intercept) + x @ np.array(slopes, float)
    np.testing.assert_allclose(model.predict(x), fitted, rtol=1e-7)
    if unique and ratio:
        assert np.array_equal(model.coef_ != 0, np.array(slopes, float) != 0)
    return {
        "ratio": ratio, "intercept": float(intercept), "slopes": [float(slope) for slope in slopes],
        "loss": float(loss), "unique": unique,
        "held_out": held_out_predictions(x, y, penalty, ratio, scaled=False),
        "scaled_held_out": held_out_predictions(x, y, penalty, ratio, scaled=True),
    }


def case(name, x, y, penalty):
    return {
        "name": name, "rows": x.shape[0], "columns": x.shape[1], "penalty": penalty, "folds": FOLDS,
        "features": x.ravel().tolist(), "targets": y.tolist(),
        "fits": [fit(x, y, penalty, ratio) for ratio in RATIOS],
    }


def main():
    rows = [json.dumps(case(*problem), allow_nan=False) for problem in problems()]
    versions = json.dumps({package: version(package) for package in ("numpy", "scikit-learn", "scipy")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "problems": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
