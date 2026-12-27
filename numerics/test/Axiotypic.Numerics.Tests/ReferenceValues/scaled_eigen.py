"""Write scaled_eigen.json with uv run --locked scaled_eigen.py.

Each matrix holds whole numbers, times a power of two for each row and the same one for its column, so a test can build
it exactly. mpmath calculates the eigenvalues with at least 60 digits more than the scales span. LAPACK would not do,
because its error in a small eigenvalue is relative to the largest one. The script stops if the residuals or the
products of the eigenvectors are larger than the digits allow.
"""

from importlib.metadata import version

import numpy as np
from least_squares import write
from mpmath import eigsy, eye, fabs, ldexp, matrix, mnorm, mp, mpf, sqrt


def case(name, integers, exponents=None):
    n = len(integers)
    assert np.array_equal(integers, integers.T) and np.max(np.abs(integers)) < 2**53
    exponents = np.zeros(n, dtype=int) if exponents is None else exponents
    # A decimal digit is worth 3.3 powers of two, and each entry has two of the scales.
    mp.dps = 60 + int(4 * np.ptp(exponents) / 3.3)
    a = matrix([[ldexp(int(integers[i, j]), int(exponents[i] + exponents[j])) for j in range(n)] for i in range(n)])
    values, vectors = eigsy(a)
    # Each variable that is always zero gives an eigenvalue of zero. The others are not zero.
    used = [i for i in range(n) if integers[i, i] != 0]
    sizes = sorted(fabs(value) for value in values)
    smallest = sizes[n - len(used)]
    assert all(size < smallest * mpf(10) ** -30 for size in sizes[:n - len(used)])
    residual = a * vectors
    for i in range(n):
        for j in range(n):
            residual[i, j] -= vectors[i, j] * values[j]
    assert mnorm(residual, 1) < smallest * mpf(10) ** -30
    assert mnorm(vectors.T * vectors - eye(n), 1) < mpf(10) ** -50
    # How far errors can grow, once each variable has the same scale.
    unit = matrix([[mpf(int(integers[i, j])) / sqrt(abs(int(integers[i, i])) * abs(int(integers[j, j]))) for j in used]
                   for i in used])
    scaled = sorted(fabs(value) for value in eigsy(unit, eigvals_only=True))
    condition = float(scaled[-1] / scaled[0])
    ordered = sorted(0.0 if fabs(value) < smallest else float(value) for value in values)
    print(f"{name}: condition {condition:.3g}, digits {mp.dps}, eigenvalues {ordered[0]:.3g} to {ordered[-1]:.3g}")
    return dict(name=name, order=n, matrix=integers, exponents=exponents, condition=condition, values=ordered)


def covariance(rng, n):
    """Return the products of 3n rows of whole numbers."""
    rows = rng.integers(-9, 10, (3 * n, n))
    return rows.T @ rows


def cases():
    rng = np.random.Generator(np.random.PCG64DXSM(11006))
    n = 32
    products = covariance(rng, n)
    yield case("same-units", products)
    yield case("mixed-units", products, rng.integers(-8, 9, n))
    signs = rng.integers(-40, 41, (n, n))
    signs = np.tril(signs, -1) + np.tril(signs, -1).T + np.diag(rng.choice([-1, 1], n) * rng.integers(1000, 2000, n))
    yield case("indefinite-in-mixed-units", signs, rng.integers(-8, 9, n))
    # The variables of the two blocks take turns.
    block = np.arange(n) % 2
    yield case("independent-blocks", products * np.equal.outer(block, block), np.where(block == 0, 0, -60))
    absent = products.copy()
    absent[::5] = 0
    absent[:, ::5] = 0
    yield case("variables-that-are-zero", absent, rng.integers(-8, 9, n))
    # A reflection must combine large variables with small ones here, so rounding errors can hide the small eigenvalues.
    yield case("two-units", products, np.where(rng.permutation(n) < n // 2, 0, 20))
    yield case("one-small-variable", products, np.where(np.arange(n) == 7, -20, 0))
    yield case("units-far-apart", products, rng.integers(-100, 101, n))
    # Products of the entries of the second block would underflow.
    yield case("independent-blocks-far-apart", products * np.equal.outer(block, block),
               np.where(block == 0, 0, -300))
    # Already tridiagonal. The common form of the implicit QL sweep loses more than half the digits of an eigenvalue.
    neighbors = [39, -35, -38, 40, -24, -32, 3, 27, -48, -28, -35, -18, 42, 38, 40]
    exponents = [-28, -27, -11, -7, -5, -3, -2, -1, 0, 2, 3, 6, 10, 11, 16, 29]
    tridiagonal = 100 * np.eye(16, dtype=int) + np.diag(neighbors, 1) + np.diag(neighbors, -1)
    yield case("neighbors-in-mixed-units", tridiagonal, np.array(exponents))


if __name__ == "__main__":
    write("scaled_eigen.json", cases(), mpmath=version("mpmath"))
