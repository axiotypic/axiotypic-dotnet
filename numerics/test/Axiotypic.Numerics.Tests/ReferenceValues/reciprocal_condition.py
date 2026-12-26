"""Regenerate reciprocal_condition.json with uv run --locked reciprocal_condition.py."""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.linalg import lapack


def exact(a):
    """Return 1 / (|A| |A^-1|) in the 1-norm for the stored doubles, with one rounding at the end."""
    n = len(a)
    entries = [[Fraction(value) for value in row] for row in a.tolist()]
    scale = max(value.denominator for row in entries for value in row)
    rows = [[int(value * scale) for value in row] + [int(i == j) for j in range(n)]
            for i, row in enumerate(entries)]

    # Eliminate above and below each pivot in whole numbers. Every division is exact. The right half ends as the
    # inverse times the last pivot, which is the determinant or its negative.
    previous = 1
    for k in range(n):
        pivot = next((i for i in range(k, n) if rows[i][k] != 0), None)
        if pivot is None:
            return 0.0
        rows[k], rows[pivot] = rows[pivot], rows[k]
        top = rows[k]
        for i in range(n):
            if i != k:
                row = rows[i]
                rows[i] = [(top[k] * x - row[k] * y) // previous for x, y in zip(row, top, strict=True)]
        previous = top[k]

    inverse = max(sum(abs(row[n + j]) for row in rows) for j in range(n))
    norm = max(sum(abs(row[j]) for row in entries) for j in range(n))
    return float(abs(previous) / (norm * scale * inverse))


def case(name, a, positive_definite=False):
    a = np.array(a, dtype=np.float64)
    norm = np.abs(a).sum(axis=0).max()
    result = dict(name=name, n=len(a), a=a.ravel().tolist(), exact=exact(a))
    factors, _, info = lapack.dgetrf(a)
    assert info >= 0
    result["lu"] = lapack.dgecon(factors, norm, norm="1")[0]
    if positive_definite:
        assert np.array_equal(a, a.T)
        factor, info = lapack.dpotrf(a, lower=1)
        assert info == 0
        result["cholesky"] = lapack.dpocon(factor, norm, uplo="L")[0]
    return result


def hilbert(n):
    return [[1 / (i + j + 1) for j in range(n)] for i in range(n)]


def growth(n, above):
    """Return a matrix whose U has 1 on its diagonal, the given value above it and 2^i in its last column."""
    lower = np.eye(n) - np.tril(np.ones((n, n)), -1)
    upper = np.eye(n) + np.diag(np.full(n - 1, above), 1)
    upper[:, -1] = 0
    a = lower @ upper
    a[:, -1] = 1
    a[-2:, -1] += [above, -above]
    return a


def general(rng):
    yield case("scalar", [[-7]])
    yield case("diagonal", np.diag([4, -0.25, 1, 1e-6]))
    yield case("scaled-columns", [[1, 0, 0], [1, 1e-20, 0], [0, 1e-20, 1]])
    yield case("singular", [[1, 2, 3], [4, 5, 6], [7, 8, 9]])
    yield case("triangular", np.triu(-np.ones((30, 30)), 1) + np.eye(30))

    # Leaving out one part of the method gives a larger result. These need the vector with alternating signs, and
    # then a second, third and fourth column of the inverse.
    yield case("alternating", [[3, 1], [0, 3]])
    yield case("second-column", [[-4, -2], [0, -3]])
    yield case("third-column", [[3, 2, -3, -4], [4, -1, 3, 0], [3, 2, 3, 3], [4, -1, 0, -2]])
    yield case("fourth-column", [[2, 0, -1, -3, -3, -4, -1, -1], [-1, -2, 3, 0, -2, -3, 2, -3],
                                 [-2, -3, 0, 1, -1, -3, -1, 3], [4, 4, 0, 2, -1, -4, -1, -4],
                                 [-2, -2, -4, 2, 3, -4, 1, 0], [3, 3, 3, 3, 4, 4, 3, 3],
                                 [-2, 0, -2, -1, -4, 1, 1, 3], [-4, 1, 0, 1, -1, 1, 3, 0]])
    for n in (2, 3, 5, 17, 80):
        yield case(f"random-{n}", rng.integers(-9, 10, size=(n, n)))

    # Rounding ruins the solves with these factors unless the sums run in a certain order. The first needs it for L and
    # the second for U.
    yield case("growth-lower", growth(64, 0))
    yield case("growth-upper", growth(40, 0.25))


def positive_definite(rng):
    yield case("scalar", [[7]], True)
    for n in (2, 5, 8, 10, 12):
        yield case(f"hilbert-{n}", hilbert(n), True)
    for n in (3, 17, 80):
        x = rng.integers(-3, 4, size=(n, n))
        yield case(f"random-{n}", x.T @ x + np.eye(n), True)


def missed():
    """Return a matrix that almost sends (1, 0, -2, 0, 1) to zero, which no step from its Cholesky factor shows."""
    t = 2.0**-40
    return case("missed", [[2 + t, 0, 1, 0, 0], [0, 2.99, 0, 0, 0], [1, 0, 1 + t, 0, 1], [0, 0, 0, 2.99, 0],
                           [0, 0, 1, 0, 2 + t]], True)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(674))
    result = dict(numpy=version("numpy"), scipy=version("scipy"),
                  general=list(general(rng)), positive_definite=list(positive_definite(rng)),
                  missed=[missed()])
    lines = []
    for key, value in result.items():
        if isinstance(value, list):
            encoded = "[\n    " + ",\n    ".join(json.dumps(item, allow_nan=False) for item in value) + "\n  ]"
        else:
            encoded = json.dumps(value)
        lines.append(f'  "{key}": {encoded}')
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
