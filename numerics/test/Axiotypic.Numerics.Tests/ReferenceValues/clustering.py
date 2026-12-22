"""Regenerate clustering.json with uv run --locked clustering.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.cluster import hierarchy
from scipy.spatial import distance

METRICS = {
    "Euclidean": "euclidean", "SquaredEuclidean": "sqeuclidean",
    "Manhattan": "cityblock", "Chebyshev": "chebyshev",
    "Cosine": "cosine", "Correlation": "correlation",
}


def numpy_distances(x, y):
    """Compute the full rectangular matrix independently of SciPy."""
    diff = x[:, None, :] - y[None, :, :]

    def unit(a):
        return a / np.linalg.norm(a, axis=1, keepdims=True)

    cx = x - x.mean(axis=1, keepdims=True)
    cy = y - y.mean(axis=1, keepdims=True)
    return {
        "Euclidean": np.linalg.norm(diff, axis=2),
        "SquaredEuclidean": (diff**2).sum(axis=2),
        "Manhattan": np.abs(diff).sum(axis=2),
        "Chebyshev": np.abs(diff).max(axis=2),
        "Cosine": 1 - unit(x) @ unit(y).T,
        "Correlation": 1 - unit(cx) @ unit(cy).T,
    }


def distances(x, y):
    reference = numpy_distances(x, y)
    for name, metric in METRICS.items():
        cross = distance.cdist(x, y, metric)
        np.testing.assert_allclose(cross, reference[name], atol=2e-14, rtol=2e-14)
        pairs = distance.pdist(x, metric)
        yield dict(name=name, pairs=pairs, cross=reference[name].ravel(),
                   square=distance.squareform(pairs).ravel())


def reductions(x):
    for axis in (0, 1):
        yield dict(axis=axis, mean=x.mean(axis), variance=x.var(axis, ddof=1),
                   population=x.var(axis))


def linkage(name, data, method, metric="Euclidean"):
    x = np.array(data, dtype=np.float64)
    z = hierarchy.linkage(x, method=method, metric=METRICS[metric])
    # Avoid cutting exactly at a rounded height. Separate tests exercise exact ties.
    threshold = (z[0, 2] + z[-1, 2]) / 2
    if len(z) == 1:
        threshold /= 2
    counts = sorted({1, 2, 3, len(x) // 2, len(x)})
    return dict(name=f"{name}-{method}-{metric}", method=method.capitalize(),
                metric=metric, rows=len(x), x=x.ravel(), merges=z,
                leaves=hierarchy.leaves_list(z), threshold=threshold,
                byDistance=hierarchy.fcluster(z, threshold, criterion="distance"),
                byCount=[hierarchy.fcluster(z, k, criterion="maxclust") for k in counts],
                counts=counts)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(823))
    x = rng.normal(size=(8, 5))
    y = rng.uniform(-10, 10, size=(4, 5))
    cases = []
    for method in ("single", "complete", "average", "weighted", "ward"):
        for name, data in [
            ("two", [[1, 2], [-3, 4]]),
            ("uneven", [[1], [9], [23], [1.7], [1.9], [-7], [16.2]]),
            ("duplicates", [[0], [0], [4], [13], [30]]),
            ("cloud", x), ("wide", rng.normal(size=(12, 31))),
            ("larger", rng.normal(size=(45, 4))),
        ]:
            cases.append(linkage(name, data, method))
        if method != "ward":
            for metric in METRICS:
                if metric != "Euclidean":
                    cases.append(linkage("cloud", x, method, metric))

    result = dict(numpy=version("numpy"), scipy=version("scipy"),
                  rows=len(x), columns=x.shape[1], x=x.ravel(), y=y.ravel(),
                  distances=list(distances(x, y)), reductions=list(reductions(x)),
                  linkage=cases)
    # Keep each reference case on one line, including the larger matrices.
    def encode(value):
        return json.dumps(value, default=lambda array: array.tolist(), allow_nan=False)

    entries = []
    for key, value in result.items():
        encoded = encode(value)
        if isinstance(value, list):
            encoded = "[\n    " + ",\n    ".join(map(encode, value)) + "\n  ]"
        entries.append(f'  "{key}": {encoded}')
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(entries) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
