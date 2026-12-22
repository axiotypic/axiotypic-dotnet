"""Regenerate dense_operations.json with uv run --locked dense_operations.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import linalg


def agree(a, b):
    tolerance = 2e-5 if a.dtype == np.float32 else 2e-12
    # A fixed absolute tolerance would accept zero for a solution of order 1e-120.
    np.testing.assert_allclose(a, b, rtol=tolerance, atol=tolerance * np.max(np.abs(a)))


def products(rng):
    # Store logical operands once. The tests exercise all four transpose
    # combinations and padded layouts against the same reference product.
    for dtype in (np.float32, np.float64):
        gemm, gemv, syrk = linalg.get_blas_funcs(("gemm", "gemv", "syrk"), dtype=dtype)
        alpha, beta = -1.25, 0.375
        for m, k, n in [(1, 1, 1), (1, 13, 5), (9, 3, 1), (5, 7, 4), (8, 8, 8), (11, 17, 9), (3, 65, 2)]:
            a = rng.normal(size=(m, k)).astype(dtype)
            b = rng.normal(size=(k, n)).astype(dtype)
            c = rng.normal(size=(m, n)).astype(dtype)
            x = rng.normal(size=k).astype(dtype)
            y = rng.normal(size=m).astype(dtype)
            product = alpha * (a @ b) + beta * c
            vector = alpha * (a @ x) + beta * y
            agree(product, gemm(alpha, a, b, beta=beta, c=c))
            agree(vector, gemv(alpha, a, x, beta=beta, y=y))
            yield dict(name=f"{dtype.__name__}-{m}-{k}-{n}", m=m, k=k, n=n, a=a, b=b, c=c,
                       x=x, y=y, alpha=alpha, beta=beta, product=product, vector=vector)

        for m, n in [(1, 5), (7, 1), (8, 8), (17, 6), (4, 13), (65, 11)]:
            a = rng.normal(size=(m, n)).astype(dtype)
            for transpose in (False, True):
                if transpose and m > 32:
                    continue
                v = a.T if transpose else a
                gram = v.T @ v
                c = rng.normal(size=gram.shape).astype(dtype)
                c = c + c.T
                update = alpha * gram + beta * c
                for lower in (False, True):
                    triangle = np.tril if lower else np.triu
                    agree(triangle(update), triangle(syrk(alpha, v, trans=1, beta=beta, c=c, lower=lower)))
                yield dict(name=f"{dtype.__name__}-gram-{m}-{n}-{int(transpose)}", m=m, n=n, a=a,
                           alpha=alpha, beta=beta, c=c, transpose=transpose, gram=gram, update=update)


def systems(rng):
    for m, n, k in [(1, 1, 1), (2, 2, 7), (4, 4, 3), (8, 8, 8), (17, 17, 3),
                    (6, 2, 4), (13, 7, 1), (21, 9, 5), (33, 4, 17)]:
        a = rng.normal(size=(m, n))
        b = rng.normal(size=(m, k))
        solution = np.linalg.lstsq(a, b, rcond=None)[0]
        agree(solution, linalg.lstsq(a, b, lapack_driver="gelsy")[0])
        if m == n:
            agree(solution, linalg.lu_solve(linalg.lu_factor(a), b))
            agree(solution, np.linalg.solve(a, b))
        yield dict(name=f"general-{m}-{n}-{k}", m=m, n=n, k=k, a=a, b=b, solution=solution)


def positive_definite(rng):
    for n, k, exponent in [(1, 4, 0), (3, 1, 0), (5, 6, 0), (17, 3, 0), (8, 5, -120), (8, 5, 120)]:
        x = rng.normal(size=(n + 1, n))
        a = x.T @ x + np.eye(n)
        a = (a + a.T) * (0.5 * 10.0**exponent)
        b = rng.normal(size=(n, k))
        factor = linalg.cholesky(a, lower=True)
        sign, logdet = np.linalg.slogdet(a)
        assert sign == 1
        agree(logdet, 2 * np.log(factor.diagonal()).sum())
        solution = linalg.cho_solve((factor, True), b)
        forward = linalg.solve_triangular(factor, b, lower=True)
        backward = linalg.solve_triangular(factor, b, lower=True, trans=1)
        for matrix, result in [(a, solution), (factor, forward), (factor.T, backward)]:
            agree(matrix @ result, b)
            agree(result, np.linalg.solve(matrix, b))
        yield dict(name=f"spd-{n}-{k}-{exponent}", n=n, k=k, a=a, b=b, logdet=logdet,
                   solution=solution, forward=forward, backward=backward)


def triangles(rng):
    for n, k in [(1, 2), (4, 1), (5, 7), (12, 4)]:
        a = rng.uniform(-0.25, 0.25, size=(n, n)) + np.eye(n) * 2
        b = rng.normal(size=(n, k))
        for lower in (False, True):
            for transpose in (False, True):
                for unit in (False, True):
                    matrix = np.tril(a) if lower else np.triu(a)
                    if unit:
                        np.fill_diagonal(matrix, 1)
                    result = linalg.solve_triangular(a, b, lower=lower, trans=int(transpose), unit_diagonal=unit)
                    agree(result, np.linalg.solve(matrix.T if transpose else matrix, b))
                    yield dict(name=f"triangular-{n}-{k}-{int(lower)}{int(transpose)}{int(unit)}", n=n, k=k,
                               a=a, b=b, solution=result, lower=lower, transpose=transpose, unit=unit)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(1900))
    cases = list(products(rng))
    data = dict(products=[c for c in cases if "product" in c], symmetric=[c for c in cases if "gram" in c],
                general=list(systems(rng)), positive=list(positive_definite(rng)), triangular=list(triangles(rng)))
    lines = [f'  "numpy": "{version("numpy")}"', f'  "scipy": "{version("scipy")}"']
    for key, values in data.items():
        rows = [json.dumps(v, default=lambda a: a.ravel().tolist(), allow_nan=False) for v in values]
        lines.append(f'  "{key}": [\n    ' + ",\n    ".join(rows) + "\n  ]")
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
