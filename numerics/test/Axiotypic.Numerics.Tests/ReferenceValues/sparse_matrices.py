"""Regenerate sparse_matrices.json with uv run --locked sparse_matrices.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import sparse


def agree(a, b):
    tolerance = 2e-5 if a.dtype == np.float32 else 2e-12
    np.testing.assert_allclose(a, b, rtol=tolerance, atol=tolerance * np.max(np.abs(a), initial=0))


def cases(rng):
    # The shape, the entries, which can repeat a position, and the columns of the dense operands.
    shapes = [(1, 1, 1, 1), (1, 40, 25, 3), (40, 1, 25, 2), (7, 5, 0, 4), (12, 9, 30, 8), (9, 30, 400, 35),
              (25, 60, 90, 5)]
    for dtype in (np.float32, np.float64):
        for m, n, count, k in shapes:
            rows = rng.integers(m, size=count)
            columns = rng.integers(n, size=count)
            values = rng.normal(size=count).astype(dtype)
            alpha, beta = -1.25, 0.375
            matrix = sparse.coo_array((values, (rows, columns)), shape=(m, n)).tocsr()
            matrix.sum_duplicates()
            assert matrix.has_canonical_format

            # NumPy adds the entries independently of SciPy.
            dense = np.zeros((m, n), dtype)
            np.add.at(dense, (rows, columns), values)
            agree(dense, matrix.toarray())

            right, left = (rng.normal(size=(size, k)).astype(dtype) for size in (n, m))
            wide, tall = (rng.normal(size=(size, k)).astype(dtype) for size in (m, n))
            product = alpha * (matrix @ right) + beta * wide
            transposed = alpha * (matrix.T @ left) + beta * tall
            agree(product, alpha * (dense @ right) + beta * wide)
            agree(transposed, alpha * (dense.T @ left) + beta * tall)

            selected = rng.integers(m, size=m + 3)
            factors = rng.normal(size=n).astype(dtype)
            subset = matrix[selected]
            scaled = matrix @ sparse.diags_array(factors)
            agree(subset.toarray(), dense[selected])
            agree(scaled.toarray(), dense * factors)
            yield dict(
                name=f"{dtype.__name__}-{m}-{n}-{count}", m=m, n=n, k=k, rows=rows, columns=columns, values=values,
                offsets=matrix.indptr, indices=matrix.indices, sums=matrix.data, alpha=alpha, beta=beta,
                right=right, left=left, wide=wide, tall=tall, product=product, transposed=transposed,
                selected=selected, selectedOffsets=subset.indptr, selectedIndices=subset.indices,
                selectedValues=subset.data, factors=factors, scaled=scaled.toarray())


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(2612))
    rows = [json.dumps(case, default=lambda a: a.ravel().tolist(), allow_nan=False) for case in cases(rng)]
    text = f'{{\n  "numpy": "{version("numpy")}",\n  "scipy": "{version("scipy")}",\n  "matrices": [\n    '
    Path(__file__).with_suffix(".json").write_text(
        text + ",\n    ".join(rows) + "\n  ]\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
