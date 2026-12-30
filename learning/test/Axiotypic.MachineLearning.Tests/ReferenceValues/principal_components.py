"""Write principal components for made-up data, checked against scikit-learn.

Every number in the data is a double, which mpmath holds exactly. The script forms the covariance matrix with 50 digits
and finds its eigenvectors. The library decomposes the centered rows instead, so the two share no method.

An axis can point either way, and equal variances allow any axes in their plane. So the file holds the matrix that
projects a centered row onto the kept axes, and the rows that it gives. Both are the same for each choice, because the
problem with equal variances keeps both of those components.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import eigsy, matrix, mp, mpf
from scipy.linalg import hadamard
from sklearn.decomposition import PCA
from sklearn.model_selection import KFold

mp.dps = 50


def problems():
    """Yield a name, the training rows, some new rows, the number of components and the number of folds."""
    rng = np.random.default_rng(1494)

    def rows(count, columns, sources=2):
        """Return rows that vary mostly in a few directions."""
        shared = rng.normal(size=(count, sources)) @ rng.normal(size=(sources, columns)) * 2
        return (shared + rng.normal(size=(count, columns)) * 0.5).round(2)

    x = rows(33, 5)
    yield "more rows than columns", x[:30], x[30:], 2, 5
    x = rows(9, 10)
    yield "more columns than rows", x[:6], x[6:], 3, 3
    x = (rows(28, 6) * 10.0 ** np.arange(-3, 3)).round(6)
    yield "columns on different scales", x[:25], x[25:], 3, 5
    x = rows(23, 3) + [2000, 0, 1e9]
    yield "columns with large offsets", x[:20], x[20:], 2, 4
    x = rows(27, 5)
    x[:, 1], x[:, 4] = 7, -2 * x[:, 0]
    yield "a constant column and a multiple of another", x[:24], x[24:], 3, 4
    # The columns before the rotation are at right angles, with variances of 9, 4, 4 and 1. Each value is a multiple of
    # one half, so nothing rounds. Leaving out rows would make the variances differ, so there are no folds.
    x = hadamard(8)[:, 1:5] * [3.0, 2.0, 2.0, 1.0] @ (hadamard(4) / 2)
    yield "two equal variances", x, np.array([[1.0, 2.0, 3.0, 4.0], [-5.0, 0.5, 0.0, 2.0]]), 3, 0


def fit(x, count):
    """Return the means, the variances from largest to smallest and the matrix that projects a centered row."""
    n, p = x.shape
    values = x.tolist()
    means = [sum(mpf(row[j]) for row in values) / n for j in range(p)]
    centered = matrix([[mpf(row[j]) - means[j] for j in range(p)] for row in values])
    variances, vectors = eigsy(centered.T * centered / n)
    kept = vectors[:, p - count:]
    return means, list(variances)[::-1], kept * kept.T


def reconstruct(x, means, projector):
    p = len(means)
    result = []
    for row in x.tolist():
        centered = matrix([[mpf(row[j]) - means[j] for j in range(p)]]) * projector
        result.append([float(means[j] + centered[j]) for j in range(p)])
    return result


def check(x, new, count, variances, projector, reconstruction):
    """Compare with scikit-learn, which divides by one row fewer.

    It centers the rows on rounded means, which can move a result by the gap between doubles of the size of the data.
    """
    peer = PCA(count, svd_solver="full").fit(x)
    n = len(x)
    scale = np.abs(x - x.mean(axis=0)).max()
    np.testing.assert_allclose(peer.explained_variance_ * (n - 1) / n, np.array(variances[:count], float), rtol=1e-10)
    np.testing.assert_allclose(peer.components_.T @ peer.components_, projector, atol=1e-9)
    np.testing.assert_allclose(peer.inverse_transform(peer.transform(new)), reconstruction,
                               atol=1e-9 * scale + np.spacing(np.abs(x).max()), rtol=1e-15)


def case(name, x, new, count, folds):
    means, variances, projector = fit(x, count)
    # The kept axes must not depend on rounding, so the last kept variance has to be clearly above the next one.
    assert count == x.shape[1] or variances[count] < variances[count - 1] * mpf("0.9"), name
    flat = [[float(projector[i, j]) for j in range(len(means))] for i in range(len(means))]
    reconstruction = reconstruct(new, means, projector)
    check(x, new, count, variances, flat, reconstruction)
    held_out = np.empty(x.shape)
    if folds:
        for train, test in KFold(folds).split(x):
            fold_means, fold_variances, fold_projector = fit(x[train], count)
            assert fold_variances[count] < fold_variances[count - 1] * mpf("0.9"), name
            held_out[test] = reconstruct(x[test], fold_means, fold_projector)
            check(x[train], x[test], count, fold_variances, np.array(fold_projector.tolist(), float), held_out[test])
    return {
        "name": name, "rows": x.shape[0], "columns": x.shape[1], "components": count, "features": x.ravel().tolist(),
        "new_rows": new.ravel().tolist(), "means": [float(m) for m in means],
        "variances": [float(v) for v in variances[:count]], "total_variance": float(sum(variances)),
        "projector": np.ravel(flat).tolist(), "reconstruction": np.ravel(reconstruction).tolist(),
        "folds": folds, "held_out": held_out.ravel().tolist() if folds else [],
    }


def main():
    rows = [json.dumps(case(*problem), allow_nan=False) for problem in problems()]
    versions = json.dumps({package: version(package) for package in ("mpmath", "numpy", "scikit-learn", "scipy")})
    Path(__file__).with_suffix(".json").write_text(
        f'{{\n  "versions": {versions},\n  "problems": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
