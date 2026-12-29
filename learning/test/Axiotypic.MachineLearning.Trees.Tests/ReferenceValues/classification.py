"""Write what LightGBM gives for a rare yes-or-no outcome: small trees, held-out scores and the end of early stopping.

BoostedTreesClassificationReferenceTests makes the same data in C#. Both languages draw the same uniform numbers from
Philox, and the data need only comparisons of them.
"""

import json
from importlib.metadata import version
from pathlib import Path

import lightgbm
import numpy as np

SEEDS = 30
TRAINING_ROWS = 50_000
HELD_OUT_ROWS = 100_000
ROWS_PER_POSITIVE = 1_000
TREES = 60
DEFAULTS = {
    "objective": "binary", "learning_rate": 0.1, "num_leaves": 8, "min_data_in_leaf": 100,
    "min_sum_hessian_in_leaf": 0.001, "lambda_l2": 1, "max_bin": 255, "min_data_in_bin": 1, "feature_pre_filter": False,
    "num_threads": 1, "deterministic": True, "verbosity": -1,
}
SAMPLES = {"bagging_fraction": 0.8, "bagging_freq": 1, "feature_fraction": 0.8}


def make_data(seed, rows, rows_per_positive):
    """Return features and labels. The first of every so many rows is positive, and has other features than the rest."""
    draws = np.random.Generator(np.random.Philox(seed)).random((rows, 18))
    positive = np.arange(rows) % rows_per_positive == 0
    turned = np.where(draws[:, 15] > 0.5, draws[:, 12:15].max(axis=1), draws[:, 12:15].min(axis=1))
    features = np.column_stack([
        np.where(positive, draws[:, 0:6].max(axis=1), draws[:, 0]),
        np.where(positive, draws[:, 6:9].max(axis=1), draws[:, 6]),
        np.where(positive, draws[:, 9:12].min(axis=1), draws[:, 9]),
        # For a positive row, the next column says which way this one is moved.
        np.where(positive, turned, draws[:, 12]),
        draws[:, 15],
        draws[:, 16],
    ])
    features[draws[:, 17] < 0.125, 1] = np.nan
    return features, positive.astype(float)


def average_precision(labels, scores):
    """Return the sum over thresholds of the precision times the increase in recall. Equal scores share a threshold."""
    order = np.argsort(-scores, kind="stable")
    last = np.append(np.flatnonzero(np.diff(scores[order])), labels.size - 1)
    found = np.cumsum(labels[order])[last]
    return float(np.sum(found / (last + 1) * np.diff(found, prepend=0)) / found[-1])


def log_loss(labels, scores):
    """Return the mean loss from the log odds."""
    return float(np.mean(np.logaddexp(0, np.where(labels == 1, -scores, scores))))


def held_out_scores(seed, sampled):
    features, labels = make_data(seed, TRAINING_ROWS + HELD_OUT_ROWS, ROWS_PER_POSITIVE)
    parameters = DEFAULTS | {"seed": seed} | (SAMPLES if sampled else {})
    model = lightgbm.train(parameters, lightgbm.Dataset(features[:TRAINING_ROWS], labels[:TRAINING_ROWS]), TREES)
    scores = model.predict(features[TRAINING_ROWS:], raw_score=True)
    return average_precision(labels[TRAINING_ROWS:], scores), log_loss(labels[TRAINING_ROWS:], scores)


def small_tree(weights=None, **parameters):
    features, labels = np.array([[1.0], [2.0], [3.0], [4.0]]), np.array([0.0, 0.0, 1.0, 1.0])
    limits = DEFAULTS | {"learning_rate": 1, "num_leaves": 2, "min_data_in_leaf": 1, "lambda_l2": 0}
    model = lightgbm.train(limits | parameters, lightgbm.Dataset(features, labels, weight=weights), 1)
    return {"log_odds": model.predict(features, raw_score=True).tolist(),
            "probabilities": model.predict(features).tolist()}


def early_stopping(seed):
    """Watch two scores with a patience of 10. LightGBM stops when either runs out."""
    features, labels = make_data(seed, 4_000, 20)
    training = lightgbm.Dataset(features[:2_000], labels[:2_000])
    held_out = lightgbm.Dataset(features[2_000:], labels[2_000:], reference=training)
    history = {}
    model = lightgbm.train(
        DEFAULTS | {"min_data_in_leaf": 20, "metric": ["binary_logloss", "average_precision"]}, training, 500,
        valid_sets=[held_out],
        callbacks=[lightgbm.early_stopping(10, verbose=False), lightgbm.record_evaluation(history)])
    scores = history["valid_0"]
    return {"log_loss": scores["binary_logloss"], "average_precision": scores["average_precision"],
            "best_trees": model.best_iteration}


def main():
    features, _ = make_data(0, 1_001, ROWS_PER_POSITIVE)
    held_out = []
    for name in ("all rows", "samples"):
        scores = [held_out_scores(seed, name == "samples") for seed in range(SEEDS)]
        held_out.append({"name": name, "average_precision": [pair[0] for pair in scores],
                         "log_loss": [pair[1] for pair in scores]})
    result = {
        "versions": {package: version(package) for package in ("lightgbm", "numpy")},
        "small_trees": {
            "no penalty": small_tree(),
            "L2 penalty 1": small_tree(lambda_l2=1),
            "L1 penalty 0.25": small_tree(lambda_l1=0.25),
            "positive weight 3": small_tree(weights=[1, 1, 3, 3]),
        },
        # The first seed's last positive row and the row before it, to show that both languages make the same.
        "last_rows": [[None if np.isnan(value) else value for value in row] for row in features[-2:].tolist()],
        "held_out_scores": held_out,
        "early_stopping": [early_stopping(seed) for seed in range(8)],
    }
    lines = [f"  {json.dumps(name)}: {json.dumps(value, allow_nan=False)}" for name, value in result.items()]
    Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
