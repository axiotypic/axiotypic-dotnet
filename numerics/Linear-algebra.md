# Dense linear algebra

Products and factorizations read a rank-two `ReadOnlyTensorSpan<T>`. Strided, padded and transposed inputs preserve
their logical indices. A contiguous `NumericMatrix<T>` exposes this view through `AsReadOnlyTensorSpan()`. For a matrix
with padding between rows, pass the original strided tensor or copy the entries with `ToArray()` first.

Factorizations require real, finite entries in the part of the matrix they read. Each converts the input to double
precision and owns the factors. Conversion can round large integers or decimals. A method such as `GetQ()` returns a
new `NumericMatrix<double>`. Changes to the input or to the returned matrix do not affect later solves.
[Work with a factor](#work-with-a-factor) shows how to read one.

## Create a matrix

Use `Matrix.Wrap` to share an array and `Matrix.Copy` for independent values. Both read the values by row. Both need
exactly one value for each cell, so a lost measurement cannot become a zero and an extra one cannot disappear.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

int[] values = [1, 2, 3, 4, 5, 6];
var shared = Matrix.Wrap(values, 2, 3); // rows [1, 2, 3], [4, 5, 6]
var copy = Matrix.Copy(values, 2, 3);
values[5] = 60; // shared[1, 2] is 60 and copy[1, 2] is still 6

int[][] rows = [[1, 2], [3, 4, 5], [6]];
var fitted = Matrix.Create(rows); // rows [1, 2], [3, 4], [6, 0]
var strict = Matrix.Copy(rows); // ArgumentException, because the row at index 1 has length 3
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

let values = [| 1; 2; 3; 4; 5; 6 |]
let shared = Matrix.Wrap(values, 2, 3) // rows [1, 2, 3], [4, 5, 6]
let copy = Matrix.Copy(values, 2, 3)
values[5] <- 60 // the last cell of shared is 60 and that of copy is still 6

let rows = [| [| 1; 2 |]; [| 3; 4; 5 |]; [| 6 |] |]
let strict = Matrix.Copy rows // ArgumentException, because the row at index 1 has length 3
```

In F#, pass rows as an array of arrays. An F# list of lists does not convert to the parameter's type.

Some older calls accept input that does not fit the shape.

| Call | Values | Too few values | Too many values |
| --- | --- | --- | --- |
| `Matrix.Wrap(array, rows, columns)` | Shared | Rejected | Rejected |
| `Matrix.Copy(values, rows, columns)` | Copied | Rejected | Rejected |
| `Matrix.Copy(rows)` | Copied | Rejected if a row is shorter than the first | Rejected if a row is longer than the first |
| `new NumericMatrix<T>(array, rows, columns)` | Shared | Rejected | The matrix ignores the end of the array |
| `new NumericMatrix<T>(rows)` | Copied | Rejected if a row is shorter than the first | Rejected if a row is longer than the first |
| `Matrix.Create(span, rows, columns)` | Copied | The last cells are zero | Rejected |
| `Matrix.Create(rows)` | Copied | The end of a short row is zero | The end of a long row is dropped |

A cell that `Matrix.Create` fills is zero even if the type can hold NA, such as `NaInt<int>`. It then looks like a real
measurement of zero.

NumPy and R can create the same 2 by 3 matrix.

```python
import numpy as np

shared = np.array([1, 2, 3, 4, 5, 6]).reshape(2, 3)
```

```r
copy <- matrix(c(1, 2, 3, 4, 5, 6), nrow = 2, byrow = TRUE)
```

NumPy's `reshape` also rejects the wrong number of values. It shares them with the original array when it can. R fills
by column unless you set `byrow = TRUE`, and it repeats values that are too few. With five values, the call above puts
the first value in the last cell and gives a warning. `matrix(1:3, nrow = 2, ncol = 3)` repeats them without one.

## Matrix products

`Matrix.Multiply` contracts the inner dimensions of two matrices. For an m by k left operand and a k by n right
operand, supply an m by n destination. The scaled form computes C = α op(A) op(B) + β C. Transposition applies
before checking the shapes. `Matrix.MultiplyVector` uses the same convention for a vector and writes only the
required prefix of the destination span. Each dimension must fit in an `int`, even if a zero stride repeats one row or
column. A larger dimension throws `NumericsArgumentException`.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var x = new ReadOnlyTensorSpan<double>(new double[] { 1, 2, 3, 4, 5, 6 }, [3, 2]);
var weights = new ReadOnlyTensorSpan<double>(new double[] { 2, -1, 0, 1 }, [2, 2]);
var scores = new TensorSpan<double>(new double[6], [3, 2]);
Matrix.Multiply(x, weights, scores); // rows [2, 1], [6, 1], [10, 1]
var result = new double[2];
Matrix.MultiplyVector(x, [1, 0, -1], result, 1, 0, transpose: true); // [-4, -4]

var square = new TensorSpan<double>(new double[4], [2, 2]);
Matrix.Gram(x, square); // XᵀX = [[35, 44], [44, 56]]
Matrix.SymmetricRankK(x, square, alpha: -1, beta: 1); // XᵀX − XᵀX
```

### Multiply matrices or their elements

`Matrix.Multiply` is always the matrix product, which sums over the inner dimension. `MultiplyElementwise` multiplies
the elements in the same position of two matrices with the same shape. It is also called the Hadamard product.

| Operation | NumPy | R | Axiotypic |
| --- | --- | --- | --- |
| Matrix product | `a @ b` | `a %*% b` | `Matrix.Multiply(x, y, product)` on tensor views |
| Element-wise product | `a * b` | `a * b` | `a.MultiplyElementwise(b)` |

```csharp
using Axiotypic.Numerics.LinearAlgebra;

var a = new NumericMatrix<double>([1, 2, 3, 4], 2, 2);

var x = a.AsReadOnlyTensorSpan();
var product = new NumericMatrix<double>(2, 2);
Matrix.Multiply(x, x, product.AsTensorSpan()); // rows [7, 10] and [15, 22]

NumericMatrix<double> elements = a.MultiplyElementwise(a); // rows [1, 4] and [9, 16]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

let a = NumericMatrix [| [| 1.0; 2.0 |]; [| 3.0; 4.0 |] |]

let product =
    let x = a.AsReadOnlyTensorSpan()
    let result = NumericMatrix<float>(a.RowCount, a.ColumnCount)
    let destination = result.AsTensorSpan()
    Matrix.Multiply(&x, &x, &destination)
    result // rows [7, 10] and [15, 22]

let elements = a.MultiplyElementwise a // rows [1, 4] and [9, 16]
```

`Matrix.Multiply` and the factorizations take a tensor view and not a matrix, so the code shows where a matrix with
padded rows needs a decision. `AsReadOnlyTensorSpan()` shares the storage and throws if the rows are padded. Copy such a
matrix with `ToArray()` first, or view its storage with a strided tensor.

`a.AddElementwise(b)` and `a.MultiplyElementwise(b)` take writable and read-only matrices, with or without padding, and
return a new matrix. `a.Add(b)` gives the same sum but takes only a writable `b`. To reuse a matrix for the result, call
`Matrix.Add(a, b, destination)` or `Matrix.MultiplyElementwise(a, b, destination)`. The destination can be one of the
inputs, but it cannot overlap one in any other way. If the first input is writable, F# needs the element type, as in
`Matrix.MultiplyElementwise<float>(a, b, destination)`.

### Symmetric products

`Matrix.Gram` computes XᵀX by default. Set `transpose: true` for XXᵀ. `Matrix.SymmetricRankK` scales the
same product by α and adds β times the old symmetric matrix. It reads only the selected triangle of the old
values (lower by default) and writes both triangles with identical off-diagonal entries. For general AᵀB use
`Matrix.Multiply(a, b, c, 1, 0, transposeLeft: true)`. If most entries of the left operand are zero, use a
[sparse matrix](Sparse-matrices.md).

Products use the input floating-point precision. Ordinary IEEE arithmetic applies, including propagation of nonfinite
values and possible overflow before scaling. An empty inner dimension or α = 0 skips the product. A zero β ignores the
previous output, including any NaNs. An output element must be distinct from every other output and all input elements.
Padding can share storage. Vectorization, fused multiply-add and the order of summation can change the last digits, so a
product can differ slightly between processors.

## Multiple right-hand sides

For AX = B, each column of B is a separate right-hand side. Supply B with shape m by k and a writable X with shape n
by k. For a tall QR factorization m is the number of observations and n the number of coefficients. The other solves
require square factors. Use a vector `Solve` for a single vector.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>(new double[] { 2, 1, 1, 2 }, [2, 2]);
var b = new ReadOnlyTensorSpan<double>(new double[] { 3, 0, 3, 3 }, [2, 2]);
var x = new TensorSpan<double>(new double[4], [2, 2]);
var factor = CholeskyFactorization.Create(a);
factor.SolveMany(b, x); // rows [1, -1], [1, 2]
double logDeterminant = factor.LogDeterminant(); // log(3)
```

| Operation | Result |
| --- | --- |
| `Triangular.SolveMany(a, b, x, Triangle.Upper)` | Solve with one triangle, optionally transposed or with an implicit unit diagonal. |
| `lu.SolveMany(b, x)` | Apply the row permutation and solve both triangular systems. |
| `qr.SolveMany(b, x)` | Least squares for each column using the stored reflectors, restoring the original coefficient order. |
| `factor.SolveMany(b, x)` | Solve with A = LLᵀ using both triangular factors. |
| `factor.SolveLowerMany(b, x)` | Solve LX = B directly. Use `transpose: true` for LᵀX = B or `SolveLower` for a vector. |

Matrix right-hand sides and destinations use `double`. They can be the same view for a square solve. Other overlap is
rejected. The coefficient matrix of a triangular solve must be disjoint from the result. Solves check all right-hand
sides for finite values before writing. A later arithmetic failure can leave previously solved columns in the
destination. A batch with zero columns is valid. The solver processes up to 32 columns at a time using pooled workspace.

An LU or Cholesky solve keeps separate binary exponents when an intermediate would overflow or lose digits to
underflow. Batched solves and inverses retry individual columns after underflow or the current group of columns
after overflow. A final entry outside the finite range of `double` still throws `OverflowException`.

`LogDeterminant()` evaluates 2 Σ log Lᵢᵢ for A. It separates powers of two and compensates the sum, avoiding overflow in
a product of diagonal entries. The [F# Gaussian process example](../docs/machine-learning-reference.fsx) combines these
operations to predict a mean and joint covariance without materializing L or computing an inverse.

## Nearly singular systems

`LuFactorization` and `CholeskyFactorization` can warn that a solution cannot be trusted.
`EstimateReciprocalConditionNumber()` returns an estimate of 1 / (‖A‖₁ ‖A⁻¹‖₁), a number from 0 to 1. The norm ‖A‖₁ is
the largest sum of the absolute values in a column. A result near 0 means that A is singular, or that a small change
could make it so. A result near 1 does not prove the opposite.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

// The second row is the mean of the other two, so the matrix is singular.
var a = new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5, 6, 7, 8, 9], [3, 3]);
var lu = LuFactorization.Create(a);
bool zeroPivot = lu.HasZeroPivot; // false, because of rounding
double rcond = lu.EstimateReciprocalConditionNumber(); // about 2e-18
double[] x = lu.Solve([1, 2, 4]); // entries above 1e15, though no solution exists
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra
open System
open System.Numerics.Tensors

let values = [| 1.0; 2.0; 3.0; 4.0; 5.0; 6.0; 7.0; 8.0; 9.0 |]

let rcond =
    let a = ReadOnlyTensorSpan<float>(values, ReadOnlySpan [| 3n; 3n |])
    let lu = LuFactorization.Create &a
    lu.EstimateReciprocalConditionNumber() // about 2e-18
```

To judge roughly how large the relative error of a solution can be, divide the relative error of the input by the
result. A `double` has a relative rounding error near 2⁻⁵² (2.2e-16). At a result of 1e-6, expect rounding to change the
solution by up to about 2e-10 of its size. At 2⁻⁵² or less, it can change every digit.

- **`Solve` does not check it.** The result depends on the units of the rows and columns. With very different units, it
  can be small when the solution is accurate. Decide on a limit that suits the data.
- **It can miss a nearly singular matrix.** The method is the one that LAPACK uses, by
  [Higham](https://doi.org/10.1145/50063.214386). It tries a few directions, and the bad one may not be among them. The
  result is [almost never](https://doi.org/10.1137/S0895479899356080) more than three times the true value, but nothing
  limits it. For one positive definite matrix of order 5, this library and LAPACK both return 0.997, and the true value
  is 2e-13. In exact arithmetic the estimate is an upper bound on the true reciprocal condition number.
- **LU can lose accuracy for a matrix far from singular.** This is rare. It happens if entries of U are much larger than
  those of A. To check a solution x of A x = b, compute b − A x.
- **It takes as long as several solves.** The factorization does not store it.
- **LU needs a square matrix.** For a rectangular matrix the method throws `InvalidOperationException`.

A [Householder QR](#householder-qr) solve rejects a numerically rank-deficient matrix. Use the
[singular value decomposition](#singular-value-decomposition) to solve such a system.

## Inverse of a matrix

`GetInverse()` on `CholeskyFactorization` or `LuFactorization` returns A⁻¹ as a new matrix. Use it to read entries of the
inverse. For example, the inverse of an information matrix holds the variances and covariances of the estimates.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var information = new ReadOnlyTensorSpan<double>([4, 2, 2, 5], [2, 2]);
NumericMatrix<double> covariance = CholeskyFactorization.Create(information).GetInverse();
double[] row = covariance.RowSpan(0).ToArray(); // [0.3125, -0.125]
double standardError = Math.Sqrt(covariance[1, 1]); // 0.5
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra
open System
open System.Numerics.Tensors

let covariance =
    let information = ReadOnlyTensorSpan<float>([| 4.0; 2.0; 2.0; 5.0 |], ReadOnlySpan [| 2n; 2n |])
    CholeskyFactorization.Create(&information).GetInverse()

let row = covariance.RowSpan(0).ToArray() // [0.3125, -0.125]
let standardError = sqrt covariance[1, 1] // 0.5
```

- **To solve A x = b, call `Solve`.** It takes less time than an inverse. It is also safer if A is nearly singular. Take
  the matrix of order 10 with entries 1 / (i + j + 1) for i and j from 0, a vector b of ones, and a Cholesky
  factorization. After `Solve`, the largest entry of b − A x is about 1e-10 or less. With the product of the inverse and
  b, it is more than 1e-4. The digits depend on the processor.
- **For a symmetric positive definite matrix, use Cholesky.** The two triangles of the result are exactly equal. At order
  1,024 it takes about [half the time of LU](benchmarks/Linear-algebra-performance.md#inverses).
- **The inverse can be inaccurate.** `GetInverse` does not check for a [nearly singular matrix](#nearly-singular-systems).
  Even with [recovery from overflow and underflow](#multiple-right-hand-sides), the factor and the returned inverse
  have the range and precision of `double`.
- **LU needs a square matrix without a zero pivot.** Otherwise the method throws `InvalidOperationException`. For a
  rectangular or singular matrix, use the pseudoinverse from the
  [singular value decomposition](#singular-value-decomposition).
- **`CreatePivoted` changes the order.** Its factor and the inverse are those of A[p, p] for the permutation p that it
  returns. Entry (i, j) of the result is entry (p[i], p[j]) of A⁻¹.

## Householder QR

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

double[] values = [1, 0,  1, 1,  1, 2,  1, 3];
var matrix = new ReadOnlyTensorSpan<double>(values, [4, 2]);
var qr = QrFactorization.Create(matrix, pivotColumns: true);
double[] coefficients = qr.Solve([1, 3, 5, 7]); // approximately [1, 2]
NumericMatrix<double> q = qr.GetQ(); // 4 by 2
NumericMatrix<double> r = qr.GetR(); // 2 by 2
```

For m rows, n columns and k = min(m, n), `GetQ()` returns m by k orthonormal columns and `GetR()` returns an upper
trapezoidal k by n matrix. Passing `full: true` returns m by m and m by n respectively.
Apply the zero-based `ColumnPermutation` to the columns of A to obtain Q R. With pivoting disabled (the default), the
permutation is the identity. With pivoting enabled, each step selects the column of largest remaining norm. Signs of
corresponding columns of Q and rows of R can vary across implementations.

The factorization stores Householder vectors and their coefficients together with R.
`qr.ApplyQ(input, destination, transpose: true)` applies the full Qᵀ to a vector of length m
directly. Omit `transpose` for Q. Explicit Q is only constructed by `GetQ`.

`Solve` applies Qᵀ, solves the leading triangular system and restores the original column order. It accepts square or
tall systems with full column rank and returns a least-squares solution for the tall case. Use column pivoting when
columns could be nearly dependent. A zero diagonal or a ratio of smallest to largest absolute diagonal at most m × 2⁻⁵²
is treated as rank deficient. This is a numerical screening rule, sensitive to column scaling. Wide and numerically
rank-deficient solves throw `InvalidOperationException`. They can still be factored and inspected.

If a reflection overflows, acts on a very small vector or detects a loss of range in the leading entry, `Solve` and
`SolveMany` repeat the transformation with separate binary exponents. They keep those exponents through the triangular
solve so that division by R can bring a tiny or large projection back into range.

For scaled columns, residual diagnostics and regression inference, see
[least squares and multiple linear regression](Least-squares.md).

## Work with a factor

A returned factor knows its shape. Pass `AsReadOnlyTensorSpan()` to use it in another operation. To read single entries,
index it by row and column. In a loop over many entries, `RowSpan(row)` is faster.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>([4, 2, 2, 5], [2, 2]);
NumericMatrix<double> lower = CholeskyFactorization.Create(a).GetL(); // rows [2, 0] and [1, 2]
double entry = lower[1, 0]; // 1
double[] row = lower.RowSpan(1).ToArray(); // [1, 2]

// Multiply L by its transpose to get the matrix back.
var product = new NumericMatrix<double>(lower.RowCount, lower.RowCount);
var view = lower.AsReadOnlyTensorSpan();
Matrix.Multiply(view, view, product.AsTensorSpan(), 1, 0, transposeRight: true); // rows [4, 2] and [2, 5]

// Copy the entries into one array, row by row.
var values = new double[lower.RowCount * lower.ColumnCount];
view.FlattenTo(values); // [2, 0, 1, 2]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra
open System
open System.Numerics.Tensors

let lower =
    let a = ReadOnlyTensorSpan<float>([| 4.0; 2.0; 2.0; 5.0 |], ReadOnlySpan [| 2n; 2n |])
    CholeskyFactorization.Create(&a).GetL() // rows [2, 0] and [1, 2]

let entry = lower[1, 0] // 1
let row = lower.RowSpan(1).ToArray() // [1, 2]

// Multiply L by its transpose to get the matrix back.
let product =
    let result = NumericMatrix<float>(lower.RowCount, lower.RowCount)
    let view = lower.AsReadOnlyTensorSpan()
    let destination = result.AsTensorSpan()
    Matrix.Multiply(&view, &view, &destination, 1.0, 0.0, transposeRight = true)
    result // rows [4, 2] and [2, 5]

// Copy the entries into one array, row by row.
let values = Array.zeroCreate<float> (lower.RowCount * lower.ColumnCount)
lower.AsReadOnlyTensorSpan().FlattenTo(Span values) // [2, 0, 1, 2]
```

`==`, `Equals` and `=` in F# compare the storage and shape of the two views. Two calls of `GetL()` therefore return
unequal matrices. To compare values, check both dimensions and compare corresponding rows with `SequenceEqual` in C#.
In F#, compare the two arrays returned by `ToArray()` with `=`.

Also copy the entries to print or save them. The text of a matrix is only the name of its type, and `JsonSerializer`
writes only its numbers of rows and columns.

## Singular value decomposition

For a finite m by n matrix, `SvdFactorization.Create(matrix)` computes A = U diag(σ) Vᵀ. With k = min(m, n), the k
entries in `SingularValues` are nonnegative and in descending order. Each method in the table returns a new matrix.

| Method | Shape | Contents |
| --- | --- | --- |
| `GetU()` | m by k | Left singular vectors as columns |
| `GetVT()` | k by n | Right singular vectors as rows |
| `GetU(full: true)` | m by m | Complete left basis |
| `GetVT(full: true)` | n by n | Complete right basis, transposed |
| `GetPseudoInverse()` | n by m | V diag(1/σ) Uᵀ over retained directions |

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>([1, 0, 1, 0, 1, 1], [2, 3]);
var svd = SvdFactorization.Create(a);
double[] x = svd.Solve([3, 3]); // approximately [1, 1, 2]
double[] destination = new double[3];
svd.Solve([2, 1], destination); // approximately [1, 0, 1]
int rank = svd.GetRank(relativeTolerance: 1e-10); // 2
```

`Rank` uses a default relative tolerance of max(m, n) × 2⁻⁵². `GetRank`, `Solve` and `GetPseudoInverse` accept
an optional finite, nonnegative `relativeTolerance`. They keep singular values strictly greater than σ₁ times
this tolerance. Zero keeps every positive computed value, including possible roundoff in dependent columns. A
tolerance of one or more discards all directions. The all-zero matrix has rank zero and its pseudoinverse and
every minimum-norm solution are zero.

`Solve` projects the response onto the retained left singular vectors, divides by
the corresponding singular values and combines the right singular vectors. This
applies the pseudoinverse directly. Use [`LeastSquares.SolveMinimumNorm`](Least-squares.md#minimum-norm-solutions)
to obtain residuals and fitted values as well. Truncation solves the problem in the
retained subspace, so discarding a positive singular value can change the fitted values.

The one-sided Jacobi iteration orthogonalizes columns by plane rotations. It works on the transpose for wide input. A
sweep rotates each pair of columns in turn. Separate powers of two keep column norms in range. Zero singular directions
and full bases use two passes of modified Gram–Schmidt. For values alone,
`SvdFactorization.ComputeSingularValues(matrix)` skips accumulating the right basis and forming the left basis. A sweep
costs O(m n k) and the thin factors use O(m n) storage. Requesting a full basis also requires space for its square
output.

If one dimension is at least twice the other, the smaller is at least 8 and the matrix has at least 4,096 entries, not
counting columns of zeros, the iteration first [rotates in blocks](https://doi.org/10.1137/140952429). A round uses
matrix products to compute the correlation of each pair of columns. It then finds the rotations for a small square
matrix whose columns have the same correlations, and applies them to the tall columns with one more matrix product. A
round also costs O(m n k), but it takes much less time than a sweep because it uses the cache and vector instructions
better. After at most five rounds, the columns must pass the same test as after a sweep. If they do not, sweeps finish
the work.

The products AᵀA square the condition number, so a round uses them only to choose the rotations. Their rounding errors
can cost another round or sweep, but the rotations act on the columns themselves. The error in each singular value is
therefore relative to that value and not to the largest one. It
[grows with the condition number](https://doi.org/10.1137/0613074) that the columns would have if they had the same
length, so the units of a column do not matter. If columns nearly cancel, a matrix product can lose digits of the part
that is left, or of a much shorter column. The iteration then uses sweeps alone, which take longer. This includes any
matrix with dependent columns. Tests on random matrices found errors of up to about 1e-12 of the length of a column in
U diag(σ) Vᵀ.

Within each column the entries still share the precision and exponent range of a double. Very small components can
disappear during scaling or cancellation. A sweep uses compensated sums for the lengths and correlations of columns, so
their error does not grow with the number of rows, even if many rows are equal. The solver uses compensated products and
sums for projections and can recompute exceptional sums using integer products. This permits a projection to exceed the
double range before division by its singular value. It cannot recover precision already lost in the input or factors.

## Symmetric eigenproblems

`SymmetricEigenDecomposition.Create(matrix)` accepts a finite square matrix with exactly matching triangles after
conversion. If rounding can make them differ, [choose one triangle](#symmetric-input). It supports positive, negative
and zero eigenvalues. For A = Q diag(λ) Qᵀ, `Eigenvalues` contains λ in ascending order. `GetEigenvectors()` returns Q,
with one unit eigenvector per column. `SymmetricEigenDecomposition.ComputeEigenvalues(matrix)` skips accumulating Q.

The solver chooses between two methods. Both take time in proportion to n³ and use O(n²) storage.

- **Reduction to tridiagonal form** is the faster one. Reflections first clear every entry except those on the diagonal
  and next to it. QL sweeps then find the eigenvalues. The solver tries this first if the order is 16 or more.
- **Jacobi rotations** clear one pair of entries at a time. Each rotation partly refills others, so the solver repeats
  them until every entry off the diagonal is negligible. They are often more accurate for small eigenvalues, but they
  [take much longer](benchmarks/Spectral-performance.md#symmetric-matrices-of-a-higher-order) for a large matrix.

The choice matters if the variables have very different scales, as in a covariance matrix in mixed units. The error of
an ordinary reduction is small next to the largest eigenvalue, but it can be larger than the smallest one. Jacobi
rotations can keep each eigenvalue accurate relative to itself ([Demmel and
Veselić](https://doi.org/10.1137/0613074)). The solver therefore reduces the variables in order of their scales, and
measures how far that can enlarge an error. If it is too far, the solver starts again with Jacobi rotations. This
happens, for example, if half of the variables are a million times as large as the others.

Tests on random covariance matrices of order 16 to 128 compared the two methods. If the variables had equal variances,
the eigenvalues agreed to a relative 1e-13. If the standard deviations spread over up to 20 powers of ten, they agreed
to 1e-9. These are not limits. Variables that are nearly dependent lose more digits with both methods.

Independent blocks with tiny entries are scaled separately during the rotations so a larger block cannot force
premature rounding of their eigenvalues. `InvalidOperationException` means that the Jacobi rotations did not converge
within 100 sweeps, for this solver or for the singular value decomposition. `OverflowException` means that a value is
outside the finite double range. Individual vectors can change sign. Repeated eigenvalues or singular values can yield
different orthonormal bases for the same space.

## Symmetric input

The Cholesky factorizations and the symmetric eigensolver need a symmetric matrix. By default they read both triangles,
convert the entries to `double`, and reject a matrix whose triangles then differ at all. That finds mistakes, such as
the wrong matrix. It also rejects a matrix that would be symmetric without rounding. The product F P Fᵀ of a symmetric P
is an example. Its two triangles add the same terms in different orders, so their last digits often differ.

For such a matrix, name the triangle to read. The other one is not read, so it can also hold unrelated values or NaN.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

// The triangles differ in the last digit.
var a = new ReadOnlyTensorSpan<double>([4, 2, 2.0000000000000004, 5], [2, 2]);
var factor = CholeskyFactorization.Create(a, Triangle.Upper); // factors the rows [4, 2], [2, 5]
double[] x = factor.Solve([8, 12]); // [1, 2]
double[] values = SymmetricEigenDecomposition.ComputeEigenvalues(a, Triangle.Upper); // about [2.44, 6.56]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra
open System
open System.Numerics.Tensors

let factor =
    let a = ReadOnlyTensorSpan<float>([| 4.0; 2.0; 2.0000000000000004; 5.0 |], ReadOnlySpan [| 2n; 2n |])
    CholeskyFactorization.Create(&a, Triangle.Upper) // factors the rows [4, 2], [2, 5]

let x = factor.Solve(ReadOnlySpan [| 8.0; 12.0 |]) // [1, 2]
```

The triangle argument is available on `CholeskyFactorization.Create`, `TryCreate` and `CreatePivoted`, and on
`SymmetricEigenDecomposition.Create` and `ComputeEigenvalues`. `Matrix.Gram` and `Matrix.SymmetricRankK` write identical
triangles, so their results need no choice.

## Matrices that may not be positive definite

A Cholesky factorization is also the usual test of whether a symmetric matrix is positive definite. In an optimizer or a
sampler, a "no" is often an ordinary result that leads to another step. `CholeskyFactorization.TryCreate` returns false
for it, and `Create` throws.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

// The second pivot is 1 - 2 × 2 = -3.
var a = new ReadOnlyTensorSpan<double>([1, 2, 2, 1], [2, 2]);
if (!CholeskyFactorization.TryCreate(a, out var factor))
{
    // Add 3 to the diagonal, and try again.
    var shifted = new ReadOnlyTensorSpan<double>([4, 2, 2, 4], [2, 2]);
    factor = CholeskyFactorization.Create(shifted);
}

double[] x = factor.Solve([6, 6]); // about [1, 1]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra
open System
open System.Numerics.Tensors

let factor =
    let a = ReadOnlyTensorSpan<float>([| 1.0; 2.0; 2.0; 1.0 |], ReadOnlySpan [| 2n; 2n |])

    match CholeskyFactorization.TryCreate &a with
    | true, NonNull factor -> factor
    | _ ->
        // Add 3 to the diagonal, and try again.
        let shifted = ReadOnlyTensorSpan<float>([| 4.0; 2.0; 2.0; 4.0 |], ReadOnlySpan [| 2n; 2n |])
        CholeskyFactorization.Create &shifted

let x = factor.Solve(ReadOnlySpan [| 6.0; 6.0 |]) // about [1, 1]
```

Only this result returns false. A matrix that is empty, not square, not symmetric or not finite is still an error,
wherever the fault is. With a [triangle](#symmetric-input), there is no symmetry to check. Rounding can decide the
result for a matrix that is nearly singular.

## Other systems

| Input | Operation | Convention |
| --- | --- | --- |
| General m by n | `LuFactorization.Create(matrix)` | Partial row pivoting. A in `RowPermutation` order equals L U. L is m by k with unit diagonal, U is k by n. |
| Symmetric positive definite | `CholeskyFactorization.Create(matrix)` | A equals L Lᵀ. Both triangles must agree exactly after conversion, unless you [choose one](#symmetric-input). |
| Symmetric positive definite with scaled pivoting | `CholeskyFactorization.CreatePivoted(matrix, relativeTolerance)` | The returned factor represents A with both axes in the returned permutation order. |
| Triangular | `Triangular.Solve(matrix, rhs, destination, Triangle.Lower)` | Use `Triangle.Upper` for upper triangular input. `transpose` and `unitDiagonal` are independent optional flags. |

`GetL()` and `GetU()` return new matrices. LU can factor a matrix with an exact zero pivot, reported by
`HasZeroPivot`. Its solve requires a square matrix with no zero pivot. Rounding can hide a zero pivot, so also check for
a [nearly singular system](#nearly-singular-systems). Cholesky rejects a nonpositive pivot. Standalone triangular solves
ignore the unselected triangle and any implicit unit diagonal.

The last digits of a Cholesky factor can differ slightly between processors. If rounding error alone decides the sign of
a pivot, so can whether `Create` accepts the matrix and what `TryCreate` returns.

A `double` below 2.2e-308 holds fewer digits as it gets smaller. If a diagonal entry is below 1e-302, `Create` and
`CreatePivoted` therefore multiply its row and column by a power of two, factor the result, and divide the row of L by
the same power. This avoids the loss of digits. Rounding can still decide whether a nearly singular matrix is accepted,
and the decision can then differ between two multiples of the same matrix.

LU does not scale the rows. If the entries of a column differ by a factor near 2¹⁰²² or more, a
multiplier can underflow. L then loses precision, and a nonsingular matrix can have a zero pivot.

For Cholesky, `GetLDiagonal(i)` reads one diagonal entry directly. Like `LogDeterminant()`
and the [batched solves](#multiple-right-hand-sides), it avoids a copy of L. A normal input
can give a subnormal or zero output after division by a large pivot.

Scaled diagonal pivoting selects the largest remaining diagonal of the Schur complement relative to the corresponding
original diagonal. The ratio measures the fraction of that variable's variance left after conditioning on earlier
pivots. The factorization fails if no ratio exceeds `relativeTolerance`, a finite value in [0, 1). This screens for
numerical dependence even when input variables have very different scales.

The returned permutation `p[i]` gives the original index of row and column `i` of the permuted system. Apply the same
permutation to the right-hand side before solving, then scatter the solution back to input order.

```csharp
using System;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

var a = new ReadOnlyTensorSpan<double>([1, 2, 0, 2, 5, 0, 0, 0, 1], [3, 3]);
double[] rhs = [5, 12, 3];
var (factor, p) = CholeskyFactorization.CreatePivoted(a, relativeTolerance: 1e-12);
double[] permuted = Array.ConvertAll(p, i => rhs[i]);
factor.Solve(permuted, permuted);
var solution = new double[p.Length];
for (int i = 0; i < p.Length; i++)
{
    solution[p[i]] = permuted[i];
}
// p = [0, 2, 1] and solution = [1, 2, 3]
```

QR, LU, Cholesky and SVD support `Solve(rhs)` and `Solve(rhs, destination)` for repeated solves.
A destination may overlap the vector. It must hold at least the number of output elements.
Standalone triangular solves reject overlap with matrix elements. On failure discard the
destination contents. Values outside the finite double range can produce an overflow exception.

Single-vector triangular substitution uses a vectorized product for rows of adjacent `double` entries and fused
multiply-add for other storage. A transposed solve of order 8 or more with rows of adjacent `double` entries instead
subtracts each solved component from every remaining numerator at once, reading one stored row with vectorized fused
multiply-add. Each numerator then takes its terms in the order that the components are solved, which reverses the
order of a backward solve. The last digits of a solution can therefore depend on the storage layout and the processor's
vector width. If the numerator overflows or becomes zero or subnormal after a nonzero component has been solved, the
solver recomputes that row with exact integer products. It also retries if dividing a nonzero numerator by the diagonal
gives zero, a subnormal value or an overflow. The retry rounds the quotient once to the nearest double, breaking ties
to even. It can allocate memory and uses the already rounded solution components from earlier rows. In a batch, each
right-hand side is checked independently. A batch skips the retry of a zero numerator if a zero entry or component makes
every product zero, as in most rows of a sparse matrix.

For a Cholesky solve used in a dot product, `factor.SolveScaled(rhs).Dot(vector)` retains a separate binary exponent
for each component when needed. This keeps a representable dot product even when a solution entry would round to zero or
overflow. The returned `ScaledLinearSolution` owns its storage and can be reused with multiple vectors in factor order.
`Dot(vector, scale)` applies a finite multiplier before rounding an out-of-range dot product. `GetComponent(i)` returns
the pair `(Value, Exponent)` for computations using the entry as `Value × 2^Exponent`. Ordinary solves use doubles.
When the dot product is at most 2⁻²⁶ times the sum of the product magnitudes, cancellation can hide a significant
residual even when the result is normal. The solver retries such a dot product with exact products. It also retries
when the scaled magnitude reaches `double.MaxValue / 2`, applying the multiplier before rounding the exact sum so that
intermediate rounding cannot hide overflow. Exceptional rows and dot products can allocate temporary integer storage.

## Reproduce the checks

From `numerics/test/Axiotypic.Numerics.Tests/ReferenceValues`, run `uv run --locked linear_algebra.py` to regenerate
`linear_algebra.json`. NumPy supplies reduced QR, Cholesky, least-squares and square solves. SciPy supplies pivoted QR,
LU, triangular solves and independent checks. The .NET suite also checks orthogonality, reconstruction, permutations,
source ownership, vector overlap, nonfinite input and extreme scales.

Run `uv run --locked reciprocal_condition.py` for the reciprocal condition numbers. The script computes each one
exactly, in whole-number arithmetic, and records LAPACK's estimates beside it.

Run `uv run --locked dense_operations.py` for matrix products, symmetric updates,
batched solves and log determinants. NumPy and SciPy check each other before
the script writes the row-major fixtures. The [dense operation benchmarks](benchmarks/Dense-operations-performance.md)
compare products with scalar loops and lower-factor batches with repeated vector solves.

Run `uv run --locked spectral.py` in the same directory to regenerate `svd.json` and `symmetric_eigen.json`. NumPy
supplies singular and eigenvectors. SciPy checks the spectra and supplies minimum-norm solutions and pseudoinverses,
cross-checked against NumPy. The tests compare subspace projectors to allow sign changes and rotations within repeated
spaces. They also check reconstruction, orthogonality, the pseudoinverse identities and truncated solves.

Run `uv run --locked tall_svd.py` to regenerate `tall_svd.json`. mpmath calculates the singular values and minimum-norm
solutions of matrices that are large enough to rotate in blocks, with at least 60 digits. They include columns in very
different units, rows of very different sizes, and dependent and nearly dependent columns. The tests compare each
singular value relative to itself. Other tests compare rotation in blocks with sweeps alone.

Run `uv run --locked scaled_eigen.py` to regenerate `scaled_eigen.json`. mpmath calculates the eigenvalues of symmetric
matrices whose variables have different scales, with at least 60 digits more than the scales span. The tests compare
each eigenvalue relative to itself, and check which method the solver chooses. Other tests compare the reduction with
Jacobi rotations and with matrices whose eigenvalues have a formula.

The [linear algebra benchmarks](benchmarks/Linear-algebra-performance.md) cover factorization, reuse and allocation
costs. The [spectral benchmarks](benchmarks/Spectral-performance.md) measure values, factors, fits and reuse.
