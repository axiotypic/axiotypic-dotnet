"""Write the held-out errors of LightGBM on made-up data with groups, and its predictions for one small tree.

BoostedTreesReferenceTests makes the same data in C#. Both languages draw the same uniform numbers from Philox, and the
data need only sums and products of them.
"""

import json
from importlib.metadata import version
from pathlib import Path

import lightgbm
import numpy as np

SEEDS = 30
GROUPS = 54
TRAINING_GROUPS = 40
ROWS_PER_GROUP = 4
COLUMNS = 8
DEFAULTS = {
    "learning_rate": 0.05, "num_leaves": 8, "min_data_in_leaf": 10, "min_sum_hessian_in_leaf": 0, "max_bin": 255,
    "min_data_in_bin": 1, "feature_pre_filter": False, "num_threads": 1, "deterministic": True, "verbosity": -1,
}
SAMPLES = {"bagging_fraction": 0.8, "bagging_freq": 1, "feature_fraction": 0.8}


def make_data(seed):
    """Return features and targets. The rows of a group share three features and part of the target."""
    random = np.random.Generator(np.random.Philox(seed))
    features, targets = [], []
    for _ in range(GROUPS):
        shared = [random.random() for _ in range(3)]
        effect = random.random() + random.random() + random.random() - 1.5
        for _ in range(ROWS_PER_GROUP):
            row = shared + [random.random() for _ in range(COLUMNS - 3)]
            noise = random.random() + random.random() + random.random() - 1.5
            if random.random() < 0.05:
                noise *= 12
            target = 4 * row[0] + (3 if row[1] > 0.6 else 0) + 2 * row[3] * row[4] + effect + noise
            if random.random() < 0.125:
                row[3] = float("nan")
            features.append(row)
            targets.append(target)
    return np.array(features), np.array(targets)


def huber_threshold(targets):
    return 1.345 * 1.4826 * float(np.median(np.abs(targets - np.median(targets))))


def held_out_error(seed, loss, sampled):
    features, targets = make_data(seed)
    count = TRAINING_GROUPS * ROWS_PER_GROUP
    parameters = DEFAULTS | {"objective": loss, "seed": seed} | (SAMPLES if sampled else {})
    if loss == "huber":
        parameters["alpha"] = huber_threshold(targets[:count])
    model = lightgbm.train(parameters, lightgbm.Dataset(features[:count], targets[:count]), 200)
    return float(np.mean(np.abs(targets[count:] - model.predict(features[count:]))))


def small_tree(**parameters):
    features, targets = np.array([[1.0], [2.0], [3.0], [4.0]]), np.array([0.0, 0.0, 10.0, 10.0])
    limits = DEFAULTS | {"learning_rate": 1, "num_leaves": 2, "min_data_in_leaf": 1}
    model = lightgbm.train(limits | parameters, lightgbm.Dataset(features, targets), 1)
    low, _, _, high = model.predict(features).tolist()
    return {"low": low, "high": high}


def main():
    features, targets = make_data(0)
    result = {
        "versions": {package: version(package) for package in ("lightgbm", "numpy")},
        "small_trees": {
            "squared": small_tree(objective="regression"),
            "squared, L2 penalty 2": small_tree(objective="regression", lambda_l2=2),
            "squared, L1 penalty 2": small_tree(objective="regression", lambda_l1=2),
            "huber, threshold 1": small_tree(objective="huber", alpha=1),
            "absolute": small_tree(objective="regression_l1"),
        },
        # The first seed's data, to show that both languages make the same.
        "last_row": [None if np.isnan(value) else value for value in features[-1].tolist()],
        "last_target": float(targets[-1]),
        "held_out_errors": [
            {"name": f"{loss}, {'samples' if sampled else 'all rows'}",
             "errors": [held_out_error(seed, loss, sampled) for seed in range(SEEDS)]}
            for loss, sampled in (("regression", False), ("huber", False), ("huber", True), ("regression_l1", True))
        ],
    }
    lines = [f"  {json.dumps(name)}: {json.dumps(value, allow_nan=False)}" for name, value in result.items()]
    Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
