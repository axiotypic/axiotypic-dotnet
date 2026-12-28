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
* There are no products of two sparse matrices, sums, factorizations or solvers. There is no method that returns a dense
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
