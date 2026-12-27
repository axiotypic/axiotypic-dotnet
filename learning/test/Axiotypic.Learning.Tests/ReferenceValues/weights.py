"""Write exact fits and scores for rows with different weights, checked against scikit-learn.

Every number in the data is a double, and so a fraction. Each fit solves its weighted normal equations with fractions,
and each score comes from its definition. Nothing is rounded until the end, except that square roots and logarithms
have 60 digits.
"""

import json
from decimal import Context, Decimal, localcontext
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn import metrics
from sklearn.linear_model import LinearRegression, Ridge
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import StandardScaler

ROWS = 60
PENALTY = 0.75


def decimal(value):
    return Decimal(value.numerator) / Decimal(value.denominator)


def root(value):
    with localcontext(Context(60)):
        return float(decimal(value).sqrt())


def mean(weights, values):
    return sum((w * v for w, v in zip(weights, values, strict=True)), Fraction(0)) / sum(weights)


def solve(matrix, right):
    """Solve a system by Gauss-Jordan elimination with fractions."""
    rows = [[*row, value] for row, value in zip(matrix, right, strict=True)]
    for i in range(len(rows)):
        pivot = next(j for j in range(i, len(rows)) if rows[j][i])
        rows[i], rows[pivot] = rows[pivot], rows[i]
        rows[i] = [value / rows[i][i] for value in rows[i]]
        for j in range(len(rows)):
            if j != i:
                rows[j] = [a - rows[j][i] * b for a, b in zip(rows[j], rows[i], strict=True)]
    return [row[-1] for row in rows]


def fit(features, targets, weights, penalties):
    """Return the intercept and then the slopes. The penalties are in the same order."""
    design = [[Fraction(1), *row] for row in features]
    matrix = [[sum((w * row[i] * row[j] for w, row in zip(weights, design, strict=True)), Fraction(0))
               + (penalties[i] if i == j else 0) for j in range(len(penalties))] for i in range(len(penalties))]
    right = [sum((w * row[i] * y for w, row, y in zip(weights, design, targets, strict=True)), Fraction(0))
             for i in range(len(penalties))]
    return solve(matrix, right)


def check(expected, model, features, targets, weights, **options):
    model.fit(features, targets, **options | {"sample_weight": weights})
    np.testing.assert_allclose([model.intercept_, *model.coef_], expected, rtol=1e-11)


def fits(features, targets, weights):
    x = [[Fraction(value) for value in row] for row in features.tolist()]
    y, w = [[Fraction(value) for value in values.tolist()] for values in (targets, weights)]
    count, penalty = len(x[0]) + 1, Fraction(PENALTY)
    ordinary = [float(b) for b in fit(x, y, w, [0] * count)]
    ridge = [float(b) for b in fit(x, y, w, [0] + [penalty] * (count - 1))]
    check(ordinary, LinearRegression(), features, targets, weights)
    check(ridge, Ridge(PENALTY, solver="cholesky"), features, targets, weights)

    # A penalty on the slope of a scaled column is the same as a penalty times its variance on the original slope.
    columns = list(zip(*x, strict=True))
    means = [mean(w, column) for column in columns]
    variances = [mean(w, [(value - m) ** 2 for value in column]) for m, column in zip(means, columns, strict=True)]
    scaled = fit(x, y, w, [0] + [penalty * variance for variance in variances])
    predictions = [float(scaled[0] + sum(b * v for b, v in zip(scaled[1:], row, strict=True))) for row in x]
    scaler = StandardScaler().fit(features, sample_weight=weights)
    np.testing.assert_allclose(scaler.mean_, [float(m) for m in means], rtol=1e-13)
    np.testing.assert_allclose(scaler.scale_, [root(v) for v in variances], rtol=1e-13)
    pipeline = Pipeline([("scale", StandardScaler()), ("ridge", Ridge(PENALTY, solver="cholesky"))])
    pipeline.fit(features, targets, scale__sample_weight=weights, ridge__sample_weight=weights)
    np.testing.assert_allclose(pipeline.predict(features), predictions, rtol=1e-11)
    return {"ordinary": ordinary, "ridge": ridge, "means": [float(m) for m in means],
            "scales": [root(v) for v in variances], "scaled_ridge_predictions": predictions}


def number_scores(targets, predictions, weights):
    y, p, w = [[Fraction(value) for value in values.tolist()] for values in (targets, predictions, weights)]
    squared = mean(w, [(a - b) ** 2 for a, b in zip(y, p, strict=True)])
    center = mean(w, y)
    result = {
        "mean_absolute_error": float(mean(w, [abs(a - b) for a, b in zip(y, p, strict=True)])),
        "root_mean_squared_error": root(squared),
        "r_squared": float(1 - squared / mean(w, [(a - center) ** 2 for a in y])),
    }
    peer = [metric(targets, predictions, sample_weight=weights) for metric in (
        metrics.mean_absolute_error, metrics.root_mean_squared_error, metrics.r2_score)]
    np.testing.assert_allclose(peer, list(result.values()), rtol=1e-13)
    return result


def label_scores(labels, scores, weights):
    rows = [(label, Fraction(p), Fraction(w)) for label, p, w in
            zip(labels.tolist(), scores.tolist(), weights.tolist(), strict=True)]
    positives = [(p, w) for label, p, w in rows if label]
    negatives = [(p, w) for label, p, w in rows if not label]
    positive = sum(w for _, w in positives)
    pairs = sum(v * w * Fraction((a > b) + (a >= b), 2) for a, v in positives for b, w in negatives)
    precisions = sum(v * sum(w for p, w in positives if p >= a) / sum(w for _, p, w in rows if p >= a)
                     for a, v in positives)
    with localcontext(Context(60)):
        losses = sum(-decimal(w) * decimal(p if label else 1 - p).ln() for label, p, w in rows)
        loss = float(losses / decimal(sum(w for _, _, w in rows)))
    result = {
        "roc_area": float(pairs / (positive * sum(w for _, w in negatives))),
        "average_precision": float(precisions / positive),
        "log_loss": loss,
        "brier": float(mean([w for _, _, w in rows], [(p - label) ** 2 for label, p, _ in rows])),
    }
    peer = [metric(labels, scores, sample_weight=weights) for metric in (
        metrics.roc_auc_score, metrics.average_precision_score, metrics.log_loss, metrics.brier_score_loss)]
    np.testing.assert_allclose(peer, list(result.values()), rtol=1e-13)
    return result


def main():
    generator = np.random.default_rng(446)
    features = generator.normal([5, -300, 0.02], [2, 40, 0.01], (ROWS, 3))
    weights = generator.gamma(0.8, 2, ROWS)
    weights[::9] = 0
    targets = features @ [1.5, 0.1, 200] + generator.normal(0, 3, ROWS)
    predictions = targets + generator.normal(0, 2, ROWS)

    # Two decimals make some scores equal.
    scores = generator.uniform(0.02, 0.98, ROWS).round(2)
    labels = (generator.random(ROWS) < scores).astype(int)
    result = {
        "versions": {package: version(package) for package in ("numpy", "scikit-learn", "scipy")},
        "penalty": PENALTY, "features": features.tolist(), "weights": weights.tolist(), "targets": targets.tolist(),
        "predictions": predictions.tolist(), "labels": labels.tolist(), "scores": scores.tolist(),
        "fits": fits(features, targets, weights), "number_scores": number_scores(targets, predictions, weights),
        "label_scores": label_scores(labels, scores, weights),
    }
    lines = [f"  {json.dumps(name)}: {json.dumps(value, allow_nan=False)}" for name, value in result.items()]
    Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
