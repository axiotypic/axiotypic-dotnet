# Statistics along a tensor dimension

`TensorStatistics` reduces one dimension of a `ReadOnlyTensorSpan<T>` of any positive rank.
For example, a sensor records two channels at three times in each of two batches. Reducing
dimension 1 gives a mean for each batch and channel.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using System.Numerics.Tensors;

int[] samples = [1, 10, 2, 20, 3, 30, 4, 40, 5, 50, 6, 60];
var input = samples.AsReadOnlyTensorSpan([2, 3, 2]);
Span<double> output = stackalloc double[4];

TensorStatistics.Mean(input, 1, output);              // [2, 20, 5, 50]
TensorStatistics.StandardDeviation(input, 1, output); // [1, 10, 1, 10]
```

Dimensions start at zero. Remove the selected dimension from the shape and multiply the remaining lengths to size the
destination. Results follow row-major order with the last remaining index changing fastest. Reducing a vector writes one
value. On a matrix, dimension 0 gives column statistics and dimension 1 gives row statistics.

| Method | Minimum vector length | Result |
| --- | ---: | --- |
| `SumChecked` | 0 | Sum with checked conversion to double, zero for an empty vector |
| `Mean` | 1 | Arithmetic mean |
| `Variance`, `StandardDeviation` | 2 | Sample statistic with divisor n − 1 |
| `PopulationVariance`, `PopulationStandardDeviation` | 1 | Population statistic with divisor n |
| `Skewness` | 3 | Adjusted Fisher–Pearson coefficient |
| `PopulationSkewness` | 1 | Third standardized moment |
| `Kurtosis` | 4 | Bias-corrected excess kurtosis |
| `PopulationKurtosis` | 1 | Fourth standardized moment minus three |

The span kernels determine precision and missing-value behavior. A missing value affects only vectors that contain
it. Skewness and kurtosis are NaN for constant vectors. A standard deviation can remain finite and nonzero when the
corresponding variance overflows or underflows. The sum follows IEEE double overflow rules.

An invalid dimension throws `ArgumentOutOfRangeException`. Short samples, insufficient destination space and overlap
with an input element throw `NumericsArgumentException`. The output may use padding in the input buffer. Extra
destination elements stay untouched. A zero-length **remaining** dimension gives zero results. A vector length or a
number of results above `int.MaxValue` throws `OverflowException`.

## Traversal and performance

The [benchmark measurements](benchmarks/Tensor-reductions-performance.md) compare
contiguous and strided vectors with scalar and span baselines.

The implementation reads each vector in logical order, including on transposed, padded, sliced and broadcast inputs. It
borrows unit-stride vectors directly and reuses one pooled buffer for other strides. The means, variances and standard
deviations of `double` vectors that start at neighboring elements, such as the columns of a matrix, need no buffer.
As many of them as a SIMD register holds are reduced together. A vector left over, or one that needs a more careful
calculation, still goes through the buffer. So do the vectors of a tensor that is too large for this to be faster.

The implementation keeps each value in the original element type so the variance kernel can distinguish nearby
large integers. The SIMD path for `int` means and sums widens to `long` when the vector has at most 2²² elements.
This bound keeps all partial sums exactly representable in double precision. Means, variances and standard
deviations of `double` vectors use eight running sums with SIMD. They add in a fixed order, so the results do not
depend on the processor or the layout.

Run the allocation and timing benchmarks from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*TensorReductionBenchmarks*"
```

Each call reduces 128 vectors of length 16 or 1,024. Both layouts hold the same values.
Contiguous vectors use shape `[4, 32, length]` and dimension 2. Interleaved vectors use
`[4, length, 32]` and dimension 1. The mean baseline uses scalar integer addition widened
to `long`. The variance baseline calls the double span kernel once per contiguous vector.

## Reference values

The .NET tests read the checked-in JSON fixture. To regenerate it with NumPy and SciPy,
run the following from the repository root.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked tensor_reductions.py
```
