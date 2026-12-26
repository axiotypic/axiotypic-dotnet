"""Write tall_svd.json with uv run --locked tall_svd.py.

Each matrix holds whole numbers, times a power of two for each row and column, so a test can build it exactly. mpmath
calculates every result with at least 60 digits more than the scales span. LAPACK would not do, because its error in a
small singular value is relative to the largest one. The script takes the singular values and the solution from the SVD
of a QR factor. It stops if the eigenvalues or the solution of the normal equations disagree.
"""

from importlib.metadata import version

import numpy as np
from least_squares import write
from mpmath import eigsy, ldexp, log10, lu_solve, matrix, mp, mpf, norm, qr, sqrt, svd_r


def close(actual, expected, tolerance=1e-30):
    assert abs(actual - expected) <= tolerance * abs(expected), (actual, expected)


def singular_values(a):
    """Return the left and right vectors and the singular values, largest first."""
    q, r = qr(a, mode="skinny")
    u, s, vt = svd_r(r)
    assert all(s[k] >= s[k + 1] for k in range(len(s) - 1))
    return q * u, s, vt.T


def case(rng, name, integers, columns=None, rows=None, rank=None):
    m, n = integers.shape
    rank = n if rank is None else rank
    columns = np.zeros(n, dtype=int) if columns is None else columns
    rows = np.zeros(m, dtype=int) if rows is None else rows
    response = rng.integers(-9, 10, m)
    # The normal equations square the scales, and a decimal digit is worth 3.3 powers of two.
    mp.dps = 60 + 2 * int((np.ptp(columns) + np.ptp(rows)) / 3.3)
    a = matrix([[ldexp(int(integers[i, j]), int(columns[j] + rows[i])) for j in range(n)] for i in range(m)])
    b = matrix([ldexp(int(response[i]), int(rows[i])) for i in range(m)])
    u, s, v = singular_values(a)
    gram = a.T * a
    for value, square in zip(s, sorted(eigsy(gram, eigvals_only=True), reverse=True), strict=True):
        assert value > 0 or rank < n
        if value > s[0] * mpf(10) ** -30 or rank == n:
            close(square, value**2)
    # The singular values that belong to the dependent columns are zero.
    assert all(value < s[0] * mpf(10) ** -50 for value in list(s)[rank:])
    x = v[:, :rank] * matrix([(u[:, k].T * b)[0] / s[k] for k in range(rank)])
    if rank == n:
        for actual, expected in zip(x, lu_solve(gram, a.T * b), strict=True):
            close(actual, expected)
    else:
        assert norm(gram * x - a.T * b) < norm(a.T * b) * mpf(10) ** -40
    # How far errors can grow, once each column has the same length.
    unit = a.copy()
    for j in range(n):
        length = sqrt(gram[j, j])
        for i in range(m):
            unit[i, j] /= length
    scaled = singular_values(unit)[1]
    condition = float(scaled[0] / scaled[rank - 1])
    print(f"{name}: condition {condition:.3g}, digits {mp.dps}, "
          f"singular values 1e{int(log10(s[0]))} to 1e{int(log10(s[rank - 1]))}")
    return dict(name=name, rows=m, columns=n, matrix=integers, columnExponents=columns, rowExponents=rows,
                response=response, rank=rank, condition=condition, s=[float(value) for value in list(s)[:rank]],
                solution=[float(value) for value in x], residualNorm=float(norm(b - a * x)))


def cases():
    rng = np.random.Generator(np.random.PCG64DXSM(11005))
    m, n = 256, 16
    integers = rng.integers(-9, 10, (m, n))
    yield case(rng, "whole-numbers", integers)
    yield case(rng, "columns-in-other-units", integers, columns=rng.integers(-450, 451, n))
    yield case(rng, "unequal-rows", integers, rows=rng.integers(-60, 1, m))
    yield case(rng, "both", integers, columns=rng.integers(-150, 151, n), rows=rng.integers(-60, 1, m))
    yield case(rng, "more-columns", rng.integers(-9, 10, (128, 32)))
    # An intercept, a predictor, and an indicator for each category but the first.
    category = np.concatenate([np.arange(15), rng.integers(0, 15, m - 15)])
    design = np.column_stack([np.ones(m, dtype=int), rng.integers(-50, 51, m),
                              *(np.equal(category, k).astype(int) for k in range(1, 15))])
    yield case(rng, "categories", design, rows=rng.integers(-8, 1, m))
    dependent = integers.copy()
    dependent[:, 5] = dependent[:, 1] + dependent[:, 2]
    dependent[:, 9] = -dependent[:, 0]
    yield case(rng, "dependent-columns", dependent, rank=14)
    near = integers.copy()
    near[:, 1:5] += 4096 * near[:, :1]
    lengths = np.array([0, -12, -12, -12, -12] + [0] * (n - 5))
    yield case(rng, "nearly-dependent-columns", near, columns=lengths)
    yield case(rng, "nearly-dependent-in-other-units", near, columns=rng.integers(-100, 101, n))


if __name__ == "__main__":
    write("tall_svd.json", cases(), mpmath=version("mpmath"))
