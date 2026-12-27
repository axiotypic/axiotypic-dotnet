"""Write exact scores for yes-or-no predictions, checked against scikit-learn.

Every score is a double, and so a fraction. Each result comes from its definition: the area under the ROC curve from
every pair of a positive and a negative row, and the average precision from every positive row. Nothing is rounded until
the end, except that the logarithms have 60 digits.
"""

import json
from decimal import Context, Decimal, localcontext
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn import metrics
from sklearn.calibration import calibration_curve

ROWS = 200
GROUPS = 10


def mean(values):
    values = list(values)
    return sum(values, Fraction(0)) / len(values)


def roc_area(labels, scores):
    """Return the share of pairs in which the positive row is higher, where an equal score counts as half."""
    positives = [score for label, score in zip(labels, scores, strict=True) if label]
    negatives = [score for label, score in zip(labels, scores, strict=True) if not label]
    return mean(Fraction((a > b) + (a >= b), 2) for a in positives for b in negatives)


def precision_from(labels, scores, threshold):
    return mean(Fraction(label) for label, score in zip(labels, scores, strict=True) if score >= threshold)


def average_precision(labels, scores):
    return mean(precision_from(labels, scores, score) for label, score in zip(labels, scores, strict=True) if label)


def log_loss(labels, scores):
    with localcontext(Context(60)):
        losses = [-(Decimal(p) if label else 1 - Decimal(p)).ln() for label, p in zip(labels, scores, strict=True)]
        return float(sum(losses) / len(losses))


def case(name, labels, scores):
    area, precision = float(roc_area(labels, scores)), float(average_precision(labels, scores))
    brier = float(mean((Fraction(p) - label) ** 2 for label, p in zip(labels, scores, strict=True)))
    loss = log_loss(labels, scores)
    exact = [area, precision, brier, loss]
    peer = [metric(labels, scores) for metric in (
        metrics.roc_auc_score, metrics.average_precision_score, metrics.brier_score_loss, metrics.log_loss)]
    np.testing.assert_allclose(peer, exact, rtol=1e-13)

    # The first point of the ROC curve and the last of the other curve select no rows. The tests check the first.
    false_rates, true_rates, thresholds = metrics.roc_curve(labels, scores, drop_intermediate=False)
    precisions, recalls, ascending = metrics.precision_recall_curve(labels, scores)
    np.testing.assert_array_equal(thresholds[1:], ascending[::-1])
    result = {
        "name": name, "labels": labels, "scores": scores,
        "roc_area": area, "average_precision": precision, "brier": brier, "log_loss": loss,
        "thresholds": thresholds[1:].tolist(), "false_positive_rates": false_rates[1:].tolist(),
        "recalls": true_rates[1:].tolist(), "precisions": precisions[-2::-1].tolist(),
    }
    np.testing.assert_allclose(result["recalls"], recalls[-2::-1], rtol=1e-15)

    # scikit-learn never divides equal scores, so its groups have equal sizes only if every score is different.
    if len(thresholds) == len(scores) + 1:
        observed, predicted = calibration_curve(labels, scores, n_bins=GROUPS, strategy="quantile")
        result |= {"observed_rates": observed[::-1].tolist(), "mean_scores": predicted[::-1].tolist()}
    return result


def cases():
    """Return a rare outcome with different scores, then the same rows with scores of two decimals, often equal."""
    generator = np.random.default_rng(445)
    logits = generator.normal(-2.5, 1.5, ROWS)
    probabilities = 1 / (1 + np.exp(-logits))
    labels = (generator.random(ROWS) < probabilities).astype(int).tolist()
    yield "different scores", labels, probabilities.tolist()
    # No probability may round to 0 or 1, because scikit-learn moves those before it takes the logarithm.
    yield "equal scores", labels, np.clip(probabilities.round(2), 0.01, 0.99).tolist()


def main():
    rows = [json.dumps(case(*rows), allow_nan=False) for rows in cases()]
    versions = json.dumps({package: version(package) for package in ("numpy", "scikit-learn", "scipy")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "cases": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
