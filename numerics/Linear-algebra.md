# Dense linear algebra

A matrix is a rank-two `ReadOnlyTensorSpan<T>` with real, finite entries. Strided, padded and
transposed inputs preserve their logical indices. Each factorization copies the matrix, converts
it to double precision and owns the factors. Changes to the caller's buffer or a materialized
factor do not affect subsequent solves. Conversion can round large integers or decimals.

## Householder QR

```csharp
using Axiotypic.Numerics;
using System.Numerics.Tensors;

double[] values = [1, 0,  1, 1,  1, 2,  1, 3];
var matrix = new ReadOnlyTensorSpan<double>(values, [4, 2]);
var qr = QrFactorization.Create(matrix, pivotColumns: true);
double[] coefficients = qr.Solve([1, 3, 5, 7]); // approximately [1, 2]
double[] q = qr.GetQ(); // 4 by 2
double[] r = qr.GetR(); // 2 by 2
```

For m rows, n columns and k = min(m, n), `GetQ()` returns m by k orthonormal columns
and `GetR()` returns an upper trapezoidal k by n matrix. Both are flat row-major arrays.
Passing `full: true` returns m by m and m by n respectively. Apply the zero-based
`ColumnPermutation` to the columns of A to obtain Q R. With pivoting disabled (the default),
the permutation is the identity. With pivoting enabled, each step selects the column of
largest remaining norm. Signs of corresponding columns of Q and rows of R can vary across
implementations.

The factorization stores Householder vectors and their coefficients together with R.
`qr.ApplyQ(input, destination, transpose: true)` applies the full Qᵀ to a vector of length m
directly. Omit `transpose` for Q. Explicit Q is only constructed by `GetQ`.

`Solve` applies Qᵀ, solves the leading triangular system and restores the original column
order. It accepts square or tall systems with full column rank and returns a least-squares
solution for the tall case. Use column pivoting when columns could be nearly dependent.
A zero diagonal or a ratio of smallest to largest absolute diagonal at most m × 2⁻⁵² is
treated as rank deficient. This is a numerical screening rule, sensitive to column scaling.
Wide and numerically rank-deficient solves throw `InvalidOperationException`. They can
still be factored and inspected.

For scaled columns, residual diagnostics and regression inference, see
[least squares and multiple linear regression](Least-squares.md).

## Singular value decomposition

For a finite m by n matrix, `SvdFactorization.Create(matrix)` computes
A = U diag(σ) Vᵀ. With k = min(m, n), the k entries in `SingularValues` are
nonnegative and in descending order. All materialized matrices use row-major order.

| Method | Shape | Contents |
| --- | --- | --- |
| `GetU()` | m by k | Left singular vectors as columns |
| `GetVT()` | k by n | Right singular vectors as rows |
| `GetU(full: true)` | m by m | Complete left basis |
| `GetVT(full: true)` | n by n | Complete right basis, transposed |
| `GetPseudoInverse()` | n by m | V diag(1/σ) Uᵀ over retained directions |

```csharp
using Axiotypic.Numerics;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>([1, 0, 1, 0, 1, 1], [2, 3]);
var svd = SvdFactorization.Create(a);
double[] x = svd.Solve([3, 3]); // approximately [1, 1, 2]
double[] destination = new double[3];
svd.Solve([2, 1], destination); // approximately [1, 0, 1]
int rank = svd.GetRank(relativeTolerance: 1e-10); // 2
```

`Rank` uses a default relative tolerance of max(m, n) × 2⁻⁵². `GetRank`, `Solve`
and `GetPseudoInverse` accept an optional finite, nonnegative `relativeTolerance`.
They keep singular values strictly greater than σ₁ times this tolerance. Zero
keeps every positive computed value, including possible roundoff in dependent
columns. A tolerance of one or more discards all directions. The all-zero matrix
has rank zero and its pseudoinverse and every minimum-norm solution are zero.

`Solve` projects the response onto the retained left singular vectors, divides by
the corresponding singular values and combines the right singular vectors. This
applies the pseudoinverse directly. Use [`LeastSquares.SolveMinimumNorm`](Least-squares.md#minimum-norm-solutions)
to obtain residuals and fitted values as well. Truncation solves the problem in the
retained subspace, so discarding a positive singular value can change the fitted values.

The one-sided Jacobi iteration orthogonalizes columns by plane rotations. It
works on the transpose for wide input and avoids forming AᵀA, which would square
the condition number. Separate powers of two keep column norms in range.
Zero singular directions and full bases use two passes of modified Gram–Schmidt. For values alone,
`SvdFactorization.ComputeSingularValues(matrix)` skips accumulating the right basis
and forming the left basis. A sweep costs O(m n k) and the thin factors use O(m n)
storage. Requesting a full basis also requires space for its square output.

Within each column the entries still share the precision and exponent range
of a double. Very small components can disappear during scaling or cancellation.
The solver uses compensated products and sums for projections and can recompute
exceptional sums using integer products. This permits a projection to exceed
the double range before division by its singular value. It cannot recover
precision already lost in the input or factors.

## Symmetric eigenproblems

`SymmetricEigenDecomposition.Create(matrix)` accepts a finite square matrix with
exactly matching triangles after conversion. It supports positive, negative and
zero eigenvalues. For A = Q diag(λ) Qᵀ, `Eigenvalues` contains λ in ascending order.
`GetEigenvectors()` returns Q in row-major order, one unit eigenvector per column.
`SymmetricEigenDecomposition.ComputeEigenvalues(matrix)` skips accumulating Q.

Two-sided Jacobi rotations annihilate symmetric pairs of off-diagonal entries.
Independent blocks with tiny entries are scaled separately during the rotations
so a larger block cannot force premature rounding of their eigenvalues.
Each sweep takes O(n³) time and the working matrix uses O(n²) storage. Both Jacobi
methods throw `InvalidOperationException` if they fail to converge within 100 sweeps
and `OverflowException` for a value outside the finite double range. Individual
vectors can change sign. Repeated eigenvalues or singular values can yield
different orthonormal bases for the same space.

## Other systems

| Input | Operation | Convention |
| --- | --- | --- |
| General m by n | `LuFactorization.Create(matrix)` | Partial row pivoting. A in `RowPermutation` order equals L U. L is m by k with unit diagonal, U is k by n. |
| Symmetric positive definite | `CholeskyFactorization.Create(matrix)` | A equals L Lᵀ. Both triangles must agree exactly after conversion. |
| Triangular | `Triangular.Solve(matrix, rhs, destination, Triangle.Lower)` | Use `Triangle.Upper` for upper triangular input. `transpose` and `unitDiagonal` are independent optional flags. |

`GetL()` and `GetU()` return row-major copies. LU can factor a matrix with an exact zero pivot,
reported by `HasZeroPivot`. Its solve requires a square matrix with no zero pivot. Cholesky
rejects a nonpositive pivot. Standalone triangular solves ignore the unselected triangle and
any implicit unit diagonal.

QR, LU, Cholesky and SVD support `Solve(rhs)` and `Solve(rhs, destination)` for repeated solves.
A destination may overlap the vector. It must hold at least the number of output elements.
Standalone triangular solves reject overlap with matrix elements. On failure discard the
destination contents. Values outside the finite double range can produce an overflow exception.

Triangular substitution uses a vectorized product for rows of adjacent `double` entries
and fused multiply-add for other storage. The last digits of a solution can therefore
depend on the storage layout and the processor's vector width. If the numerator
overflows or becomes zero or subnormal after a nonzero component has been
solved, the solver recomputes that row with exact integer products and rounds the
quotient once to the nearest double, breaking ties to even. This recovery can allocate
memory. It uses the already rounded solution components from earlier rows.

## Reproduce the checks

From `numerics/test/Axiotypic.Numerics.Tests/ReferenceValues`, run
`uv run --locked linear_algebra.py` to regenerate `linear_algebra.json`. NumPy supplies reduced
QR, Cholesky, least-squares and square solves. SciPy supplies pivoted QR, LU, triangular
solves and independent checks. The .NET suite also checks orthogonality, reconstruction,
permutations, source ownership, vector overlap, nonfinite input and extreme scales.

Run `uv run --locked spectral.py` in the same directory to regenerate `svd.json`
and `symmetric_eigen.json`. NumPy supplies singular and eigenvectors. SciPy checks
the spectra and supplies minimum-norm solutions and pseudoinverses, cross-checked
against NumPy. The tests compare subspace projectors to allow sign changes and
rotations within repeated spaces. They also check reconstruction, orthogonality,
the pseudoinverse identities and truncated solves.

The [linear algebra benchmarks](benchmarks/Linear-algebra-performance.md) cover
factorization, reuse and allocation costs. The [spectral benchmarks](benchmarks/Spectral-performance.md)
measure values, factors, fits and reuse.
