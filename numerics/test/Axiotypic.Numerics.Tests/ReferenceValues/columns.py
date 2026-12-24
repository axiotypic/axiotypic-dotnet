"""Writes the results that ColumnStatisticsReferenceTests compares with.

pandas gives the covariance and correlation matrices. SciPy gives each partial correlation from its definition. It
regresses the two columns on the others, with an intercept, and correlates what is left of them. Run
`uv run --locked columns.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
import pandas as pd
from scipy import linalg, stats


def tables():
    rng = np.random.default_rng(20261224)
    x = rng.normal(0, 1, (400, 6))
    mixed = x @ rng.normal(0, 1, (6, 6))
    yield "independent", x
    yield "related", mixed
    yield "rounded", np.round(mixed)
    yield "small_whole_numbers", rng.integers(0, 4, (300, 5))
    yield "uneven_units", mixed[:, :4] * [1e-6, 1, 1e3, 1e9] + [0, 100, 0, 1e12]
    yield "heavy_tails", rng.standard_cauchy((200, 3))
    yield "nearly_dependent", np.column_stack([mixed[:, :3], mixed[:, 0] - mixed[:, 1] + 1e-3 * x[:, 0]])
    yield "one_more_row_than_columns", rng.normal(0, 1, (9, 8))


def partial(values):
    count = values.shape[1]
    result = np.eye(count)
    # Centering first keeps the size of the values out of the regression.
    values = (values - values.mean(0)) / values.std(0)
    for i in range(count):
        for j in range(i):
            others = np.column_stack([np.ones(len(values)), np.delete(values, [i, j], axis=1)])
            pair = values[:, [i, j]]
            left = pair - others @ linalg.lstsq(others, pair)[0]
            result[i, j] = result[j, i] = stats.pearsonr(left[:, 0], left[:, 1]).statistic
    return result


def entry(name, values):
    frame = pd.DataFrame(values).astype(float)
    ranks = frame.rank().to_numpy()
    results = {
        "covariance": frame.cov(),
        "pearson": frame.corr(),
        "spearman": frame.corr(method="spearman"),
        "partialPearson": partial(frame.to_numpy()),
        "partialSpearman": partial(ranks),
    }
    return {
        "name": name,
        "columnCount": frame.shape[1],
        "values": frame.to_numpy().ravel().tolist(),
        **{key: np.asarray(matrix).ravel().tolist() for key, matrix in results.items()},
    }


document = {
    "versions": {package: version(package) for package in ("numpy", "pandas", "scipy")},
    "tables": [entry(name, values) for name, values in tables()],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "columns.json").write_text(text, encoding="utf-8", newline="\n")
