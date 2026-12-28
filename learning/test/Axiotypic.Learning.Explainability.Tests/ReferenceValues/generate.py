"""Write exact, marginal explanations from Python SHAP. Only this generator needs Python."""

import argparse
import json
from pathlib import Path

import numpy as np
import shap


def rounded(values):
    # Round Python floats once, after all the calculations.
    return [round(float(value), 12) for value in values]


def example(name, score, background, queries, groups=None):
    reference = np.asarray(background, dtype=np.float64)
    rows = np.asarray(queries, dtype=np.float64)
    if groups is None:
        groups = [[i] for i in range(reference.shape[1])]

    # Python sees one column per player. In the grouped case the first column is the category
    # and the third is its complement. Reconstruct both indicators after masking the category.
    first = [group[0] for group in groups]

    def expand(x):
        if len(groups) == reference.shape[1]:
            return x
        return np.column_stack((x[:, 0], x[:, 1], 1 - x[:, 0], x[:, 2]))

    np.testing.assert_array_equal(expand(reference[:, first]), reference)
    np.testing.assert_array_equal(expand(rows[:, first]), rows)
    masker = shap.maskers.Independent(reference[:, first], max_samples=len(reference))
    np.testing.assert_array_equal(masker.data, reference[:, first])
    explainer = shap.ExactExplainer(lambda x: score(expand(x)), masker, link=shap.links.identity)
    result = explainer(rows[:, first], max_evals=2 ** len(groups))
    np.testing.assert_allclose(result.base_values, score(reference).mean(), rtol=0, atol=5e-14)
    np.testing.assert_allclose(result.base_values + result.values.sum(axis=1), score(rows), rtol=0, atol=5e-14)
    return {
        "name": name,
        "reference": reference.tolist(),
        "rows": rows.tolist(),
        "groups": groups,
        "baseValue": rounded(result.base_values)[0],
        "predictions": rounded(score(rows)),
        "values": [rounded(row) for row in result.values],
    }


def linear(x):
    return 5 + 2 * x[:, 0] - 3 * x[:, 1]


def product(x):
    return x[:, 0] * x[:, 1] * x[:, 2]


def grouped(x):
    a, y, b, z = x.T
    return a * y * z + b * (y - 2 * z) + 3 * a * b


def probability(x):
    score = -0.45 + 0.3 * x[:, 0] - 0.7 * x[:, 1] + 0.55 * x[:, 2]
    return 1 / (1 + np.exp(-score))


def generate():
    # 105 rows also exercise the choice to keep more than the masker's default 100.
    grid = [[x / 2, y / 2, z] for x in range(-3, 4) for y in range(-2, 3) for z in range(-1, 2)]
    return {
        "versions": {"shap": shap.__version__, "numpy": np.__version__},
        "cases": [
            example("linear", linear, [[0, 0], [2, 2]], [[4, 0], [1, 2]]),
            example("product", product, [[0, 0, 0]], [[1, 1, 1], [2, -1, 0.5]]),
            example(
                "grouped",
                grouped,
                [[1, 2, 0, -1], [0, -1, 1, 2], [0, 0.5, 1, 1], [1, 1, 0, 0], [1, 0, 0, -1]],
                [[0, 1, 1, 0.5], [1, -0.5, 0, 2]],
                [[0, 2], [1], [3]],
            ),
            example("probability", probability, grid, [[1.75, 0.25, -1.5], [-1, 0, 1]]),
        ],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Compare without rewriting the file.")
    args = parser.parse_args()
    path = Path(__file__).with_name("exact.json")
    data = generate()
    if args.check:
        if json.loads(path.read_text(encoding="utf-8")) != data:
            raise SystemExit("The exact SHAP references have changed.")
        print("All reference inputs and results match.")
    else:
        path.write_text(json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8")
