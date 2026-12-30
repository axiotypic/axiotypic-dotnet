# Sparse matrices

`SparseMatrix<T>` stores some entries of a matrix and treats the others as zero. Use it when most entries are zero, as
in the number of times that each document contains each word. For example, 20,000 documents and 50,000 words, with 75
different words in each document, need about 18 MB in double precision. A dense array for the same matrix needs 8 GB.

The matrix stores entries in compressed rows. `ColumnIndices` and `Values` hold the entries in order of row, then
column. Row `i` spans positions `RowOffsets[i]` through `RowOffsets[i + 1] - 1`. Equal offsets mark an empty row.
The matrix is immutable, so several threads can read it at once.

## Create a matrix

```csharp
using Axiotypic.Numerics.LinearAlgebra;

// Two documents and four words. Document 0 contains word 3 twice, so its two entries are added.
int[] documents = [0, 1, 0, 0];
int[] words = [3, 1, 0, 3];
var counts = SparseMatrix.FromCoordinates<double>(2, 4, documents, words, [1, 2, 5, 1]);
int stored = counts.StoredCount; // 3
double value = counts[0, 3]; // 2
foreach (var word in counts.RowColumns(0))
{
    Console.WriteLine(word); // 0, then 3
}
```

| Method | Input |
| --- | --- |
| `SparseMatrix.FromCoordinates` | A row, a column and a value for each entry, in any order. Entries at the same position are added in the order given. |
| `SparseMatrix.FromCompressedRows` | The offsets must start at zero, never decrease and end at the number of entries. Columns must strictly increase within each row. |
| `SparseMatrix.FromDense` | A rank-two tensor. It stores NaN and every value other than zero. |

Each method copies its input, so later changes to your arrays do not affect the matrix. Each checks that every entry is
inside the matrix and throws a `NumericsArgumentException` if one is not. The compressed layout of SciPy's `csr_array`
is the same. Call `sum_duplicates()` there first, which sorts the columns and adds duplicates.

A stored entry can be zero. The first two methods keep a zero that you supply or that a sum produces, and `StoredCount`
includes it.

`FromDense` counts the entries before allocating space for them. It reads contiguous rows directly and gathers strided
rows one at a time. A zero column stride repeats one value across a row, so the method checks just that value. A zero
row stride repeats one row, so the method compresses it once and copies the stored entries for each repetition.

## Multiply

`Matrix.MultiplyVector` and `Matrix.Multiply` accept a sparse matrix on the left and write a dense result. They take the
same α and β arguments as the [dense products](Linear-algebra.md#matrix-products), with the same rules for shapes and
overlap. An argument can transpose the sparse matrix, but there is no `transposeRight`. To transpose the right operand,
pass a view of it with its lengths and strides exchanged.

```csharp
using System.Numerics.Tensors;

var scores = new double[2];
Matrix.MultiplyVector(counts, [1, 10, 100, 1000], scores); // [2005, 20]
var totals = new double[4];
Matrix.MultiplyVector(counts, [1, 1], totals, 1, 0, transpose: true); // [5, 2, 0, 2]

var weights = new ReadOnlyTensorSpan<double>(new double[] { 1, 0, 0, 1, 1, 1, 0, 2 }, [4, 2]);
var output = new TensorSpan<double>(new double[4], [2, 2]);
Matrix.Multiply(counts, weights, output); // rows [5, 4], [0, 2]

// The transpose of a 2 by 4 matrix, whose rows are 4 elements apart.
double[] storage = [1, 0, 1, 0, 0, 1, 1, 2];
var transposed = new ReadOnlyTensorSpan<double>(storage, [4, 2], [1, 4]);
Matrix.Multiply(counts, transposed, output); // rows [5, 4], [0, 2]
```

An unstored entry adds nothing to a product, even where the other operand is NaN or infinite. A stored zero times
NaN or infinity gives NaN, as it would in a dense product.

The products do not allocate once the shared array pool holds enough scratch storage. A product with a vector needs at
most one value for each column of the sparse matrix. A product with a dense matrix needs at most 2,048 values, unless
the sparse matrix is transposed. Then it needs up to 32 for each column of the sparse matrix, and 32 more.

## Select rows and scale columns

`SelectRows` copies rows in the order given and can repeat them, for example to take the training rows of a
cross-validation fold. `ScaleColumns` multiplies each column by a factor. Both return a new matrix.

```csharp
var reordered = counts.SelectRows([1, 0]);
var scaled = counts.ScaleColumns([1, 1, 1, 0.5]); // Row 0 now holds 5 and 1.
```

Scaling keeps the same stored positions, even when a product is zero. Subtracting a nonzero mean would turn every
unstored zero into a nonzero entry. To center a column in a linear model, subtract its mean times its coefficient from
the result of the product.

## F# example

Wrap an array literal in `ReadOnlySpan`.

```fsharp
open System
open Axiotypic.Numerics.LinearAlgebra

let counts =
    SparseMatrix.FromCoordinates(
        2,
        4,
        ReadOnlySpan [| 0; 1; 0; 0 |],
        ReadOnlySpan [| 3; 1; 0; 3 |],
        ReadOnlySpan [| 1.; 2.; 5.; 1. |]
    )

let scores = Array.zeroCreate<double> 2
Matrix.MultiplyVector(counts, ReadOnlySpan [| 1.; 10.; 100.; 1000. |], Span scores) // [2005, 20]
```

## Solve a least-squares problem

Use `SparseLeastSquares.Solve` to minimize the length of the residual r = b − Ax. Supply a nonempty
`SparseMatrix<double>` with a column for each coefficient, including any intercept, and one response per row.
All stored values and responses must be finite. The solver copies the response and leaves both inputs unchanged.

For example, suppose two measurements give 1 and 2, but a measurement of their sum gives 4. With equal weights,
the best fit splits the discrepancy equally among the three measurements.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

var design = SparseMatrix.FromCompressedRows<double>(3, 2, [0, 1, 2, 4], [0, 1, 0, 1], [1, 1, 1, 1]);
var fit = SparseLeastSquares.Solve(design, [1, 2, 4], maxIterations: 20);
if (fit.Converged)
{
    var x = fit.Coefficients; // [4/3, 7/3]
}
```

```fsharp
open System
open Axiotypic.Numerics.LinearAlgebra

let design =
    SparseMatrix.FromCompressedRows(
        3, 2, ReadOnlySpan [| 0; 1; 2; 4 |], ReadOnlySpan [| 0; 1; 0; 1 |], ReadOnlySpan [| 1.; 1.; 1.; 1. |])

let fit = SparseLeastSquares.Solve(design, ReadOnlySpan [| 1.; 2.; 4. |], maxIterations = 20)
if fit.Converged then
    printfn "%A" (fit.Coefficients.ToArray()) // [| 4/3; 7/3 |] to rounding
```

After two iterations the residual is [−1/3, −1/3, 1/3] to rounding. It has length 1/√3, but its dot product with
each column is zero. The solver stops with `Status` equal to `NormalResidualTolerance`.

### Read the stopping reason

Choose `designTolerance` and `responseTolerance` to reflect the relative uncertainty in A and b. Both default to
10⁻¹⁰ and must be finite and nonnegative. With these tolerances denoted by α and β, LSQR checks the following
conditions in order after each iteration.

| Status | Test | Meaning |
| --- | --- | --- |
| `ResidualTolerance` | ‖r‖ ≤ α ‖A‖ ‖x‖ + β ‖b‖ | The equations are compatible within tolerance. |
| `NormalResidualTolerance` | ‖Aᵀr‖ ≤ α ‖A‖ ‖r‖ | Even for inconsistent equations, the residual is nearly orthogonal to the columns. |
| `IterationLimit` | `Iterations` reaches `maxIterations` (default 1,000) | The result holds the last iterate and `Converged` is false. |

The vectors use Euclidean lengths. LSQR estimates the Frobenius norm of A and the lengths `ResidualNorm` (‖r‖) and
`NormalResidualNorm` (‖Aᵀr‖) from the iteration. Rounding can make the estimates differ from lengths computed from
the returned coefficients. To check them, copy b into a vector, subtract Ax with `Matrix.MultiplyVector` and multiply
the result by A with `transpose: true`. An estimated length can round to zero or infinity. An overflow in a sparse
product or coefficient can throw `OverflowException`.

If b or Aᵀb is zero, the zero vector solves the problem in zero iterations. Pass a `cancellationToken` to stop with
`OperationCanceledException`. The solver checks between products, so an ongoing product can finish first.

LSQR starts at zero and builds its iterates from products with Aᵀ. In exact arithmetic this selects the shortest
least-squares solution for a wide or rank-deficient design at full convergence. Early stopping and rounding can
change the coefficients. A small residual alone gives little assurance about individual coefficients when columns
have very different scales or nearly depend on one another. For a numerical rank and an explicit cutoff on singular
values, use [dense minimum-norm least squares](Least-squares.md#minimum-norm-solutions) when the design fits.

### Compare LSQR and LSMR

[LSQR](https://doi.org/10.1145/355984.355989) and [LSMR](https://arxiv.org/abs/1006.0758) both use products with
A and Aᵀ. LSQR minimizes the residual norm over the current search space. LSMR minimizes the normal residual norm,
which can let it stop earlier on noisy data. We chose LSQR because it needs one fewer vector of column length and
matched LSMR's iteration counts in the comparison below.

The [reference script](test/Axiotypic.Numerics.Tests/ReferenceValues/sparse_least_squares.py) compares SciPy 1.18.1
[`lsqr`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.sparse.linalg.lsqr.html) and
[`lsmr`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.sparse.linalg.lsmr.html) on 2,048 rows and 256
columns. Each row combines three neighboring coefficients with weights 4, −2 and 1. The noisy cases add 1 to the first
half of the responses and subtract 1 from the second half, leaving the exact solution unchanged. Both tolerances
are 10⁻⁸, with a limit of 1,000 iterations and the condition limit disabled.

| Design | LSQR iterations | LSMR iterations | LSQR ‖r‖ | LSMR ‖r‖ | LSQR ‖Aᵀr‖ | LSMR ‖Aᵀr‖ |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Compatible | 20 | 20 | 3.23e−5 | 3.58e−5 | 4.03e−4 | 3.60e−4 |
| Noisy | 24 | 24 | 45.25 | 45.25 | 1.90e−5 | 1.66e−5 |
| Noisy, columns scaled by 1 through 8 | 37 | 37 | 45.25 | 45.25 | 6.01e−5 | 5.82e−5 |

The table uses norms recomputed from the coefficients. Each solver recovered every coefficient within 10⁻⁴.

### Storage during a solve

LSQR keeps one vector with an entry per row and three with an entry per column, including the solution. The transpose
product rents one more vector with an entry per column. The solver never forms Aᵀ or AᵀA. Each iteration visits the
stored entries at most twice, and the number of vectors stays fixed as iterations accumulate.

The [storage test](test/Axiotypic.Numerics.Tests/SparseLeastSquaresTests.cs) uses 16,384 columns and two entries per
row. It repeats the rows [2, 1] and [1, 2] in disjoint pairs of columns. The responses alternate between 5 and 4, so
each pair of coefficients should be [2, 1]. The two distinct singular values make this a short solve even at this size.

| Rows | Stored entries | Dense equivalent | Iterations | Bytes allocated by the solve |
| ---: | ---: | ---: | ---: | ---: |
| 65,536 | 131,072 | 8 GiB | 2 | 917,648 |
| 131,072 | 262,144 | 16 GiB | 2 | 1,441,936 |

These are median managed allocations over nine calls after warmup on Windows x64 with .NET 11 in Debug. They include
the result and exclude the input and storage reused from the array pool. Doubling the rows added 524,288 bytes,
exactly one double for each extra row. To repeat the measurement, run the slow test with detailed output.

```shell
dotnet test --project numerics/test/Axiotypic.Numerics.Tests --filter-class Axiotypic.Numerics.SparseLeastSquaresTests --filter-trait "Tier=Slow" --output Detailed
```

## Choose between sparse and dense

For a fixed shape, a sparse product costs more as the number of stored entries grows. A dense product usually costs
less per multiplication, but also multiplies every zero.

[SparseProductBenchmarks](benchmarks/Axiotypic.Numerics.Benchmarks/SparseProductBenchmarks.cs) multiplies the same
random matrix, with 2,000 rows and 2,000 columns, in both forms by a vector or by a dense matrix of 4 or 32 columns.
Times are the mean ± standard deviation in milliseconds, in double precision, on one thread of a shared 4-core Intel
Xeon virtual machine at 2.30 GHz, with Linux x64 and .NET 11.

| Stored entries | Right operand | Dense (ms) | Sparse (ms) | Sparse / dense |
| ---: | --- | ---: | ---: | ---: |
| 1% | Vector | 1.11 ± 0.03 | 0.024 ± 0.000 | 0.02 |
| 1% | Transposed, vector | 1.04 ± 0.02 | 0.036 ± 0.001 | 0.03 |
| 1% | 4 columns | 1.57 ± 0.05 | 0.151 ± 0.002 | 0.10 |
| 1% | Transposed, 4 columns | 2.54 ± 0.08 | 0.161 ± 0.001 | 0.06 |
| 1% | 32 columns | 6.32 ± 0.28 | 0.528 ± 0.009 | 0.08 |
| 1% | Transposed, 32 columns | 12.08 ± 0.08 | 0.544 ± 0.006 | 0.05 |
| 10% | Vector | 1.08 ± 0.01 | 0.221 ± 0.003 | 0.21 |
| 10% | Transposed, vector | 1.04 ± 0.04 | 0.240 ± 0.006 | 0.23 |
| 10% | 4 columns | 1.60 ± 0.03 | 1.13 ± 0.01 | 0.71 |
| 10% | Transposed, 4 columns | 2.69 ± 0.11 | 1.13 ± 0.01 | 0.42 |
| 10% | 32 columns | 4.94 ± 0.16 | 3.08 ± 0.05 | 0.62 |
| 10% | Transposed, 32 columns | 12.61 ± 0.32 | 4.05 ± 0.06 | 0.32 |
| 50% | Vector | 1.06 ± 0.02 | 1.02 ± 0.02 | 0.96 |
| 50% | Transposed, vector | 1.10 ± 0.04 | 1.24 ± 0.07 | 1.13 |
| 50% | 4 columns | 1.55 ± 0.02 | 5.57 ± 0.07 | 3.60 |
| 50% | Transposed, 4 columns | 2.48 ± 0.04 | 5.57 ± 0.11 | 2.24 |
| 50% | 32 columns | 5.10 ± 0.26 | 14.80 ± 0.11 | 2.90 |
| 50% | Transposed, 32 columns | 11.88 ± 0.65 | 17.83 ± 0.22 | 1.50 |

At 1% and 10% the sparse product took less time in every case. At 50% it took 0.96 to 1.13 times as long for a vector
and 1.5 to 3.6 times as long for the others. The crossing point depends on the processor and the shapes, so measure
your own case if more than about a tenth of the entries are nonzero.

Each entry needs 12 bytes in double precision, 8 for the value and 4 for the column. The offsets need 4 bytes per
row and 4 more for the end. If more than two thirds of the entries are stored, the values and columns alone take
more space than a dense matrix. In single precision that threshold falls to half.

To repeat the measurements, run this command from the repository root:

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*SparseProductBenchmarks*" --inProcess --iterationTime 100 --maxIterationCount 16
```

## Limits

* The number of stored entries must fit in one array, so there can be at most about 2.1 billion.
* There are no products of two sparse matrices, sums or sparse factorizations. There is no method that returns a dense
  copy, because one can need far more memory than the sparse matrix.
* The regression models in Statistics take dense input. In MachineLearning,
  [sparse ridge regression](../learning/src/Axiotypic.MachineLearning/README.md#fit-features-that-are-mostly-zero) and
  [binary classifiers](../learning/src/Axiotypic.MachineLearning/README.md#predict-one-of-two-labels) accept a
  `SparseMatrix<double>`.
* Reading one entry with `matrix[row, column]` searches the row. To read many, go through `RowColumns` and `RowValues`.

## Reproduce the checks

From `numerics/test/Axiotypic.Numerics.Tests/ReferenceValues`, run `uv run --locked sparse_matrices.py` to regenerate
`sparse_matrices.json`. SciPy supplies the entries, products, selected rows and scaled columns, and NumPy checks each
one with a dense array.

Run `uv run --locked sparse_least_squares.py` in the same directory to repeat the comparison and regenerate
`sparse_least_squares.json`. For the small designs, NumPy 2.6.0 supplies the dense minimum-norm solutions with
`linalg.lstsq`. The tests allow absolute errors of 2 × 10⁻¹¹ in the coefficients and both norms with solver tolerances
of 10⁻¹³. For the column scaled by 10⁻⁴, the coefficient tolerance is 2 × 10⁻⁸ to allow for amplification of rounding.
The .NET tests read the saved values offline.
