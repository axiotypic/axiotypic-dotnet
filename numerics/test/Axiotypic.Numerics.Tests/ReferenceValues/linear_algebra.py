"""Regenerate linear_algebra.json with uv run --locked linear_algebra.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import linalg


def agree(a, b):
    np.testing.assert_allclose(a, b, rtol=1e-11, atol=1e-12)


def factorizations(rng, name, matrix):
    a = np.array(matrix, dtype=np.float64)
    m, n = a.shape
    b = rng.normal(size=m)

    q, r = np.linalg.qr(a, mode="reduced")
    q2, r2 = linalg.qr(a, mode="economic")
    agree(q, q2)
    agree(r, r2)
    qp, rp, columns = linalg.qr(a, mode="economic", pivoting=True)
    agree(qp @ rp, a[:, columns])

    # SciPy returns A = L[p, :] @ U. Store the inverse permutation for A[rows, :] = L @ U.
    p, lower, upper = linalg.lu(a, p_indices=True)
    rows = np.argsort(p)
    agree(lower @ upper, a[rows, :])
    result = dict(name=name, m=m, n=n, a=a, b=b, q=q, r=r, qp=qp, rp=rp, columns=columns,
                  lower=lower, upper=upper, rows=rows)

    if m >= n:
        solution = np.linalg.lstsq(a, b, rcond=None)[0]
        agree(solution, linalg.lstsq(a, b, lapack_driver="gelsy")[0])
        if m == n:
            agree(solution, np.linalg.solve(a, b))
        result["solution"] = solution
    return result


def positive_definite(rng, n):
    x = rng.normal(size=(n + 3, n))
    a = x.T @ x + np.eye(n)
    a = (a + a.T) / 2
    b = rng.normal(size=n)
    lower = np.linalg.cholesky(a)
    agree(lower, linalg.cholesky(a, lower=True))
    solution = linalg.cho_solve((lower, True), b)
    agree(solution, np.linalg.solve(a, b))
    return dict(name=f"spd-{n}", n=n, a=a, b=b, lower=lower, solution=solution)


def triangular(rng, n):
    a = rng.uniform(-0.2, 0.2, size=(n, n))
    a[np.diag_indices(n)] += 2
    b = rng.normal(size=n)
    cases = []
    for lower in (False, True):
        for transpose in (False, True):
            for unit in (False, True):
                t = np.tril(a) if lower else np.triu(a)
                if unit:
                    np.fill_diagonal(t, 1)
                solution = linalg.solve_triangular(a, b, lower=lower, trans=int(transpose),
                                                   unit_diagonal=unit)
                agree(solution, np.linalg.solve(t.T if transpose else t, b))
                cases.append(dict(lower=lower, transpose=transpose, unit=unit, solution=solution))
    return dict(name=f"triangular-{n}", n=n, a=a, b=b, cases=cases)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(9214))
    cases = [
        ("scalar", [[-7]]),
        ("one-column", [[0], [1], [-4], [3]]),
        ("one-row", [[1, 3, 4, -2]]),
        ("pivot", [[0, 4, 3], [-2, 3, 5], [8, -1, 1]]),
        ("polynomial", np.vander(np.linspace(-1, 1, 19), 5, increasing=True)),
    ]
    for m, n in [(2, 2), (5, 5), (13, 13), (9, 4), (4, 9), (32, 7), (7, 32), (65, 5)]:
        cases.append((f"random-{m}-{n}", rng.normal(size=(m, n))))

    sizes = [1, 2, 5, 11, 24]
    result = dict(numpy=version("numpy"), scipy=version("scipy"),
                  factorizations=[factorizations(rng, name, a) for name, a in cases],
                  cholesky=[positive_definite(rng, n) for n in sizes],
                  triangular=[triangular(rng, n) for n in sizes])
    # Flatten matrices in row-major order and put each example on a separate line.
    def encode(item):
        return json.dumps(item, default=lambda array: array.ravel().tolist(), allow_nan=False)

    lines = []
    for key, value in result.items():
        if isinstance(value, list):
            encoded = "[\n    " + ",\n    ".join(map(encode, value)) + "\n  ]"
        else:
            encoded = encode(value)
        lines.append(f'  "{key}": {encoded}')
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
