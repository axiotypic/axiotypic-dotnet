"""Write logistic fits to small problems, and probabilities from cross-validation, from 60-digit arithmetic.

Newton's method finds the minimum of the summed log loss plus half the penalty times the sum of squared slopes.
scikit-learn's LogisticRegression minimizes the same loss, so it checks the meaning of the penalty and the intercept. It
fits each problem from a dense and from a sparse matrix.
"""

import json
from decimal import Context, Decimal, localcontext
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import sparse
from sklearn.linear_model import LogisticRegression
from sklearn.model_selection import KFold, cross_val_predict
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler
from sparse_ridge import solve, variances

DIGITS = 60
FOLDS = 4


def dot(u, v):
    return sum(a * b for a, b in zip(u, v, strict=True))


def log_one_plus_exp(value):
    return (1 + value.exp()).ln()


def loss(rows, labels, penalties, point):
    scores = [dot(row, point) for row in rows]
    total = sum(log_one_plus_exp(-s if label else s) for s, label in zip(scores, labels, strict=True))
    return total + sum(p * w * w for p, w in zip(penalties, point, strict=True)) / 2


def exact_fit(x, y, penalties):
    """Return the intercept and the slopes, each correct to far more digits than a double has."""
    # The last column is the intercept. Subtract a value close to the mean of each column first, and undo it at the end.
    centers = [Decimal(value) for value in x.mean(axis=0).tolist()]
    rows = [[*(Decimal(v) - c for v, c in zip(row, centers, strict=True)), Decimal(1)] for row in x.tolist()]
    penalties = [*penalties, Decimal(0)]
    labels = [int(value) for value in y]
    size = len(penalties)
    point = [Decimal(0)] * size
    for _ in range(200):
        shares = [1 / (1 + (-dot(row, point)).exp()) for row in rows]
        errors = [p - t for p, t in zip(shares, labels, strict=True)]
        gradient = [sum(e * row[j] for e, row in zip(errors, rows, strict=True)) + penalties[j] * point[j]
                    for j in range(size)]
        weights = [p * (1 - p) for p in shares]
        hessian = [[sum(w * row[j] * row[k] for w, row in zip(weights, rows, strict=True)) for k in range(size)]
                   for j in range(size)]
        for j in range(size):
            hessian[j][j] += penalties[j]
        step = solve(hessian, gradient)
        if max(abs(value) for value in step) < Decimal(10) ** -40:
            return point[-1] - dot(centers, point[:-1]), point[:-1]
        # Halve the step until the loss falls. Close to the minimum, rounding hides the fall, and the step is right.
        current, scale = loss(rows, labels, penalties, point), Decimal(1)
        while True:
            trial = [a - scale * b for a, b in zip(point, step, strict=True)]
            if loss(rows, labels, penalties, trial) < current or max(abs(value) for value in step) < Decimal(10) ** -15:
                break
            scale /= 2
        point = trial
    raise ArithmeticError("Newton's method did not converge.")


def probabilities(x, intercept, slopes):
    return [float(1 / (1 + (-intercept - dot([Decimal(v) for v in row], slopes)).exp())) for row in x.tolist()]


def problems():
    """Yield a name, features, labels and a penalty. The seed only fixes the example data."""
    rng = np.random.default_rng(47)

    def features(rows, columns):
        return rng.normal(size=(rows, columns)).round(2)

    def labels(x, intercept=0.0):
        scores = intercept + x @ rng.normal(size=x.shape[1])
        return (rng.random(len(x)) < 1 / (1 + np.exp(-scores))).astype(float)

    x = features(40, 5)
    yield "more rows than columns", x, labels(x), 1.0
    x = features(12, 20)
    yield "more columns than rows", x, labels(x), 0.5
    x = features(40, 7)
    yield "columns on different scales", (x * 10.0 ** np.arange(-3, 4)).round(6), labels(x), 0.25
    x = features(32, 3)
    y = labels(x)
    x[:, 1] = 2000 + rng.integers(0, 25, len(x))
    yield "a column of years", x, y, 0.1
    x = features(24, 5)
    y = labels(x)
    x[:, 1], x[:, 4] = 7, -2 * x[:, 0]
    yield "a constant column and a multiple of another", x, y, 2.0
    x = features(28, 3)
    yield "labels that a plane separates", x, (x @ [1.0, -2.0, 0.5] > 0).astype(float), 1e-4
    x = features(60, 4)
    yield "few positive rows", x, labels(x, intercept=-3.0), 0.01
    x = np.where(rng.random((24, 30)) < 0.12, rng.integers(1, 5, (24, 30)), 0).astype(float)
    x[:, 4] = 0
    yield "counts that are mostly zero", x, labels(x), 0.2


def held_out(x, y, penalty, standardized):
    """Predict each row from an exact fit to the other folds. Each fold is a block of neighboring rows.

    Dividing a column by its standard deviation is the same as keeping it and multiplying its penalty by the variance.
    The slope of a constant column is zero with any penalty. Keeping the mean changes only the intercept, so scaling the
    columns of a sparse matrix without subtracting it gives the same probabilities.
    """
    folds = KFold(FOLDS)
    result = np.empty(len(y))
    for train, test in folds.split(x):
        scales = [Decimal(v.numerator) / v.denominator if v else Decimal(1) for v in variances(x[train])]
        weights = scales if standardized else [Decimal(1)] * x.shape[1]
        intercept, slopes = exact_fit(x[train], y[train], [Decimal(penalty) * weight for weight in weights])
        result[test] = probabilities(x[test], intercept, slopes)
    model = peer(penalty)
    for features, scaler in ((x, StandardScaler()), (sparse.csr_array(x), StandardScaler(with_mean=False))):
        plan = make_pipeline(scaler, model) if standardized else model
        peer_result = cross_val_predict(plan, features, y, cv=folds, method="predict_proba")[:, 1]
        np.testing.assert_allclose(peer_result, result, atol=1e-7)
    return result.tolist()


def peer(penalty):
    return LogisticRegression(alpha=penalty, solver="newton-cholesky", tol=1e-10, max_iter=1000)


def case(name, x, y, penalty):
    intercept, slopes = exact_fit(x, y, [Decimal(penalty)] * x.shape[1])
    fitted = probabilities(x, intercept, slopes)
    for features in (x, sparse.csr_array(x)):
        model = peer(penalty).fit(features, y)
        np.testing.assert_allclose(model.predict_proba(features)[:, 1], fitted, atol=1e-7)
        np.testing.assert_allclose(model.coef_[0], np.array(slopes, float), rtol=1e-5, atol=1e-7)
        np.testing.assert_allclose(model.intercept_[0], float(intercept), rtol=1e-5)
    return {
        "name": name, "rows": x.shape[0], "columns": x.shape[1], "penalty": penalty, "features": x.ravel().tolist(),
        "targets": y.tolist(), "intercept": float(intercept), "slopes": [float(slope) for slope in slopes],
        "probabilities": fitted, "folds": FOLDS, "held_out": held_out(x, y, penalty, standardized=False),
        "standardized_held_out": held_out(x, y, penalty, standardized=True),
    }


def loss_changes():
    """Return starting values, moves and the change in log(1 + exp(x)) for each move."""
    starts = [-800.0, -40.0, -1.0, -1e-3, 0.0, 0.5, 3.0, 40.0, 800.0]
    moves = [sign * size for size in (1e-30, 1e-12, 1e-5, 0.3, 2.0, 60.0, 99.0, 150.0, 1000.0) for sign in (-1, 1)]
    # The smallest change is about 1e-378, and it is the difference of two numbers close to zero or one.
    with localcontext(Context(420)):
        pairs = [(Decimal(start), Decimal(move)) for start in starts for move in moves]
        return [[float(start), float(move), float(log_one_plus_exp(start + move) - log_one_plus_exp(start))]
                for start, move in pairs]


def main():
    with localcontext(Context(DIGITS)):
        rows = [json.dumps(case(*problem), allow_nan=False) for problem in problems()]
    changes = [json.dumps(change, allow_nan=False) for change in loss_changes()]
    versions = json.dumps({package: version(package) for package in ("numpy", "scikit-learn", "scipy")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "problems": [\n    ' + ",\n    ".join(rows)
        + '\n  ],\n  "loss_changes": [\n    ' + ",\n    ".join(changes) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
