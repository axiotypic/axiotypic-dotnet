"""Write exact k-means fits from given first centers to small problems.

Every input is a double, and so a fraction. The script follows Lloyd's algorithm with fractions and compares every row
with every center, so neither a distance nor a tie is rounded. scikit-learn starts from the same centers and must reach
the same clusters.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn.cluster import KMeans


def closest(row, centers):
    """Return the first of the closest centers and the squared distance to it."""
    squares = [sum((a - b) ** 2 for a, b in zip(row, center, strict=True)) for center in centers]
    return squares.index(min(squares)), min(squares)


def exact_fit(rows, centers):
    """Repeat the two steps until no row changes its cluster. Return the clusters, centers, sum and iterations."""
    labels = None
    iterations = 0
    while True:
        iterations += 1
        found = [closest(row, centers) for row in rows]
        previous, labels = labels, [label for label, _ in found]
        if labels == previous:
            return labels, centers, sum(square for _, square in found), iterations
        groups = [[row for row, label in zip(rows, labels, strict=True) if label == k] for k in range(len(centers))]
        assert all(groups), "The reference does not define what happens to an empty cluster."
        centers = [[sum(column) / len(group) for column in zip(*group, strict=True)] for group in groups]


def problems():
    """Yield a name, rows and the first centers. The seed only fixes the example data."""
    rng = np.random.default_rng(45)

    def groups(rows, columns, clusters, spread):
        middles = rng.uniform(-10, 10, (clusters, columns))
        return (middles[rng.integers(0, clusters, rows)] + rng.normal(0, spread, (rows, columns))).round(3)

    x = groups(60, 2, 4, 1.0)
    yield "clear groups in two columns", x, x[:4]
    x = rng.uniform(0, 1, (80, 3)).round(3)
    yield "rows without groups", x, x[:5]
    x = groups(90, 20, 9, 6.0)
    yield "more than sixteen columns and eight clusters", x, x[:9]
    x = 2.0**40 + rng.integers(0, 16, (50, 2)).astype(float)
    yield "small differences between large values", x, x[:3]
    x = np.repeat(groups(12, 3, 3, 2.0), 4, axis=0)
    yield "every row four times", x, x[::16]


def case(name, x, first):
    rows = [[Fraction(value) for value in row] for row in x.tolist()]
    labels, centers, total, iterations = exact_fit(rows, [[Fraction(value) for value in row] for row in first.tolist()])
    # Large offsets would cost scikit-learn some digits, so give it the differences from the first row.
    peer = KMeans(len(first), init=first - x[0], n_init=1, max_iter=1000, tol=0, algorithm="lloyd").fit(x - x[0])
    assert peer.labels_.tolist() == labels
    np.testing.assert_allclose(peer.inertia_, float(total), rtol=1e-10)
    return {
        "name": name, "columns": x.shape[1], "values": x.ravel().tolist(), "first_centers": first.ravel().tolist(),
        "labels": labels, "centers": [float(value) for center in centers for value in center],
        "sum": float(total), "iterations": iterations,
    }


def main():
    rows = [json.dumps(case(*problem), allow_nan=False) for problem in problems()]
    versions = json.dumps({package: version(package) for package in ("numpy", "scikit-learn")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "problems": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
