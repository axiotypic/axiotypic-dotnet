"""Generate spectral and minimum-norm fixtures with independent LAPACK drivers."""

from importlib.metadata import version

import numpy as np
from least_squares import write
from scipy import linalg


def check(actual, expected, tolerance=2e-12):
    scale = np.max(np.abs(expected))
    np.testing.assert_allclose(actual, expected, rtol=0, atol=tolerance * scale)


def svd_case(rng, name, matrix, tolerance=None):
    a = np.asarray(matrix, dtype=float)
    m, n = a.shape
    b = rng.standard_normal(m)
    cutoff = max(m, n) * np.finfo(float).eps if tolerance is None else tolerance
    u, s, vt = np.linalg.svd(a, full_matrices=False)
    check(linalg.svd(a, compute_uv=False, lapack_driver="gesvd"), s)
    x, _, rank, _ = linalg.lstsq(a, b, cond=cutoff, lapack_driver="gelss")
    nx, _, nrank, _ = np.linalg.lstsq(a, b, rcond=cutoff)
    inverse, irank = linalg.pinv(a, rtol=cutoff, return_rank=True)
    assert rank == nrank == irank == np.count_nonzero(s > cutoff * s[0])
    # The relative error in inverse quantities grows with the condition number.
    accuracy = 2e-8 if name == "ill-conditioned" else 2e-12
    check(x, nx, accuracy)
    check(inverse, np.linalg.pinv(a, rcond=cutoff), accuracy)
    return dict(name=name, rows=m, columns=n, matrix=a, u=u, s=s, vt=vt, response=b,
                tolerance=tolerance, rank=int(rank), solution=x, fitted=a @ x,
                residual=b - a @ x, inverse=inverse)


def svd_cases():
    rng = np.random.Generator(np.random.PCG64DXSM(11001))
    for name, matrix in (
        ("scalar", [[-7]]),
        ("zero", np.zeros((5, 3))),
        ("zero-wide", np.zeros((2, 7))),
        ("row", [[-2, 0, 1, 6]]),
        ("column", [[2], [0], [-1], [6]]),
        ("repeated", [[0, 3, 0], [-3, 0, 0], [0, 0, 1], [0, 0, 0]]),
        ("null-columns", [[0, 3, 0], [0, 4, 0], [0, 1, 0]]),
        ("proportional", [[1, 2], [2, 4], [3, 6]]),
        ("underdetermined", [[1, 0, 1], [0, 1, 1]]),
        ("rank-one-wide", np.outer([1, 3, -7], [1, -2, 3, 4, -5])),
        ("below-default-cutoff", np.diag([4., 1., 1.e-16])),
        ("large", 1.e180 * rng.normal(size=(6, 3))),
        ("small", 1.e-180 * rng.normal(size=(3, 6))),
    ):
        yield svd_case(rng, name, matrix)
    for m, n in [(2, 2), (9, 9), (17, 6), (5, 19), (32, 8), (8, 32), (13, 14), (64, 3)]:
        yield svd_case(rng, f"random-{m}-{n}", rng.standard_normal((m, n)))
    a = rng.normal(size=(11, 3)) @ rng.normal(size=(3, 7))
    yield svd_case(rng, "rank-three", a)
    yield svd_case(rng, "rank-three-wide", a.T)
    left, _ = np.linalg.qr(rng.normal(size=(9, 4)))
    right, _ = np.linalg.qr(rng.normal(size=(4, 4)))
    yield svd_case(rng, "repeated-rotated", (left * [5, 5, 2, 2]) @ right.T)
    a = (left * [1, 1.e-2, 1.e-4, 1.e-7]) @ right.T
    yield svd_case(rng, "ill-conditioned", a)
    yield svd_case(rng, "truncated", a, 1.e-3)
    yield svd_case(rng, "truncated-wide", a.T, 1.e-3)


def eigen_cases():
    rng = np.random.Generator(np.random.PCG64DXSM(11002))
    q, _ = np.linalg.qr(rng.normal(size=(8, 8)))
    a = rng.normal(size=(7, 7))
    cases = [
        ("scalar", [[-3]]),
        ("zero", np.zeros((4, 4))),
        ("diagonal", np.diag([3, 1, -4, 0, 1])),
        ("zero-diagonal", [[0, 5], [5, 0]]),
        ("positive-definite", a.T @ a + np.eye(7)),
        ("rank-deficient", a[:, :3] @ a[:, :3].T),
        ("repeated", (q * [-5, -5, -1, 0, 3, 3, 3, 7]) @ q.T),
        ("clustered", (q * [-5, -4.99999, -1, 0, 3, 3.0001, 4, 7]) @ q.T),
        ("large", (a + a.T) * 1.e180),
        ("small", (a + a.T) * 1.e-180),
    ]
    for n in (2, 3, 9, 16, 32):
        a = rng.normal(size=(n, n))
        cases.append((f"indefinite-{n}", a + a.T))
    for name, matrix in cases:
        a = np.asarray(matrix, dtype=float)
        a = np.tril(a) + np.tril(a, -1).T
        w, v = np.linalg.eigh(a)
        check(linalg.eigh(a, eigvals_only=True, driver="evr"), w)
        yield dict(name=name, order=len(a), matrix=a, values=w, vectors=v)


if __name__ == "__main__":
    versions = dict(numpy=version("numpy"), scipy=version("scipy"))
    write("svd.json", svd_cases(), **versions)
    write("symmetric_eigen.json", eigen_cases(), **versions)
