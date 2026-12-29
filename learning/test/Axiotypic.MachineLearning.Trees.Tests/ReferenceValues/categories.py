"""Write the held-out log loss of LightGBM on data with 40 categories and a yes-or-no outcome.

CategorySplitReferenceTests makes the same data in C#. Both languages draw the same uniform numbers from Philox, and the
data need only sums, products and comparisons of them. README.md gives the reasons for the data and the settings, which
we chose before the first run.
"""

import json
from importlib.metadata import version
from pathlib import Path

import lightgbm
import numpy as np

SEEDS = 30
CATEGORIES = 40
TRAINING_ROWS = {"2,000 rows": 2_000, "20,000 rows": 20_000}
HELD_OUT_ROWS = 20_000
TREES = 100
# Every setting for categories keeps its default, such as cat_smooth, cat_l2, max_cat_threshold and min_data_per_group.
PARAMETERS = {
    "objective": "binary", "learning_rate": 0.1, "num_leaves": 8, "min_data_in_leaf": 20,
    "min_sum_hessian_in_leaf": 0.001, "max_bin": 255, "min_data_in_bin": 1, "feature_pre_filter": False,
    "num_threads": 1, "deterministic": True, "verbosity": -1,
}


def make_data(seed, rows):
    """Return features and labels. The first feature is a category, and its number says nothing about its effect."""
    random = np.random.Generator(np.random.Philox(seed))
    effects = random.random((CATEGORIES, 2))
    draws = random.random((rows, 5))
    # The square makes low numbers more common: the share of the first category is 0.158, and that of the last is 0.013.
    category = np.floor(CATEGORIES * (draws[:, 0] * draws[:, 0])).astype(int)
    # In about half of the categories a higher number lowers the probability.
    number = np.where(effects[category, 1] < 0.5, 1 - draws[:, 1], draws[:, 1])
    probability = 0.1 + 0.4 * effects[category, 0] + 0.3 * number + 0.1 * draws[:, 2]
    features = np.column_stack([category.astype(float), draws[:, 1], draws[:, 2]])
    features[draws[:, 3] < 0.05, 0] = np.nan
    return features, (draws[:, 4] < probability).astype(float)


def log_loss(labels, scores):
    """Return the mean loss from the log odds."""
    return float(np.mean(np.logaddexp(0, np.where(labels == 1, -scores, scores))))


def held_out_loss(seed, rows):
    features, labels = make_data(seed, rows + HELD_OUT_ROWS)
    training = lightgbm.Dataset(features[:rows], labels[:rows], categorical_feature=[0])
    model = lightgbm.train(PARAMETERS | {"seed": seed}, training, TREES)
    return log_loss(labels[rows:], model.predict(features[rows:], raw_score=True))


def main():
    # Some rows of the first seed, to show that both languages make the same.
    first = np.column_stack(make_data(0, 40)).tolist()
    result = {
        "versions": {package: version(package) for package in ("lightgbm", "numpy")},
        "first_rows": [[None if np.isnan(value) else value for value in row] for row in first],
        "held_out_log_loss": [{"name": name, "log_loss": [held_out_loss(seed, rows) for seed in range(SEEDS)]}
                              for name, rows in TRAINING_ROWS.items()],
    }
    lines = [f"  {json.dumps(name)}: {json.dumps(value, allow_nan=False)}" for name, value in result.items()]
    Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
