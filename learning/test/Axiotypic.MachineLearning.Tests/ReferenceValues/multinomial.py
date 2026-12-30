"""Write multinomial logistic fits to small problems, and probabilities from cross-validation, from 60-digit arithmetic.

Newton's method finds the minimum of the summed log loss plus half the penalty times the sum of squared slopes of every
class. scikit-learn's LogisticRegression minimizes the same loss, so it checks the meaning of the penalty, the
intercepts and the order of the classes.
"""

import json
from decimal import Context, Decimal, localcontext
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import log_loss
from sklearn.model_selection import KFold, cross_val_predict
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler
from sparse_ridge import solve, variances

DIGITS = 60
FOLDS = 4


def dot(u, v):
    return sum(a * b for a, b in zip(u, v, strict=True))


def shares(scores):
    largest = max(scores)
    powers = [(score - largest).exp() for score in scores]
    total = sum(powers)
    return [power / total for power in powers]


def row_loss(scores, label):
    largest = max(scores)
    return largest - scores[label] + sum((score - largest).exp() for score in scores).ln()


def objective(rows, labels, penalties, point):
    total = sum(row_loss([dot(row, part) for part in point], label) for row, label in zip(rows, labels, strict=True))
    return total + sum(p * w * w for part in point for p, w in zip(penalties, part, strict=True)) / 2


def exact_fit(x, labels, classes, penalties):
    """Return the intercepts, the slopes of each class and the loss, to far more digits than a double has."""
    # The last column is the intercept. Subtract a value close to the mean of each column first, and undo it at the end.
    centers = [Decimal(value) for value in x.mean(axis=0).tolist()]
    rows = [[*(Decimal(v) - c for v, c in zip(row, centers, strict=True)), Decimal(1)] for row in x.tolist()]
    penalties = [*penalties, Decimal(0)]
    width = len(penalties)
    # Only the last intercept stays at zero. The penalty determines every slope.
    size = classes * width - 1
    point = [[Decimal(0)] * width for _ in range(classes)]
    for _ in range(200):
        fitted = [shares([dot(row, part) for part in point]) for row in rows]
        gradient, hessian = [], [[Decimal(0)] * size for _ in range(size)]
        for k in range(classes):
            errors = [p[k] - (label == k) for p, label in zip(fitted, labels, strict=True)]
            gradient += [dot(errors, [row[j] for row in rows]) + penalties[j] * point[k][j] for j in range(width)]
            for m in range(classes):
                weights = [p[k] * ((k == m) - p[m]) for p in fitted]
                for i in range(width):
                    products = [w * row[i] for w, row in zip(weights, rows, strict=True)]
                    for j in range(width):
                        if k * width + i < size and m * width + j < size:
                            hessian[k * width + i][m * width + j] = dot(products, [row[j] for row in rows])
        for i in range(size):
            hessian[i][i] += penalties[i % width]
        flat = [*solve(hessian, gradient[:size]), Decimal(0)]
        step = [flat[k * width:(k + 1) * width] for k in range(classes)]
        largest = max(abs(value) for value in flat)
        if largest < Decimal(10) ** -40:
            break
        # Halve the step until the loss falls. Close to the minimum, rounding hides the fall, and the step is right.
        current, scale = objective(rows, labels, penalties, point), Decimal(1)
        while True:
            trial = [[a - scale * b for a, b in zip(u, v, strict=True)] for u, v in zip(point, step, strict=True)]
            if objective(rows, labels, penalties, trial) < current or largest < Decimal(10) ** -15:
                break
            scale /= 2
        point = trial
    else:
        raise ArithmeticError("Newton's method did not converge.")
    loss = objective(rows, labels, penalties, point)
    slopes = [part[:-1] for part in point]
    intercepts = [part[-1] - dot(centers, part[:-1]) for part in point]
    mean = sum(intercepts) / classes
    # The slopes of each feature add up to zero without any help.
    assert all(abs(sum(column)) < Decimal(10) ** -35 for column in zip(*slopes, strict=True))
    return [value - mean for value in intercepts], slopes, loss


def probabilities(x, intercepts, slopes):
    return [[float(p) for p in shares([b + dot([Decimal(v) for v in row], w)
                                       for b, w in zip(intercepts, slopes, strict=True)])] for row in x.tolist()]


def problems():
    """Yield a name, features, labels, the number of classes and a penalty. The seed only fixes the example data."""
    rng = np.random.default_rng(1487)

    def features(rows, columns):
        return rng.normal(size=(rows, columns)).round(2)

    def draw(x, classes, intercepts=0.0):
        scores = intercepts + x @ rng.normal(size=(x.shape[1], classes)) + rng.gumbel(size=(len(x), classes))
        return scores.argmax(axis=1)

    x = features(40, 3)
    yield "three classes", x, draw(x, 3), 3, 1.0
    x = features(16, 18)
    yield "more columns than rows", x, np.arange(16) % 3, 3, 0.5
    x = features(48, 5)
    yield "columns on different scales", (x * 10.0 ** np.arange(-2, 3)).round(6), draw(x, 4), 4, 0.25
    x = features(36, 2)
    y = draw(x, 3)
    x[:, 1] = 2000 + rng.integers(0, 25, len(x))
    yield "a column of years", x, y, 3, 0.1
    x = features(30, 4)
    y = draw(x, 3)
    x[:, 1], x[:, 3] = 7, -2 * x[:, 0]
    yield "a constant column and a multiple of another", x, y, 3, 2.0
    x = features(32, 2)
    yield "classes that lines separate", x, (x @ [[1, -1, 0], [0.5, 0.5, -1]]).argmax(axis=1), 3, 1e-4
    x = features(80, 2)
    y = np.where(np.arange(80) % 20 == 3, 2, draw(x, 2))
    yield "a rare class", x, y, 3, 0.01
    x = features(40, 2)
    yield "two classes", x, draw(x, 2), 2, 0.5


def peer(penalty):
    return LogisticRegression(alpha=penalty, solver="newton-cholesky", tol=1e-10, max_iter=1000)


def held_out(x, y, classes, penalty, standardized):
    """Predict each row from an exact fit to the other folds. Each fold is a block of neighboring rows.

    Dividing a column by its standard deviation is the same as keeping it and multiplying its penalty by the variance.
    """
    folds = KFold(FOLDS)
    result = np.empty((len(y), classes))
    for train, test in folds.split(x):
        assert len(set(y[train].tolist())) == classes
        scales = [Decimal(v.numerator) / v.denominator if v else Decimal(1) for v in variances(x[train])]
        weights = scales if standardized else [Decimal(1)] * x.shape[1]
        penalties = [Decimal(penalty) * weight for weight in weights]
        intercepts, slopes, _ = exact_fit(x[train], y[train], classes, penalties)
        result[test] = probabilities(x[test], intercepts, slopes)
    if classes > 2:
        plan = make_pipeline(StandardScaler(), peer(penalty)) if standardized else peer(penalty)
        np.testing.assert_allclose(cross_val_predict(plan, x, y, cv=folds, method="predict_proba"), result, atol=1e-7)
    return result


def case(name, x, y, classes, penalty):
    assert sorted(set(y.tolist())) == list(range(classes))
    intercepts, slopes, loss = exact_fit(x, y, classes, [Decimal(penalty)] * x.shape[1])
    fitted = probabilities(x, intercepts, slopes)
    if classes > 2:
        model = peer(penalty).fit(x, y)
        np.testing.assert_array_equal(model.classes_, np.arange(classes))
        np.testing.assert_allclose(model.predict_proba(x), fitted, atol=1e-7)
        np.testing.assert_allclose(model.coef_, np.array(slopes, float), rtol=1e-5, atol=1e-7)
        np.testing.assert_allclose(model.intercept_ - model.intercept_.mean(), np.array(intercepts, float), rtol=1e-5,
                                   atol=1e-7)
        peer_loss = log_loss(y, model.predict_proba(x), normalize=False) + penalty * (model.coef_ ** 2).sum() / 2
        np.testing.assert_allclose(peer_loss, float(loss), rtol=1e-10)
    else:
        # With two classes, scikit-learn has one slope per feature, which is the difference of the two here. Half of its
        # square is the sum of their squares, so the same loss needs half the penalty.
        model = peer(penalty / 2).fit(x, y)
        np.testing.assert_allclose(model.predict_proba(x), fitted, atol=1e-7)
        np.testing.assert_allclose(model.coef_[0], [float(b - a) for a, b in zip(*slopes, strict=True)], rtol=1e-5)
    rows = held_out(x, y, classes, penalty, standardized=False)
    return {
        "name": name, "rows": x.shape[0], "columns": x.shape[1], "classes": classes, "penalty": penalty,
        "features": x.ravel().tolist(), "targets": y.tolist(), "intercepts": [float(b) for b in intercepts],
        "slopes": [float(slope) for part in slopes for slope in part], "objective": float(loss),
        "probabilities": [p for row in fitted for p in row], "folds": FOLDS, "held_out": rows.ravel().tolist(),
        "held_out_log_loss": float(log_loss(y, rows)),
        "standardized_held_out": held_out(x, y, classes, penalty, standardized=True).ravel().tolist(),
    }


def loss_changes():
    """Return scores, moves, a label and the change in the loss of a row."""
    starts = [[0.0, 0.0, 0.0], [1.5, -0.5, 0.25], [40.0, 0.0, -3.0], [-800.0, 0.0, 10.0]]
    directions = [[1.0, 0.0, 0.0], [0.5, -1.0, 0.25], [-1.0, 1.0, 1.0]]
    sizes = [1e-30, 1e-12, 1e-5, 0.3, 2.0, 45.0, 60.0, 1000.0]
    result = []
    # The smallest change is far below the last digit of either loss.
    with localcontext(Context(420)):
        for start in starts:
            for direction in directions:
                for size in sizes:
                    move = [size * value for value in direction]
                    before = [Decimal(value) for value in start]
                    after = [a + Decimal(b) for a, b in zip(before, move, strict=True)]
                    result += [[start, move, label, float(row_loss(after, label) - row_loss(before, label))]
                               for label in range(3)]
    return result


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
