# Axiotypic.Numerics

`Stats` provides descriptive statistics, correlations and checked sums for arrays, spans and tensor spans.
`SeriesPrimitives` provides them for series, with element-wise math, and `Sequence` accepts `IEnumerable<T>` inputs.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because comparisons such as `GreaterThan` can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

Call the methods of `Stats` on the values or by name:

```csharp
using Axiotypic.Numerics;

double[] before = [12.1, 11.4, 13.0, 12.6, 11.9];
double[] after = [13.2, 12.0, 13.9, 13.1, 12.7];
int[] counts = [1, 2];

double mean = before.Mean();                              // 12.2
double same = Stats.Mean(before);                         // 12.2
double pearson = Stats.PearsonCorrelation(before, after); // 0.9410934867759008
double kept = counts.Mean<int, double>();                 // 1.5
int truncated = counts.Mean();                            // 1
```

```fsharp
open System
open Axiotypic.Numerics

let before = [| 12.1; 11.4; 13.0; 12.6; 11.9 |]
let mean = Stats.Mean<float>(ReadOnlySpan before) // 12.2
```

In C#, the first form works on an array, a `Span<T>`, a `ReadOnlySpan<T>` or a `ReadOnlyTensorSpan<T>`. For a `List<T>`,
call `Sequence.Mean(list)`. In F#, call the methods by name and pass a `ReadOnlySpan`. The overloads of `Median` that take
a comparer sort your values in place, so you can call them only by name.

A method writes to a caller's span or returns a value. Median, quantiles, `Describe`, the correlation ratio and every
correlation except Pearson's rent scratch buffers. Mode builds a frequency table, and the correlation ratio builds a
table of groups. `SpanPrimitives` compares spans for element-wise equality by operator. For element-wise math over spans,
call `TensorPrimitives` directly.

`SeriesPrimitives` accepts series for those statistics. Its element-wise operations create a new series, keep the name
and drop categories and value labels. To write into an existing buffer or to work in place, call `TensorPrimitives`
with `AsSpan()` and `AsReadOnlySpan()`.

## Statistics on integers

Use `MeanAsDouble`, `VarianceAsDouble` and `PopulationVarianceAsDouble` to keep fractions. The same names work on
series, on arrays and spans, and on sequences through `Sequence`.

```csharp
using Axiotypic.Numerics;

var x = Series.Wrap([1, 2]);
double mean = x.MeanAsDouble();                     // 1.5
double sample = x.VarianceAsDouble(mean);           // 0.5
double population = x.PopulationVarianceAsDouble(); // 0.25
double lower = x.Quantile<int, double>(0.25);       // 1.25
double same = x.Variance<int, double>();            // 0.5
int truncated = x.Mean();                           // 1
```

```fsharp
open Axiotypic.Numerics

let x = Series.Wrap [| 1; 2 |]
let mean = x.MeanAsDouble()                           // 1.5
let sample = x.VarianceAsDouble(System.Nullable mean) // 0.5
let population = x.PopulationVarianceAsDouble()       // 0.25
let lower = x.Quantile<int, float>(0.25)              // 1.25
let same = x.Variance<int, float>()                   // 0.5
let truncated = x.Mean<int>()                         // 1
```

| Statistic | Divisor or rule | NumPy | R |
| --- | --- | --- | --- |
| Sample variance | `n - 1` | `np.var(x, ddof=1)` | `var(x)` |
| Population variance | `n` | `np.var(x, ddof=0)` | `mean((x - mean(x))^2)` |
| Lower quartile | Linear interpolation | `np.quantile(x, 0.25, method="linear")` | `quantile(x, 0.25, type = 7)` |

Omit the mean to have variance compute it. A supplied mean sets the center of the squared deviations. For these
integers, `x.Mean()` truncates to 1, so passing it gives a sample variance of 1. The generic calls
`x.Mean<int, double>()` and `x.Variance<int, double>()` also keep fractions, but the latter accepts only an integer
center. For F# arrays with units, use `Measured.mean` and `Measured.variance` in `Axiotypic.Numerics.FSharp`.

With LINQ in scope, `series.Sum()` still uses series arithmetic. For `[int.MaxValue, 1]` it wraps to `int.MinValue`.
Both `series.SumChecked()` and LINQ's `series.AsEnumerable().Sum()` throw `OverflowException`. For
`[1.0, double.NaN, 3.0]`, both series extrema return NaN. LINQ's `Max()` returns 3 and its `Min()` returns NaN.

## Namespaces

| Namespace | Contents |
| --- | --- |
| `Axiotypic.Numerics` | Series, data frames, and summaries such as `Mean`, `Quantile` and `PearsonCorrelation` |
| `Axiotypic.Numerics.LinearAlgebra` | [Matrices and factorizations](#dense-linear-algebra), [sparse matrices](#sparse-matrices) and [least squares](#least-squares-and-multiple-linear-regression) |
| `Axiotypic.Numerics.RandomNumbers` | [Random number generators and their streams](#random-numbers-and-sampling) |
| `Axiotypic.Numerics.Distributions` | [Probability distributions](#distributions) |
| `Axiotypic.Numerics.Statistics` | [Hypothesis tests](#hypothesis-tests), [tests of an even spread](#tests-of-an-even-spread), [bootstrap, jackknife and permutation tests](#bootstrap-jackknife-and-permutation-tests), [linear regression](#simple-linear-regression), the [shape of a sample](#shape-of-a-sample), [density curves](#density-curves), and measures for [columns](#every-pair-of-columns) and [tables of counts](#tables-of-counts) |
| `Axiotypic.Numerics.Optimization` | [Optimization and root finding](#optimization-and-root-finding) |
| `Axiotypic.Numerics.Integration` | [Numerical integration](#numerical-integration) |
| `Axiotypic.Numerics.DifferentialEquations` | [Ordinary differential equations](#ordinary-differential-equations) |
| `Axiotypic.Numerics.SignalProcessing` | [Fourier transforms, convolution and correlation](#fourier-transforms-convolution-and-correlation) |
| `Axiotypic.Numerics.Serialization` | [JSON](#json) |

## Tensor spans

A series exposes its storage through `AsTensorSpan()` and `AsReadOnlyTensorSpan()`. Supply lengths and strides
to select a view. Strides count elements. An empty series gives a rank-one view of length zero and can be
shaped, for example, as `[0, 2]`. A null series gives the default tensor span (rank zero).

```csharp
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

var data = Series.Create([1d, 10d, 3d, 20d, 5d, 30d]);
var x = data.AsReadOnlyTensorSpan([3], [2]); // 1, 3, 5
var mean = x.Mean();                        // 3
var fit = LinearRegression.Fit(data.AsReadOnlyTensorSpan([3, 2]));
var output = new double[600];
NormalDistribution.Standard.Sample(output.AsTensorSpan([100, 6]), new Philox(42));
```

- Statistics, correlations, t-tests, goodness of fit, Shapiro–Wilk, PIT values, statistical resampling and
  `NaNumberPrimitives` take rank-one samples. Pass a `ReadOnlyTensorSpan<T>` for generic type inference. On a writable
  view, call `view.AsReadOnlyTensorSpan()`. Contiguous samples use the span kernels directly. Strided samples
  can use a pooled copy in logical order so that rounding, ties and missing-value rules stay the same.
- `Quantiles` writes to a span or a rank-one tensor. A writable tensor passed to the in-place median
  overload is sorted only at its logical positions. NA addition permits an exact input view as the destination.
- `Series.Create` and `ReadOnlySeries.Create` copy a rank-one tensor. `Matrix.Create` copies a rank-two tensor, taking
  its dimensions from the view. `AsTensorSpan()` and `AsReadOnlyTensorSpan()` expose a matrix without copying. They
  throw an `InvalidOperationException` if its rows are not contiguous, as in part of a larger matrix. `TryAsTensorSpan`
  and `TryAsReadOnlyTensorSpan` return false instead. The read-only matrix exposes only the read-only view.
- `ChiSquaredTest.Independence` and `ContingencyTableStatistics` read a rank-two table. `LinearRegression.Fit` takes two
  rank-one samples or a single tensor with one row per pair and columns X and Y, as returned by `points.ToTensorSpan()`.
- `Fill` and distribution `Sample` write any rank in logical row-major order, with the last index changing
  fastest. Skipped storage consumes no draws. Writable destinations must have distinct elements.

A factorization reads a matrix through its view, so it needs no copy of your own. In F#, bind the view to a local name
and pass its address.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

var covariances = new NumericMatrix<double>([4, 2, 2, 5], 2, 2);
var cholesky = CholeskyFactorization.Create(covariances.AsReadOnlyTensorSpan());
NumericMatrix<double> lower = cholesky.GetL(); // rows [2, 0] and [1, 2]
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

let covariances = NumericMatrix [| [| 4.0; 2.0 |]; [| 2.0; 5.0 |] |]

let cholesky =
    let view = covariances.AsReadOnlyTensorSpan()
    CholeskyFactorization.Create &view

let lower = cholesky.GetL() // rows [2, 0] and [1, 2]
```

To compare contiguous and strided views with the span equivalents, run from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*TensorSpanBenchmarks*"
```

## Mode and variance

Mode requires at least one value. A missing value makes the mode missing too. For example, the mode of 1, 2, 2 and
NaN is NaN. A missing value is one that the element type reports as `IsNaN`, which covers floating NaN and the NA of
`NaInt<T>` and `NaFloat<T>`. `Mode` needs `INumberBase<T>`, which `NaValue<T>` lacks. Other values are compared with
`EqualityComparer<T>.Default`. For tied final frequencies, the first value to reach that frequency wins. The result
is converted only after the mode is chosen. The input is read at most once, stopping at the first missing value, and
the count map uses memory proportional to its distinct values. Above 1,000 distinct values the map uses hash codes
with random keys, so values chosen to share a hash code cannot make mode take quadratic time. That does not hold for
`BigInteger` or a number type of your own, which keep their own hash codes.

Sample variance requires at least two values and divides the sum of squared deviations by `n - 1`. Population variance
requires at least one value and divides by `n`. Both use a supplied mean as the center, reuse available spans and
materialize other input sequences once. Mean and variance use checked arithmetic, so choose an integer type wide enough
for intermediate sums, differences and squares. IEEE NaN and infinity follow the arithmetic of the selected result type.

A mean, variance or standard deviation with a `double`, `float`, `Half`, `BFloat16` or `Decimal32` result is computed in
`double`. So is a mean or variance with the NA form of one. If every value is finite in `double`, so is the arithmetic
mean, even when the sum overflows. A mean with a `Decimal32` result adds decimals, and integers of up to 64 bits, in
`Decimal128` if a `double` would round them. For `double` values, with or without NA, the mean adds value i to running
sum i mod 8. The eight sums combine in a fixed order. The values after the last whole block of eight are added from
left to right in a sum of their own, which is added last. Variance and standard deviation add the squared deviations
in the same way. The results have the same bits on every processor and for a span, series, tensor or sequence of the
same values. Fewer than eight values, and other element types, add from left to right. Variance and standard deviation
preserve differences between neighboring large integers, including when you supply the mean for variance. The variance
itself can still overflow or round to zero. In `decimal`, `Decimal64` and `Decimal128`, a variance or standard deviation
is corrected for the rounding of its mean. Geometric and harmonic means with a `Half`, `BFloat16`, `float` or
`Decimal32` result also accumulate in `double`.

An integer or `decimal` result cannot hold NaN or NA. Mode, mean, median, variance, harmonic mean and checked sum then
throw `OverflowException` with a message that says the input contains a missing value. A number outside the result
type's range throws the same exception with its own overflow message. If an input has both faults, the message names the
one reached first. Choose a result type such as `double` or `NaInt<T>` to get a missing result instead.

## Floating-point summation

The floating-point `SumChecked` overloads accept four `SummationCompensation` values.

| Method | Evaluation |
| --- | --- |
| `None` | Tensor sum for a span of the result type. Otherwise left to right |
| `Pairwise` | Adjacent equal-sized blocks merge into a binary tree. Remaining blocks combine largest first |
| `KahanBabushka` | A running sum with Kahan's subtraction correction |
| `KahanBabushkaNeumaier` | A running sum and Neumaier's correction for larger addends |

The overloads without a method always add from left to right. For a span of the result type, `None` is faster but adds
in another order, so its result can differ. The difference can be large if large values cancel.

Compensated sums use the same order for span and sequence inputs. The streaming pairwise method retains at most
64 partial sums. Empty inputs return zero. NaN propagates. A lone infinity keeps its sign, and opposite infinities
produce NaN. An unknown method is rejected even for empty input.

A subtotal can overflow even when the final sum fits. A sum from left to right then stays infinite, or becomes NaN if
an infinity of the other sign follows. A tensor sum retries if it overflows. A pairwise sum keeps a second sum as it
goes, so it can recover without reading the input twice. For `Decimal64` and `Decimal128`, the second sum counts whole
multiples of the largest finite value separately. For the other built-in types it works at a smaller scale, which can
round the smallest values to zero.

## Quantiles

`Quantile` takes one probability from 0 to 1. `Quantiles` takes several, or divides the data into equal
intervals and returns the cut points. `QuantileMethod` names the nine methods of Hyndman and Fan as NumPy
does. The default is `Linear`, which is also the default in NumPy and R.

Positions outside the sample take its smallest or largest value. They are not extrapolated. A singleton
repeats its value at each cut point. A missing value makes every quantile NaN. Name the result type for an
integer or NA input, as in `series.Quantile<NaInt<int>, double>(0.9)`.

`Stats.Quantiles` writes results in the order of the probabilities. The destination may overlap
the sample or the probabilities. A shifted overlap with the probabilities needs a temporary copy.

For a `double` midpoint between wide integers or decimals of opposite signs, `Median`, `Quantile` and `Describe`
add the values before conversion. For example, `Stats.Median<long, double>([long.MinValue, long.MaxValue])` gives
−0.5. Converting the two values first would give zero.

## Skewness, kurtosis and Describe

`Skewness` and `Kurtosis` are the sample forms, as `Variance` is. They need at least three and four values.
`PopulationSkewness` and `PopulationKurtosis` are the uncorrected forms, which SciPy returns by default.
Kurtosis is excess kurtosis, so a normal distribution has a kurtosis of zero. Data whose values are all the
same has neither, and gives NaN.

`Describe` returns the count, mean, sample standard deviation, extrema, quartiles, skewness and kurtosis. A statistic
that needs more values than the sample has is NaN. A missing value makes every statistic except the count NaN.
`Console.WriteLine` shows the result as a table with a line for each statistic.

## Shape of a sample

These statistics are for figures and summaries. They are in `Axiotypic.Numerics.Statistics`, and each accepts a span,
a rank-one tensor or a series.

| Call | Result |
| --- | --- |
| `EmpiricalDistribution.Create(sample)` | The share of the values at or below each point |
| `SampleShape.QuantileDots(sample, count)` | Positions of dots that each stand for an equal share of the values |
| `SampleShape.BinEdges(sample)` | Edges for the bins of a histogram |
| `SampleShape.MedianAbsoluteDeviation(sample)` | The median distance of the values from their median |
| `SampleShape.InterquartileRange(sample)` | The distance between the quantiles at 0.25 and 0.75 |

```csharp
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

double[] sample = [3, 1, 2, 3, 3];
var distribution = EmpiricalDistribution.Create(sample);
// Points: 1, 2, 3. Probabilities: 0.2, 0.4, 1.
var share = distribution.CumulativeProbability(2.5);                       // 0.4
var weighted = EmpiricalDistribution.Create([5, 1, 5], [1.0, 2.0, 1.0]);   // 0.5 at 1, and 1 at 5
var dots = SampleShape.QuantileDots([4, 1, 3, 2], 4);                      // 1.375, 2.125, 2.875, 3.625
var edges = SampleShape.BinEdges(sample);                                  // 0.5, 1.5, 2.5, 3.5

double[] skewed = [1, 2, 3, 4, 100];
var deviation = SampleShape.MedianAbsoluteDeviation(skewed);               // 1
var likeSigma = SampleShape.MedianAbsoluteDeviation(skewed, matchNormal: true); // 1.4826
var range = SampleShape.InterquartileRange(skewed);                        // 4 - 2 = 2
```

```fsharp
open System
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics

let sample = [| 3.0; 1.0; 2.0; 3.0; 3.0 |]
let distribution = EmpiricalDistribution.Create(ReadOnlySpan sample)
let share = distribution.CumulativeProbability 2.5
let dots = SampleShape.QuantileDots(ReadOnlySpan sample, 20)
let edges = SampleShape.BinEdges(ReadOnlySpan sample)
let likeSigma = SampleShape.MedianAbsoluteDeviation(ReadOnlySpan sample, matchNormal = true)
let range = SampleShape.InterquartileRange(ReadOnlySpan sample, QuantileMethod.Weibull)
```

**Empirical distribution.** Equal values make one point with one larger step. Weights must be finite and nonnegative,
with at least one positive weight. Only their ratios matter. A missing value throws even when its weight is zero.

**Quantile dots.** Dot `i` of `n`, counting from one, is the quantile at `(i - 1/2)/n`. With 20 dots, each stands for 5%
of the values. To put each dot on a value of the sample, use `QuantileMethod.InvertedCdf`.

**Bins.** The bins hold every value of the sample. In Plot, pass the edges to `Bins.Edges`. If all values are whole
numbers with magnitude below 2⁵¹, the bins are one wide and centered on whole numbers. If this needs more than 1,000
bins, the width increases to a larger whole number. Other samples get equally spaced edges following `bins="auto"` in
NumPy 2.5, up to 1,000 bins. A missing or infinite value throws an exception.

**Median absolute deviation.** It is not scaled unless you set `matchNormal`. The result then estimates the standard
deviation of normal data. R's `mad` scales by default, by 1.4826. This uses the same factor with more digits.

**Interquartile range.** The rule for the two quantiles is `Linear` unless you name another. R's `IQR` has the same
default. A missing value makes this, the median absolute deviation and every dot NaN.

## Density curves

`KernelDensity.Estimate` turns a sample into a smooth curve that shows its shape. It replaces each value by a normal
curve centered on it, and averages them. The area under the result is 1 to within 0.0001.

```csharp
using Axiotypic.Numerics.Statistics;

double[] deviations = [0.2, 0.4, 0.5, 0.9, 1.1, 1.6, 2.5];
var curve = KernelDensity.Estimate(deviations, new KernelDensityOptions { Lower = 0 });
ReadOnlyMemory<double> x = curve.Points;   // 512 points from 0 to about 4.14
ReadOnlyMemory<double> y = curve.Heights;
var bandwidth = curve.Bandwidth;           // 0.4096
var mode = curve.Mode;                     // 0.1975, the position of the highest peak
```

```fsharp
open System
open Axiotypic.Numerics.Statistics

let deviations = [| 0.2; 0.4; 0.5; 0.9; 1.1; 1.6; 2.5 |]
let curve = KernelDensity.Estimate(ReadOnlySpan deviations, KernelDensityOptions(Lower = 0.0))
let mode = curve.Mode // 0.1975
```

- **Limits.** Set `Lower` or `Upper` if the quantity has a limit, such as zero for a standard deviation. Without one, the
  curve goes past the limit and shows values that cannot occur. With one, the part of each normal curve that would
  fall outside is [reflected back inside](https://doi.org/10.1080/03610928508828965). The curve is then flat at the limit,
  so it is less accurate there if the true density is steep.
- **Bandwidth.** This is the standard deviation of each normal curve. A larger one gives a smoother result and hides
  more detail. The default, `BandwidthRule.Silverman`, is equation 3.31 of
  [Silverman (1986)](https://doi.org/10.1201/9781315140919), which R calls `nrd0`. `BandwidthRule.NormalReference` is best
  for a normal population, and is wider.
- **Separate peaks.** Those two rules choose a bandwidth that is too wide for them. `BandwidthRule.SheatherJones`, the
  method of [Sheather and Jones (1991)](https://doi.org/10.1111/j.2517-6161.1991.tb01857.x), estimates how sharply the
  density bends. For 1,000 values from two normal populations whose means are 8 standard deviations apart, the default
  drew the highest peak 25% too low on average over 400 samples, and `SheatherJones` drew it less than 1% too low. For
  a population with one peak the two were about as accurate, but the bandwidth of `SheatherJones` changed more from
  sample to sample.
- **Rounded values.** `SheatherJones` can follow the rounding if there are many values and few distinct ones. The curve
  then has a peak at each of them. Use another rule for such a sample.
- **Weights.** Pass them after the sample. A weight of 3 gives the same curve as three copies of the value. A rule
  treats the total weight as the sample size. For distinct values it needs a total of at least 2. A zero weight excludes
  the value even if it is missing or outside the limits.
- **Cases without a curve.** A missing or infinite value gives a curve with no points, whose bandwidth and mode are NaN.
  So do one value or equal values, unless you set `Bandwidth`. A value outside the limits throws.
- **Points.** They are evenly spaced, unless a few extreme values make 512 points too few. The curve then leaves out the
  long stretches without values, where its height is zero. Join the points with straight lines, and do not assume equal
  steps.

## Correlation

Each of these methods measures how strongly two variables go together. Choose one by the question you have.

| Question | Method | Range |
| --- | --- | --- |
| How close do the pairs lie to a straight line? | `PearsonCorrelation` | -1 to 1 |
| How consistently does one number rise with the other? | `SpearmanCorrelation` or `KendallCorrelation` | -1 to 1 |
| Are two numbers connected in any way, such as by a curve that falls and then rises? | `DistanceCorrelation` | 0 to 1 |
| How strong is a connection of any kind, in samples of different sizes? | `BiasCorrectedSquaredDistanceCorrelation` | -1 to 1 |
| How much does a number depend on the group it belongs to? | `CorrelationRatio` | 0 to 1 |
| How much does a number depend on a yes or no answer? | `PearsonCorrelation`, with 1 for yes and 0 for no | -1 to 1 |
| How does every column of a table vary with every other? | [`ColumnStatistics.CorrelationMatrix`](#every-pair-of-columns) | -1 to 1 |
| How strong is the link between two columns after allowing for the others? | [`ColumnStatistics.PartialCorrelationMatrix`](#every-pair-of-columns) | -1 to 1 |
| How close are two measurements of the same things to being equal? | [`ConcordanceCorrelation`](#agreement) | -1 to 1 |
| How well do two or more raters agree? | [`ColumnStatistics.IntraclassCorrelation`](#agreement) | At most 1 |
| How strongly do two sets of categories go together, from a table of counts? | [`ContingencyTableStatistics`](#tables-of-counts) | See its table |

```csharp
using Axiotypic.Numerics;

double[] hours = [1, 2, 2, 3];
double[] scores = [1, 3, 2, 4];
var kendall = Stats.KendallCorrelation(hours, scores); // 0.913

// The curve y = x² falls and then rises.
double[] x = [-1, 0, 1];
double[] y = [1, 0, 1];
var line = Stats.PearsonCorrelation(x, y);  // 0
var any = Stats.DistanceCorrelation(x, y);  // 0.562

string[] classes = ["a", "a", "b", "b"];
double[] marks = [1, 2, 3, 4];
var ratio = Stats.CorrelationRatio(classes, marks); // 0.894

// Yes or no, as 1 or 0. Statistics books call this the point-biserial correlation.
double[] passed = [0, 0, 1, 1];
var pointBiserial = Stats.PearsonCorrelation(passed, marks); // 0.894
```

```fsharp
open Axiotypic.Numerics

let hours = Series.Create [| 1.0; 2.0; 2.0; 3.0 |]
let scores = Series.Create [| 1.0; 3.0; 2.0; 4.0 |]
let kendall = hours.KendallCorrelation<float> scores // 0.913

let x = Series.Create [| -1.0; 0.0; 1.0 |]
let y = Series.Create [| 1.0; 0.0; 1.0 |]
let any = x.DistanceCorrelation<float> y // 0.562

let classes = Series.Create [| "a"; "a"; "b"; "b" |]
let marks = Series.Create [| 1.0; 2.0; 3.0; 4.0 |]
let ratio = classes.CorrelationRatio<string, float> marks // 0.894
```

All need at least two pairs, and the bias-corrected one needs four. A missing value on either side gives NaN. So does
a side whose numbers are all the same, except in the concordance correlation. That is then 0, or NaN if every number on
both sides is the same. The bias-corrected one also gives NaN if all but the smallest and the largest are the same, as
in `hours`. An infinite number gives NaN too, except in the Spearman and Kendall correlations, which use only the order.
The groups of a correlation ratio are labels, even if they are written as numbers, so only a missing one gives NaN. To
correlate two element types, name them and the result: `ages.PearsonCorrelation<int, double, double>(scores)`.

**Spearman and Kendall.** Both use only the order of the values. Spearman is the Pearson correlation of the ranks,
where equal values share the mean of their ranks. Kendall's tau-b counts pairs of observations that agree in order
and subtracts the count that disagree. To account for ties, it divides by the geometric mean of two counts, the
number of pairs with distinct x values and the number with distinct y values.

**Distance correlation.** It asks whether pairs that are far apart in x are also far apart in y. It has no sign, so it
does not say whether y rises or falls. In a small sample it is well above zero even for unrelated numbers. For 20
pairs of unrelated normal numbers it averages about 0.37. The bias-corrected form estimates its square, and averages
about zero for unrelated numbers in a sample of any size. That estimate can fall below zero by chance. Twice as many
pairs take four times as long. `DistanceMetric.Correlation` is something else: one minus the Pearson correlation.

**Correlation ratio.** This is η. Its square is the share of the variation in the numbers that lies between the means
of the groups. The groups come first and the numbers second, and exchanging them gives a different answer. It has no
sign, and with few numbers in each group it is well above zero even for unrelated ones. For two groups it is the size
of the point-biserial correlation. If the series of groups has categories, their set decides which labels are one
group. A set that ignores case makes one group of "A" and "a".

**P-values.** None of these gives one. `PermutationTest.Pairings` does, for any of those that take two sequences of
numbers. The default counts results that are extreme in either direction, which suits the Pearson, Spearman, Kendall
and concordance correlations. For the distance correlations and the correlation ratio, only a large result shows a
connection, so pass `AlternativeHypothesis.Greater`.

If values repeat, rounding error can hide ties near zero, and the p-value is then too small. To prevent that, square a
distance correlation or a correlation ratio and round the square to 13 decimal places. For the Pearson, concordance and
bias-corrected correlations, round the result itself. Spearman and Kendall need neither. Results count as tied if
they round to the same number. Rounding too coarsely can make the p-value too large, especially with outliers.
If the means are far apart, all permutations can give concordance correlations that round to zero. Use Pearson
correlation instead. It has the same unrounded permutation p-value because only the covariance changes.

```csharp
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

double[] dose = [0, 0, 1, 1, 2, 2, 3, 3];
double[] effect = [1, 2, 2, 3, 5, 4, 6, 6];
var test = PermutationTest.Pairings(dose, effect,
    (a, b) => Math.Round(Math.Pow(Stats.DistanceCorrelation(a, b), 2), 13),
    iterations: 50_000, rng: new Philox(1), alternative: AlternativeHypothesis.Greater);
// The statistic is 0.916, the square of 0.957. The p-value is 0.0016, from all 40,320 orders of the effects.
```

### Every pair of columns

`ColumnStatistics` measures every two columns of a table at once, and returns a `NumericMatrix<double>`. Each row is one
observation, such as a person, and each column one thing you measured. Older children have larger feet and read better,
so shoe size goes with reading. The partial correlation asks whether it still does among children of the same age.

```csharp
using Axiotypic.Numerics.Statistics;
using System.Numerics.Tensors;

// One child in each row: age, shoe size and reading score.
double[] children =
[
    6, 29, 10,
    6, 31, 12,
    7, 31, 17,
    7, 32, 15,
    8, 33, 19,
    8, 32, 20,
    9, 34, 26,
    9, 35, 24,
];
var table = new ReadOnlyTensorSpan<double>(children, [8, 3]);

var correlations = ColumnStatistics.CorrelationMatrix(table);
var ranks = ColumnStatistics.CorrelationMatrix(table, CorrelationMethod.Spearman);
var partial = ColumnStatistics.PartialCorrelationMatrix(table);
var covariances = ColumnStatistics.CovarianceMatrix(table);

// Columns count from zero, so shoe size is column 1 and reading is column 2.
var together = correlations[1, 2]; // 0.904
var allowingForAge = partial[1, 2]; // 0.027
```

```fsharp
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics

let columns: IReadOnlySeries<float>[] =
    [| Series.Create [| 6.0; 6.0; 7.0; 7.0; 8.0; 8.0; 9.0; 9.0 |]
       Series.Create [| 29.0; 31.0; 31.0; 32.0; 33.0; 32.0; 34.0; 35.0 |]
       Series.Create [| 10.0; 12.0; 17.0; 15.0; 19.0; 20.0; 26.0; 24.0 |] |]

let correlations = ColumnStatistics.CorrelationMatrix columns
let partial = ColumnStatistics.PartialCorrelationMatrix columns

let together = correlations[1, 2] // 0.904
let allowingForAge = partial[1, 2] // 0.027
```

**Which one to use.** Use the Pearson form, the default, for links close to a straight line. Use the Spearman form for
links that rise or fall in a curve, or if a few values lie far from the rest. A covariance is a correlation times the
standard deviations of the two columns, so its size depends on their units. Other calculations need it, but a
correlation is easier to read.

**What a partial correlation allows for.** It allows for every other column, and only for a straight-line link with
them. To allow for fewer, pass fewer columns. It cannot allow for something that the table leaves out, and it does not
show that one column causes another. Do not include a column that the two you compare both affect, because that can
create a link between unrelated columns.

**Missing values and constant columns.** In a covariance or a correlation matrix, a missing value gives NaN only for
its own column. Every partial correlation uses every column, so there one missing value makes them all NaN. Remove
incomplete rows first. A column whose values are all the same has covariances of zero and correlations of NaN. In a
partial correlation, this includes values that differ only by rounding, such as shares that add up to 1.

**Columns that determine each other.** A total and its parts are an example, as are the same length in meters and in
feet. If the others determine one of the two columns, nothing is left of it to compare, and the partial correlation is
NaN. If the two still determine each other after allowing for the rest, it is -1 or 1. Repeating a column that you only
allow for changes nothing. With as many columns as rows or more, the centered columns are necessarily dependent.
With only one or two more rows than columns, partial correlations are often far from zero by chance.

### Agreement

A correlation of 1 does not mean that two measurements agree. A scale that always reads 1 kg too much has a Pearson
correlation of 1 with a correct one. The measures of agreement ask whether the numbers themselves are the same.

```csharp
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;
using System.Numerics.Tensors;

double[] scale = [1, 2, 3];
double[] other = [2, 3, 4];
var pearson = Stats.PearsonCorrelation(scale, other);         // 1
var concordance = Stats.ConcordanceCorrelation(scale, other); // 0.571

// Six people in the rows, each scored by the same four judges in the columns, from Shrout and Fleiss (1979).
double[] scores =
[
    9, 2, 5, 8,
    6, 1, 3, 2,
    8, 4, 6, 8,
    7, 1, 2, 6,
    10, 5, 6, 9,
    6, 2, 4, 7,
];
var table = new ReadOnlyTensorSpan<double>(scores, [6, 4]);
var agreement = ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.AgreementSingle);
var consistency = ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.ConsistencySingle);
// agreement.Value is 0.290 and consistency.Value is 0.715.
```

```fsharp
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics

let scale = Series.Create [| 1.0; 2.0; 3.0 |]
let other = Series.Create [| 2.0; 3.0; 4.0 |]
let concordance = scale.ConcordanceCorrelation<float> other // 0.571

let judges: IReadOnlySeries<float>[] =
    [| Series.Create [| 9.0; 6.0; 8.0; 7.0; 10.0; 6.0 |]
       Series.Create [| 2.0; 1.0; 4.0; 1.0; 5.0; 2.0 |]
       Series.Create [| 5.0; 3.0; 6.0; 2.0; 6.0; 4.0 |]
       Series.Create [| 8.0; 2.0; 8.0; 6.0; 9.0; 7.0 |] |]

let agreement = ColumnStatistics.IntraclassCorrelation(judges, IntraclassCorrelationForm.AgreementSingle)
// agreement.Value is 0.290.
```

**Concordance.** `ConcordanceCorrelation` is the measure of Lin (1989) for pairs of numbers. It is 1 only if the two
numbers of every pair are equal. It is never further from zero than the Pearson correlation. The difference shows how
much is lost because one reads higher than the other, or varies more. It divides by the number of pairs n, as Lin did. A
program that divides by n - 1 gives 0.667 for this example.

**Intraclass correlation.** `IntraclassCorrelation` takes any number of raters, or repeated measurements. It estimates
the share of the variation in the scores that comes from the people scored, and not from the judges or from chance. You
must choose one of six forms, because they answer different questions. For these scores they run from 0.17 to 0.91. The
result names its form, so that you can report it.

| Who scored? | Use the score of one rater | Use the mean of all the raters |
| --- | --- | --- |
| The same raters scored everyone, and a rater who scores higher throughout disagrees | `AgreementSingle`, or ICC(2,1): 0.29 | `AgreementAverage`, or ICC(2,k): 0.62 |
| The same raters scored everyone, and a rater who scores higher throughout does not matter | `ConsistencySingle`, or ICC(3,1): 0.71 | `ConsistencyAverage`, or ICC(3,k): 0.91 |
| Each person had different raters | `OneWaySingle`, or ICC(1,1): 0.17 | `OneWayAverage`, or ICC(1,k): 0.44 |

Agreement matters if you compare a score with a fixed limit, such as a pass mark. Consistency is enough if you only rank
people. `ConsistencyAverage` equals Cronbach's alpha, with one question of a test in each column.

An intraclass correlation is low if the people are much alike, even if the raters differ little. It can fall below zero
if the raters agree less than by chance. The average forms have no lower limit, and neither has `AgreementSingle` for
only two people and two raters. `OneWayAverage` and `ConsistencyAverage` are negative infinity if every row has the same
mean. A `double` does not hold fractions such as 0.1 exactly, so with those they can be a very large negative number
instead.

`AgreementAverage` can also give NaN for raters who disagree. Its formula would give a positive number there, even above
1, and some programs report that. Every value counts, so one missing value gives NaN. Remove incomplete rows first.

### Tables of counts

If both variables are categories, count how many observations fall in each pair of them. `ContingencyTableStatistics`
measures how strongly the rows and the columns of that table go together.

| What are the categories? | Method | Range |
| --- | --- | --- |
| Two in the rows and two in the columns, such as yes and no | `Phi` | -1 to 1 |
| Any number, in any order, such as colors | `CramersV` | 0 to 1 |
| Any number, and you want how much one variable tells you about the other | `MutualInformation` | 0 or more |
| Two in the rows and two in the columns, each a normal variable cut in two, such as pass and fail for a score | `TetrachoricCorrelation` | -1 to 1 |
| Ordered, each a range of a normal variable, such as answers from "disagree" to "agree" | `PolychoricCorrelation` | -1 to 1 |

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Statistics;

// In the rows, 30 people who got a reminder and 30 who did not. In the columns, whether they returned a form.
var returned = Matrix.Create<int>([20, 10, 10, 20], 2, 2);
var phi = ContingencyTableStatistics.Phi(returned);                       // 0.333
var information = ContingencyTableStatistics.MutualInformation(returned); // 0.057

// The answers disagree, neither and agree, in that order, to one question in the rows and another in the columns.
var answers = Matrix.Create<int>([20, 5, 2, 6, 18, 7, 1, 6, 22], 3, 3);
var strength = ContingencyTableStatistics.CramersV(answers);                // 0.558
var polychoric = ContingencyTableStatistics.PolychoricCorrelation(answers); // 0.797
```

```fsharp
open System
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.Statistics

let returned = Matrix.Create(ReadOnlySpan [| 20; 10; 10; 20 |], 2, 2)
let phi = ContingencyTableStatistics.Phi returned // 0.333
let information = ContingencyTableStatistics.MutualInformation returned // 0.057

let answers = Matrix.Create(ReadOnlySpan [| 20; 5; 2; 6; 18; 7; 1; 6; 22 |], 3, 3)
let strength = ContingencyTableStatistics.CramersV answers // 0.558
let polychoric = ContingencyTableStatistics.PolychoricCorrelation answers // 0.797
```

Pass counts, which can include fractional weights. A missing count or positive infinity gives NaN. Negative counts,
including negative infinity, throw an exception.

**Phi and Cramér's V.** Phi is the Pearson correlation of two variables that are each 0 or 1. Its sign depends on the
order of the rows and columns. V has no sign. For a table of two rows and two columns it is the size of phi. A row or
column of zeros gives NaN. If it stands for a category that nobody chose, leave it out. Small samples tend to overstate
V. To test for independence, use [`ChiSquaredTest.Independence`](#hypothesis-tests).

**Mutual information.** This is how much knowing the row reduces the uncertainty about the column, in natural logarithms.
Divide it by `Math.Log(2)` for bits. It is 0 if the two are independent. The most it can be is the logarithm of the number
of rows or columns, whichever is smaller. Small samples tend to overstate mutual information too.

**Tetrachoric and polychoric correlation.** Both assume that a normal variable lies behind each set of categories, and
they estimate the correlation of those two variables. If that is wrong, the result says little. The first is the second
for two rows and two columns. The totals set the limits between the categories, and the correlation then has the highest
likelihood for those limits, as in the two-step estimate of Olsson (1979). A program that estimates both together gives
a slightly different number. If no observation is above another in the rows and below it in the columns, the result is
exactly 1. In a table of two rows and two columns, one zero is enough to make it 1 or -1. Some programs add a half to a
zero first.

## Pairwise distances and hierarchical clustering

Use a rank-two `ReadOnlyTensorSpan<T>` with one observation per row and one feature per column.
The input can have padding or strided features. Distances and merge heights use double precision.

```csharp
using Axiotypic.Numerics;
using System.Numerics.Tensors;

double[] points = [0, 0,  0, 1,  8, 8,  8, 9];
var rows = new ReadOnlyTensorSpan<double>(points, [4, 2]);
double[] distances = Distances.Pairwise(rows);
var tree = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average);
int[] labels = tree.CutByCount(2);    // [0, 0, 1, 1]
int[] nearby = tree.CutByDistance(1); // [0, 0, 1, 1]
var ward = HierarchicalClustering.Fit(rows, LinkageMethod.Ward);
```

`Distances.Between(x, y, metric)` takes two nonempty spans of equal length. Choose Euclidean (the default), squared
Euclidean, Manhattan, Chebyshev, cosine or correlation distance. Cosine and correlation return one minus the cosine
similarity or Pearson correlation respectively. A missing value makes the affected distances NaN. So does a zero vector
for cosine or a constant vector for correlation.

`Pairwise` returns the strict upper triangle in SciPy condensed order. For four rows the pairs are (0,1), (0,2), (0,3),
(1,2), (1,3), (2,3). To reuse a buffer, pass a span of at least `Distances.CondensedLength(n)` doubles as the second
argument. `Distances.Cross(x, y, destination)` writes an m-by-n row-major matrix for m rows of x and n rows of y.
`ToSquare` expands condensed distances into a row-major matrix with a zero diagonal. `ToCondensed` checks symmetry and
the diagonal before writing the upper triangle. The distance and matrix reduction APIs reject overlap between output and
input elements before writing. Output can use padding between input rows.

`Fit` takes at least two rows. `FromDistances` works on a copy of precomputed distances. All distances must be finite
and nonnegative. Remove incomplete observations explicitly before clustering. Single and complete linkage use the
minimum and maximum cross-cluster distance. Average gives equal weight to each observation, weighted gives equal
weight to each child. Ward requires `Fit` with Euclidean distance, and its merge distance is the square root of twice
the increase in the within-cluster sum of squares. The nearest-neighbor chain takes quadratic time and stores n(n
− 1)/2 distances plus linear workspace.

To cancel a long call, specify the method, the metric for `Fit` and the caller's `CancellationToken`. Both
overloads run synchronously. With a token named `token`, use the rows or distances from the example above.

```csharp
var fit = HierarchicalClustering.Fit(rows, LinkageMethod.Average, DistanceMetric.Euclidean, token);
var fromDistances = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average, token);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Numerics

let cluster token =
    let rows = ReadOnlyTensorSpan<double>([| 0.; 0.; 0.; 1.; 8.; 8.; 8.; 9. |], ReadOnlySpan [| 4n; 2n |])
    let distances = ReadOnlySpan(Distances.Pairwise &rows)
    let fit = HierarchicalClustering.Fit(&rows, LinkageMethod.Average, DistanceMetric.Euclidean, token)
    let fromDistances = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average, token)
    fit, fromDistances
```

`Fit` checks before allocating distances and between blocks of pairs. `FromDistances` checks while copying. Both check
during validation, before each merge, during long nearest-neighbor searches and before ordering and returning the tree.
An allocation, distance block, merge update or sort can delay a stop.

Cancellation throws `OperationCanceledException` with the caller's token. Both calls leave the input unchanged and
return no partial tree.

`tree.Merges[i]` records the two child IDs, distance and observation count for node n + i. IDs below n identify original
rows. `tree.Leaves` lists row indices from left to right. When distances tie, the chain prefers the previous neighbor,
then the first active slot. The higher slot holds the merged cluster. This gives repeatable results, though another
implementation can resolve ties differently.

Cuts return zero-based cluster labels in original row order, numbered from left to right.
`CutByDistance` includes merges exactly at the threshold. `CutByCount(k)` keeps all ties at
the cut height together and can return fewer than k clusters. For k ≥ n every row stays separate.

## Tensor reductions

`TensorStatistics` reduces one dimension of a tensor of any positive rank. It provides `SumChecked`,
`Mean` and sample and population forms of variance, standard deviation, skewness and excess kurtosis.
Each result follows the corresponding span kernel's missing-value and sample-size rules. The
[guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Tensor-reductions.md) describes
output shapes, precision and errors.

```csharp
using Axiotypic.Numerics;
using System.Numerics.Tensors;

int[] data = [1, 10, 2, 20, 3, 30, 4, 40, 5, 50, 6, 60];
var samples = new ReadOnlyTensorSpan<int>(data, [2, 3, 2]);
Span<double> means = stackalloc double[4];
TensorStatistics.Mean(samples, 1, means); // [2, 20, 5, 50]
```

## Dense linear algebra

Use `Matrix.Multiply` and `Matrix.MultiplyVector` for matrix products with optional
scaling and transposition. `Matrix.Gram` and `Matrix.SymmetricRankK` compute a symmetric
product once per pair and mirror the result. Supply a destination for each operation.

Use Householder QR for a square system or a least-squares fit with full column rank.
Optional column pivoting selects the largest remaining column norm at each step.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

double[] data = [1, 0, 1, 1, 1, 2, 1, 3];
var design = new ReadOnlyTensorSpan<double>(data, [4, 2]);
var qr = QrFactorization.Create(design, pivotColumns: true);
double[] coefficients = qr.Solve([1, 3, 5, 7]); // approximately [1, 2] in original column order
```

`ApplyQ` multiplies a vector by Q or its transpose using the stored reflectors.
`GetQ()` and `GetR()` return the reduced factors as new matrices. Pass `full: true` for the full
factors. QR can factor wide and rank-deficient matrices, but `Solve` rejects them. The guide shows how to
[work with a factor](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#work-with-a-factor).

For square systems use `LuFactorization.Create(matrix)` with partial row pivoting or
`CholeskyFactorization.Create(matrix)` for symmetric positive definite input. Each factorization owns a double-precision
copy and supports repeated `Solve(rhs, destination)` calls. Both have `EstimateReciprocalConditionNumber()`, which
warns of most nearly singular matrices with a value near 0. `Solve` does not check it, so check it yourself where the
input can be
[nearly singular](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#nearly-singular-systems).
`CholeskyFactorization.TryCreate(matrix, out var factor)` returns false for a matrix that is not positive definite,
where `Create` throws. Cholesky rejects a matrix whose triangles differ at all after conversion to `double`. If rounding
can make them differ, use `CholeskyFactorization.Create(matrix, Triangle.Lower)`, which reads
[one triangle](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#symmetric-input). On a
Cholesky factor, `GetLDiagonal(i)` reads one diagonal entry directly. Use `factor.SolveScaled(rhs).Dot(vector)` when a
solution entry can underflow or overflow before multiplication by the corresponding vector entry.
`CholeskyFactorization.CreatePivoted(matrix, relativeTolerance)` uses scaled diagonal pivoting. It returns a factor and
a permutation. Its solves expect the right-hand side and produce the solution in permutation order. For triangular
systems, `Triangular.Solve(matrix, rhs, destination, Triangle.Lower)` reads only the selected triangle and supports
transpose and unit-diagonal options.

To read entries of an inverse, such as the variances in the inverse of an information matrix, call `GetInverse()` on an
LU or Cholesky factorization. To solve a system, `Solve` is faster and safer. The guide explains
[when to use an inverse](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#inverse-of-a-matrix).

Use `SolveMany` to solve several columns at once with QR, LU, Cholesky or a
triangular matrix. Cholesky also provides `SolveLower`, `SolveLowerMany` and
`LogDeterminant()` without copying the lower factor. See
[matrix products and batched solves](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#matrix-products)
for the scaling, shape and overlap rules.

### Sparse matrices

Use `SparseMatrix<T>` for a matrix whose entries are mostly zero, such as word counts. It stores only some entries and
works with `Matrix.MultiplyVector` and `Matrix.Multiply`.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

// Two documents and four words. Document 0 contains word 3 twice, so its two entries are added.
var counts = SparseMatrix.FromCoordinates<double>(2, 4, [0, 1, 0, 0], [3, 1, 0, 3], [1, 2, 5, 1]);
var scores = new double[2];
Matrix.MultiplyVector(counts, [1, 10, 100, 1000], scores); // [2005, 20]
```

See [sparse matrices](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Sparse-matrices.md)
for other ways to create one, how zeros and NaN behave, and when a dense matrix is faster.

### Singular values and symmetric eigenproblems

Use `SvdFactorization` for wide, rank-deficient or ill-conditioned systems.

```csharp
using Axiotypic.Numerics.LinearAlgebra;
using System.Numerics.Tensors;

var a = new ReadOnlyTensorSpan<double>([1, 0, 1, 0, 1, 1], [2, 3]);
var svd = SvdFactorization.Create(a);
double[] x = svd.Solve([3, 3]); // approximately [1, 1, 2], the shortest solution
NumericMatrix<double> inverse = svd.GetPseudoInverse(); // 3 by 2
var symmetric = new ReadOnlyTensorSpan<int>([2, 1, 1, 2], [2, 2]);
var eigen = SymmetricEigenDecomposition.Create(symmetric);
NumericMatrix<double> q = eigen.GetEigenvectors(); // columns correspond to eigenvalues 1 and 3
```

`SingularValues` is descending. `GetU()` and `GetVT()` return thin factors. Pass `full: true` for complete
orthonormal bases. `Eigenvalues` is ascending. The two triangles of a symmetric matrix must agree, unless you name
[one triangle](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Linear-algebra.md#symmetric-input) to
read, as in `SymmetricEigenDecomposition.Create(symmetric, Triangle.Lower)`. When only values are needed, use
`SvdFactorization.ComputeSingularValues(a)` or `SymmetricEigenDecomposition.ComputeEigenvalues(symmetric)`.

## Interpolation and smoothing

Use `Interpolation.Linear` for straight segments, `Interpolation.CubicSpline` for a twice continuously differentiable
curve, or `Interpolation.Pchip` to preserve monotone intervals and plateaus. `Interpolation.Step` holds each value until
the next knot. `Interpolation.Akima` limits the influence of an outlier to nearby intervals. Use
`Interpolation.CubicHermite` if you know the slope at each knot. Supply at least two finite pairs with strictly
increasing knots. Each curve owns its samples and accepts queries in any order.

```csharp
using Axiotypic.Numerics;

var curve = Interpolation.Pchip([0, 1, 3, 4, 6], [1, 2, 5, 5, 7]);
double plateau = curve.Evaluate(3.5); // 5
double[] estimates = curve.Evaluate([3.5, 0, 7], Extrapolation.Clamp); // [5, 1, 7]
double slope = curve.Derivative(3.5); // 0
double area = curve.Integral(3, 4); // 5
double start = curve.Solve(2)[0].Start; // 1, where the curve reaches 2
```

The default result outside the samples is NaN. Use `Extrapolation.Extend` to continue the end polynomial,
`Extrapolation.Clamp` to hold the nearest endpoint or `Extrapolation.Tangent` to follow the slope there.
`Start` and `End` give the first and last knots. Cubic splines use
not-a-knot conditions by default. Pass `SplineBoundaryCondition.Natural` for zero curvature at both ends, or two numbers
for the slopes there. For data that repeat, such as those by time of day, use `SplineBoundaryCondition.Periodic` with
`Extrapolation.Periodic`. `Solve` lists each range of points where the curve has a value.

For equally spaced data, choose a moving average or fit a polynomial in a sliding window.

```csharp
double[] samples = [0, 1, 4, 9, 16, 25, 36];
double[] means = MovingAverage.Simple(samples, 3); // five complete windows
double[] recursive = MovingAverage.Exponential(samples, alpha: 0.25);
double[] smooth = SavitzkyGolay.Filter(samples, windowLength: 5, polynomialOrder: 2);
var slope = SavitzkyGolay.Create(5, 2, derivative: 1, delta: 0.5);
double[] rates = slope.Filter(samples); // approximately [0, 4, 8, 12, 16, 20, 24]
```

`delta` is the positive spacing between samples. The Savitzky–Golay filter accepts finite samples and returns one result
per sample. By default it fits the first and last complete windows to estimate the ends. Padding options include mirror,
nearest, wrap and constant. Odd windows center on the current sample. Even windows center half a step to the right,
with interpolated ends at the original positions. Reuse a filter across signals and pass a destination span to avoid
allocating an output array. For a series, pass `series.AsReadOnlySpan()`.

## Fourier transforms, convolution and correlation

Use `Axiotypic.Numerics.SignalProcessing` for one-dimensional transforms, filtering
and lag statistics. The real transform stores only the nonnegative frequency bins.
Pass the original length when inverting so both odd and even signals round-trip.

```csharp
using Axiotypic.Numerics.SignalProcessing;

double[] samples = [1, 0, -1, 0, 1, 0, -1, 0];
var spectrum = Fourier.RealForward(samples);
var hertz = Fourier.RealFrequencies(samples.Length, spacing: 0.125);
// Bin 2 is 2 Hz and has magnitude 4.
var restored = Fourier.RealInverse(spectrum, samples.Length);
var smooth = Signal.Convolve(samples, [0.25, 0.5, 0.25], ConvolutionMode.Valid);
var acf = Signal.Autocorrelation(samples, maxLag: 3);
```

Reuse `FourierPlan` or `RealFourierPlan` and pass destination spans for repeated
transforms. See [transform conventions, lag alignment and examples](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Signal-processing.md).

## Ordinary differential equations

Use `Axiotypic.Numerics.DifferentialEquations` for scalar and coupled non-stiff initial-value
problems. The default adaptive RK45 method estimates local error and adjusts its step size.
RK23, fixed-step Euler, midpoint and RK4 are also available.

```csharp
using Axiotypic.Numerics.DifferentialEquations;

var result = Ode.Solve((t, y) => -0.5 * y, 0, 1, 10);
if (!result.Succeeded)
{
    throw new InvalidOperationException($"Integration stopped at {result.FinalTime} with {result.Status}.");
}

var halfway = result.Evaluate(5); // approximately exp(-2.5)
```

Use `DenseOutput = false` to retain only the endpoints and detected events. See
[ordinary differential equations](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Differential-equations.md)
for systems, error control, event detection and F# examples.

## Numerical integration

Use `Axiotypic.Numerics.Integration` for double-precision integrals. For samples, supply the observed values first and
either a constant spacing or the coordinates. For a function, `GaussLegendre` uses a fixed number of evaluations and
`GaussKronrod` refines the intervals with the largest estimated errors. The adaptive rule also accepts infinite limits.
`GaussHermite` averages a function over a normal distribution.

```csharp
using Axiotypic.Numerics.Integration;

double[] y = [0, 1, 4, 9, 16];
var area = Integrate.Simpson(y, dx: 1);
var running = Integrate.CumulativeTrapezoid(y);
var fixedOrder = Integrate.GaussLegendre(Math.Sin, 0, Math.PI, order: 16);
var average = Integrate.GaussHermite(Math.Exp, mean: 1, standardDeviation: 0.5); // exp(1.125)
var result = Integrate.GaussKronrod(Math.Log, 0, 1);
if (!result.Converged)
{
    throw new InvalidOperationException($"Integration stopped with {result.Status}.");
}
```

Check `EstimatedAbsoluteError` alongside `Value`. Narrow peaks can escape sampling. If you know where a peak, a jump or
a singularity lies, give its position in `IntegrationOptions.Breakpoints`.
See [integration methods, error estimates and examples](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Integration.md).

## Random numbers and sampling

Use `Pcg64Dxsm` for general simulation. Pass the same `IRandomSource` through the calculation to continue its stream.
For secrets, use `System.Security.Cryptography.RandomNumberGenerator`.

`PhiloxStreams.Create(seed, operation, run, job)` constructs a replayable generator for one indexed job. Bayesian
inference, Learning, Regression and [resampling from a seed](#bootstrap-jackknife-and-permutation-tests) use separate
`RandomStreamOperation` values. Record `PhiloxStreams.Scheme` and the four arguments to reproduce the raw words.
To repeat a simulation, also record the library version and repeat the sampler calls in order.

```csharp
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

var rng = new Pcg64Dxsm(seed: 12345);
var normal = new NormalDistribution(100, 15);
double value = normal.Sample(rng);
double[] sample = normal.Sample(1000, rng);
double[] means = Bootstrap.Mean(sample, iterations: 10_000, rng: rng);
```

`Bootstrap.Mean` returns one mean per replicate. It draws the original sample size with
replacement. A replicate containing a missing value produces NaN and still consumes all
its draws. You can supply a numeric span, a rank-one tensor or a series.

For parallel simulations, assign a stable child index to each replicate. Workers can then
run in any order. Each generator is mutable and should be used by one caller at a time.

```csharp
var results = new double[1000];
Parallel.For(0, results.Length, i =>
{
    var child = new Philox(seed: 12345, stream: (uint)i);
    results[i] = NormalDistribution.Standard.Sample(child);
});
```

Both generators accept a non-negative integer seed up to 128 bits. With no arguments they choose a fresh 128-bit seed.
Save the generator type, `Seed` and `Stream`, then replay the same calls on a new instance. A null stream selects the
root. Child zero is a separate stream.

For an existing `System.Random`, use `RandomSource.FromRandom(random)`. Keep the same adapter to preserve any saved
32-bit half. Replay depends on the supplied implementation and runtime.

| Operation | Result |
| --- | --- |
| `NextUInt64()`, `NextUInt32()` | A full unsigned word |
| `NextBinomial(trials, probability)` | Success count in independent trials, including zero trials |
| `NextPoisson(mean)` | Event count for a non-negative mean up to `int.MaxValue`. An unrepresentable draw throws. |
| `NextDouble()`, `NextSingle()` | Uniform in [0, 1), with 53 or 24 random bits |
| `NextInt32(min, max)`, `NextInt64(min, max)` | Uniform in [min, max), with min defaulting to zero |
| `NextUInt32(max)`, `NextUInt64(max)` | Uniform in [0, max) |
| `Fill(destination)` | Consecutive words or uniforms in a span or tensor span of `ulong`, `uint`, `double` or `float` |
| `Shuffle(span)` | In-place Fisher–Yates shuffle |
| `distribution.Sample(destination, rng)` | Consecutive samples in a span or tensor span of `double` for continuous distributions or `int` for counts |

### Reproducing a stream

The streams follow NumPy's [PCG64DXSM](https://numpy.org/doc/stable/reference/random/bit_generators/pcg64dxsm.html)
and [Philox4x64-10](https://numpy.org/doc/stable/reference/random/bit_generators/philox.html).
For a child stream, the equivalent NumPy seed is `np.random.SeedSequence(seed, spawn_key=(stream,))`.
The raw words, uniform draws, bounded integers and one-dimensional shuffle have exact reference
vectors. The 32-bit stream consumes the low half first and saves the upper half across 64-bit
calls. Bounded integers use rejection sampling, so the number of words consumed can vary.

`Pcg64Dxsm.Advance(n)` skips 64-bit words. `Philox.AdvanceBlocks(n)` finishes the current
four-word block by discarding any unused words, then skips n blocks. Both discard any saved
32-bit half. Calling either method with zero still discards buffered values.

Sampling from a continuous distribution applies `Quantile` to uniform draws, redrawing zero. Scalar, array, span and
tensor calls consume the same sequence. Tensors fill in row-major order, even when the storage is strided. If a source
throws, a span or tensor keeps the preceding draws.

NumPy's specialized distribution samplers can consume different draws. To compare in Python, apply SciPy's `ppf` to
the same uniforms. Floating-point quantiles can differ slightly across platforms.

The NumPy sequence checks do not cover `NextBinomial` or `NextPoisson`. Both can consume a variable number of words.
Zero trials, probabilities of zero or one and a Poisson mean of zero consume none.

## Bootstrap, jackknife and permutation tests

Supply a statistic that accepts read-only spans and returns a `double`. For randomized operations, pass a generator
or a seed and worker count. To replay a run, use the same overload, seed and stream.

```csharp
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

double[] sample = [3, 1, -5, 3, 12, 2, 9, 17, 39];
var interval = Bootstrap.ConfidenceInterval(sample, Stats.Mean,
    iterations: 1_999, rng: new Pcg64Dxsm(811),
    method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated);
// The mean is 9. The 95% BCa interval is approximately [3.3333, 20.8044].
var jackknife = Jackknife.Estimate(sample, Stats.Mean);
```

`Bootstrap.Replicates` draws with replacement. `ConfidenceInterval` returns the original estimate, standard
error and limits. It defaults to a two-sided 95% percentile interval. Choose `Basic` for reflected quantiles or
`BiasCorrectedAndAccelerated` (BCa) for a jackknife adjustment. Use `AlternativeHypothesis.Greater` for a lower bound
and `Less` for an upper bound. BCa limits are NaN if the adjustment is undefined.

With precomputed estimates, use `Bootstrap.ConfidenceIntervalFromReplicates(estimate, replicates)`.
It keeps the input order intact and applies the same interval rules. For BCa also pass
`jackknife` with one estimate per omitted observation. A nonfinite estimate or replicate makes
the standard error and limits NaN. A nonfinite jackknife estimate invalidates the BCa limits.

```csharp
double[] before = [4, 9, 1, 5];
double[] after = [2, 2, 1, 3];
var change = PermutationTest.Paired(before, after,
    (x, y) => Stats.Mean(x) - Stats.Mean(y),
    iterations: 999, rng: new Philox(292)); // All 16 within-pair swaps.
var association = PermutationTest.Pairings(before, after, Stats.PearsonCorrelation,
    iterations: 999, rng: new Philox(292)); // All 24 matches with before held fixed.
```

Use `PermutationTest.TwoSample` for independent groups. Each permutation test enumerates all assignments when they fit
the iteration budget and consumes no random words in that case. Otherwise it samples assignments with replacement and
includes the observation in each tail count. Check `IsExact`, `Permutations` and `PValue` on the result.

To use several processor cores, pass a seed and a number of workers in place of the generator. The result is the same
for any number of workers if the statistic is deterministic. Calls can run concurrently, so the statistic must
be safe to call from several threads.

```csharp
var median = Bootstrap.ConfidenceInterval(sample, x => x.Median(),
    iterations: 1_999, seed: 811, maxDegreeOfParallelism: -1); // -1 means no limit.
```

```fsharp
open System
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics

let sample = [| 3.; 1.; -5.; 3.; 12.; 2.; 9.; 17.; 39. |]
let median =
    Bootstrap.ConfidenceInterval(
        ReadOnlySpan sample,
        (fun x -> Stats.Median<float> x),
        iterations = 1_999,
        seed = 811UL,
        maxDegreeOfParallelism = -1
    )
```

See [when this helps and how to replay one replicate](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Statistical-resampling.md#use-several-processor-cores).

## Optimization and root finding

Use `Axiotypic.Numerics.Optimization` for double-precision searches. `Lbfgs.Minimize` seeks a local minimum of a smooth
function. Supply a callback that returns the loss and fills a gradient span. For lower or upper bounds on
individual parameters, pass the same callback to `LbfgsB.Minimize`. Equal bounds fix a parameter.

`LevenbergMarquardt.Minimize` fits a nonlinear model by minimizing half the sum of squared
residuals. Supply the residuals and their row-major Jacobian, or supply just the residuals
and let the solver estimate derivatives by finite differences.

`ScalarMinimization.Brent` minimizes a unimodal function on a closed interval.
`RootFinding.Brent` and `RootFinding.Bisection` find a zero of a continuous function.
Choose an interval where the function has opposite signs at the endpoints or is zero at one of them.

```csharp
using Axiotypic.Numerics.Optimization;

var root = RootFinding.Brent(x => Math.Cos(x) - x, 0, 1);
var minimum = ScalarMinimization.Brent(x => x + 2 / x, 0.1, 10);
```

Check `Converged` and `Status` before using the estimate. Each result includes the iteration
count and number of evaluations. Scalar results also report the final interval.
See [solver examples and tolerances](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md).

[Batch losses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#batch-losses)
compute half-squared error or binary and multiclass cross-entropy from logits. They return
the mean or sum and write derivatives with respect to scores into a reusable buffer.
For [mini-batch training](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Optimization.md#stochastic-gradient-updates),
create a rule with `Optimizers.Sgd` or `Optimizers.Adam`. Call `Start` with the initial
`float` or `double` parameters, then pass each gradient to `Step`. The state supports
frozen blocks, global norm clipping, per-step learning rates and independent copies for replay.

## Distributions

`NormalDistribution`, `StudentTDistribution`, `ChiSquaredDistribution` and `FDistribution` serve tests and confidence
intervals. [More distributions](#uncertain-amounts) describe amounts, shares and spreads that are not known. All of them
calculate in `double`. Degrees of freedom can be fractions, from 0.01 to 1e15.

| Method | SciPy name | Result |
| --- | --- | --- |
| `Density(x)` | `pdf` | The probability density at `x` |
| `CumulativeProbability(x)` | `cdf` | The probability of a value up to `x` |
| `UpperProbability(x)` | `sf` | The probability of a value above `x` |
| `Quantile(p)` | `ppf` | The value with probability `p` below it |
| `UpperQuantile(p)` | `isf` | The value with probability `p` above it |
| `LogDensity(x)` | `logpdf` | The natural logarithm of the density at `x` |
| `ProbabilityBetween(a, b)` | | The probability of a value from `a` to `b` |
| `GetInterval(level)` | `interval` | The range that holds a value with probability `level`, with the same probability on each side |
| `Minimum`, `Maximum` | `support` | The limits of the values, which can be infinite |

```csharp
using Axiotypic.Numerics.Distributions;

var t = new StudentTDistribution(degreesOfFreedom: 24);
var pValue = 2 * t.UpperProbability(Math.Abs(statistic)); // Two-sided.
var critical = t.UpperQuantile(0.025);                    // 2.0639 for a 95% interval.
```

Use `UpperProbability` and `UpperQuantile` for small upper tails. Subtracting the cumulative probability from one
loses digits and can give zero. A NaN value or quantile probability gives NaN. A probability outside [0, 1] throws
`ArgumentOutOfRangeException`. A quantile can round to a support limit, to zero or to infinity, especially for an
extreme scale or probability.

`GetInterval` and `FromInterval` require a level strictly between 0 and 1. They throw `ArgumentOutOfRangeException`
for any other level, including NaN.

[Accuracy](#accuracy) lists the largest errors found.

`ProbabilityBetween` uses the smaller tails to avoid subtracting two numbers near one. Very close endpoints can still
lose precision. For the exponential distribution it uses the interval width directly. In this normal example, subtracting
the cumulative probabilities would give zero.

```csharp
var small = NormalDistribution.Standard.ProbabilityBetween(9, 10);  // 1.13e-19
```

```fsharp
let small = NormalDistribution.Standard.ProbabilityBetween(9., 10.) // 1.13e-19
```

### Log densities

The likelihood of independent values is the product of their densities. It says how well a distribution fits them. The
product is often too small for a `double`, so add the logarithms instead:

```csharp
double[] changes = [0.1, -0.4, 0.7, 45];
var normal = changes.Sum(NormalDistribution.Standard.LogDensity);                 // -1016.5
var t = changes.Sum(new StudentTDistribution(degreesOfFreedom: 3).LogDensity);    // -17.4
```

```fsharp
let changes = [| 0.1; -0.4; 0.7; 45. |]
let normal = changes |> Array.sumBy NormalDistribution.Standard.LogDensity              // -1016.5
let t = changes |> Array.sumBy (StudentTDistribution(degreesOfFreedom = 3.).LogDensity) // -17.4
```

The higher sum is the better fit. Here that is the t distribution, because it makes a value as far out as 45 much less
unlikely. The sums can be compared because `LogDensity` includes every constant.

Do not use `Math.Log(Density(x))`. The normal density at 45 is too small for a `double`, so `Density` gives zero, and the
logarithm of zero makes the whole sum minus infinity. `LogDensity` is minus infinity only where the density is exactly
zero, such as outside the limits of a triangular distribution, or where the logarithm itself is below the range of a
`double`. It is infinite where the density is, such as at zero for a chi-squared distribution with one degree of freedom.

The largest error found in a log density is 2e-14 times one plus the size of the logarithm, for a value and a scale or
rate from 1e-10 to 1e10. Outside that range large logarithms can nearly cancel. The largest error found there is 2e-12
for t and half-t, and 3e-13 for the others.

### Uncertain amounts

These distributions describe an amount that is not known yet, such as next year's cost, or what you believe about a
number before you see the data.

| Distribution | Use it for | Parameters |
| --- | --- | --- |
| `TriangularDistribution` | A low, a likely and a high estimate | `low`, `mode` and `high`, in rising order. The mode is the most likely value |
| `NormalDistribution` | A value that is as likely to be above its mean as below it, and seldom far from it | `mean` and `standardDeviation` |
| `StudentTDistribution` | The same, if values far from the center are more likely | `degreesOfFreedom`, and `location` and `scale`, which are 0 and 1 if you leave them out |
| `LogNormalDistribution` | An amount that is always positive and can be far above its median | `logMean` and `logStandardDeviation`, the mean and standard deviation of the natural logarithm of the amount |
| `GammaDistribution` | A positive amount that is less likely to be far above its median, such as a waiting time | `shape` and `rate`. The mean is the shape over the rate |
| `ExponentialDistribution` | The wait for the next event when events occur independently at a constant average rate | `rate`, which is one over the mean |
| `BetaDistribution` | A share or a probability, between 0 and 1 | `alpha` and `beta`. The mean is `alpha` over their sum |
| `HalfNormalDistribution` | A spread or another size that is zero or more | `scale`. The size is below about twice the scale in 95% of cases |
| `HalfStudentTDistribution` | The same, if large sizes are more likely. With one degree of freedom it is the half-Cauchy distribution | `degreesOfFreedom` and `scale` |

The shapes of the gamma and beta distributions can be from 0.005 to 5e14. SciPy takes a scale for the gamma and
exponential distributions, which is one over the rate. The scale of a t distribution is not its standard deviation.

At a limit the density can be infinite. For a gamma distribution the density at 0 is infinite for a shape below 1, the
rate for a shape of 1, and otherwise 0. For a beta distribution it is the same with `alpha`, and is `beta` for an `alpha`
of 1. At 1 the two shapes swap.

```csharp
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

var cost = new TriangularDistribution(low: 80, mode: 100, high: 150);
var expected = cost.Mean;                    // 110, which is above the most likely cost.
var overBudget = cost.UpperProbability(120); // 0.257
var ninetieth = cost.Quantile(0.9);          // 131.3
double[] costs = cost.Sample(10_000, new Philox(seed: 42));
```

```fsharp
open Axiotypic.Numerics.Distributions
open Axiotypic.Numerics.RandomNumbers

let cost = TriangularDistribution(low = 80., mode = 100., high = 150.)
let expected = cost.Mean                    // 110, which is above the most likely cost.
let overBudget = cost.UpperProbability 120. // 0.257
let ninetieth = cost.Quantile 0.9           // 131.3
let costs = cost.Sample(10_000, Philox(seed = 42))
```

You can look at a prior before you use it in a model. Here `Beta(2, 8)` is the prior for the rate of an event:

```csharp
var prior = new BetaDistribution(alpha: 2, beta: 8);
var (low, high) = prior.GetInterval(0.9);     // 0.041 and 0.429
var median = prior.Quantile(0.5);             // 0.180
var overHalf = prior.UpperProbability(0.5);   // 0.020
```

```fsharp
let prior = BetaDistribution(alpha = 2., beta = 8.)
let struct (low, high) = prior.GetInterval 0.9 // 0.041 and 0.429
let median = prior.Quantile 0.5                // 0.180
let overHalf = prior.UpperProbability 0.5      // 0.020
```

The distributions in `Axiotypic.Bayesian` can use different sampling methods, so the same seed can give different values
there.

No value of a triangular distribution is below `low` or above `high`. If the estimates are values that the amount can
pass, such as the limits of a 90% range, it understates the risk. The mode can equal either limit. The limits must be
finite and differ, because an amount that is known has no density.

The parameters of a log-normal distribution are not the mean and standard deviation of the amount.
`FromMeanAndStandardDeviation` starts from those.

```csharp
var income = LogNormalDistribution.FromMeanAndStandardDeviation(mean: 200, standardDeviation: 50);
var good = income.UpperProbability(250); // 0.152
```

```fsharp
let income = LogNormalDistribution.FromMeanAndStandardDeviation(mean = 200., standardDeviation = 50.)
let good = income.UpperProbability 250. // 0.152
```

#### From a range

It is often easier to say that an amount is between two values in 90% of cases than to name its parameters.
`FromInterval` finds the parameters. The normal, t, log-normal, gamma and beta distributions have it.

```csharp
// The amount is between 80 and 150 in 90% of cases, with 5% below and 5% above.
var demand = LogNormalDistribution.FromInterval(lower: 80, upper: 150, level: 0.9);
var middle = demand.Quantile(0.5);                             // 109.5

var wait = GammaDistribution.FromInterval(1, 8, 0.9);          // Shape 2.90 and rate 0.769.
var share = BetaDistribution.FromInterval(0.1, 0.4, 0.9);      // Shapes 4.78 and 15.56.
var change = StudentTDistribution.FromInterval(4, -5, 5, 0.9); // Four degrees of freedom.
var (low, high) = wait.GetInterval(0.9);                       // 1 and 8.
```

```fsharp
// The amount is between 80 and 150 in 90% of cases, with 5% below and 5% above.
let demand = LogNormalDistribution.FromInterval(lower = 80., upper = 150., level = 0.9)
let middle = demand.Quantile 0.5                                // 109.5

let wait = GammaDistribution.FromInterval(1., 8., 0.9)          // Shape 2.90 and rate 0.769.
let share = BetaDistribution.FromInterval(0.1, 0.4, 0.9)        // Shapes 4.78 and 15.56.
let change = StudentTDistribution.FromInterval(4., -5., 5., 0.9) // Four degrees of freedom.
let struct (low, high) = wait.GetInterval 0.9                   // 1 and 8.
```

- **The two sides are equal.** The probability that is left is always split in half. PreliZ's `maxent` splits it in
  another way for a distribution that leans to one side, so its parameters differ.
- **The range does not choose the distribution.** Between 1 and 8 in 90% of cases, a value above 15 has a probability of
  0.4% for a log-normal distribution, 0.07% for a gamma and 0.00004% for a normal one. The normal distribution also gives
  a value below zero 1.7%. Compare the parts that matter to you.
- **A range can have no fit.** Ends that are very close together or far apart can need a gamma or beta shape out of
  range. `FromInterval` then throws `ArgumentOutOfRangeException`.

#### Accuracy

The table gives the largest relative error found in `Density`, `CumulativeProbability` and `UpperProbability`, rounded
up. The largest found in a mean, variance or standard deviation is 2e-15. The errors are measured against exact values
and are not guarantees. `ProbabilityBetween` can lose more digits when its ends are close together.

| Distribution | Probabilities from 1e-8 | Down to 1e-300 |
| --- | ---: | ---: |
| Standard normal, exponential, log-normal, triangular | 1e-15 | 1e-15 |
| Normal with another mean or standard deviation, half-normal, t, half-t | 2e-14 | 5e-13 |
| Chi-squared, gamma, beta | 3e-14 | 2e-12 |
| F | 6e-14 | 4e-12 |

- **Range.** The checks cover scales and rates from 1e-10 to 1e10, and every shape and number of degrees of freedom that
  the distributions take. At a large shape even a small relative change in the rate or scale, such as its rounding, can
  cause a much larger relative change in a tail.
- **Small shapes.** With less than one degree of freedom, or a shape below a half, the error for probabilities from 1e-8
  can reach 3e-13 for F, 2e-13 for chi-squared and gamma, and 5e-14 for beta and half-t.
- **Log-normal distributions with little spread.** The table holds for a `logStandardDeviation` from 1e-16. A smaller
  one loses digits. Below about 1e-40, an amount next to 1 can give a wrong probability, density or log density.
- **Quantiles.** A quantile gives back its probability within 2e-12, apart from the rounding of the quantile itself.
  This was checked for shapes up to 100,000. A triangular quantile close to zero has a larger relative error if `low` is
  negative and `high` is positive. The error can reach about 5e-16 of the larger limit.

### Counts

`PoissonDistribution` describes a number of events in a fixed time, when they happen independently and at a constant
average rate. Its mean can be any number from 0 to `int.MaxValue`. `BinomialDistribution` describes the number of
successes in a fixed number of trials, when they are independent and each succeeds with the same probability. It takes
what `NextBinomial` takes, including zero trials and a probability of 0 or 1. A count is an `int`.

| Method | SciPy name | Result |
| --- | --- | --- |
| `Probability(k)` | `pmf` | The probability of exactly `k` |
| `LogProbability(k)` | `logpmf` | The natural logarithm of that probability |
| `CumulativeProbability(k)` | `cdf` | The probability of `k` or less |
| `UpperProbability(k)` | `sf` | The probability of more than `k` |
| `Quantile(p)` | `ppf` | The smallest count whose `CumulativeProbability` is at least `p` |
| `UpperQuantile(p)` | `isf` | The smallest count whose `UpperProbability` is at most `p` |

```csharp
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

var calls = new PoissonDistribution(mean: 6); // Calls in an hour.
var ten = calls.Probability(10);              // 0.041
var moreThanTen = calls.UpperProbability(10); // 0.043
var tenOrMore = calls.UpperProbability(9);    // 0.084
var enough = calls.UpperQuantile(0.01);       // 12, so more than 12 calls come in at most 1% of hours.
int[] hours = calls.Sample(1000, new Philox(seed: 42));

var faults = new BinomialDistribution(trials: 100, probability: 0.05); // Faulty parts in a box of 100.
var tenOrMoreFaults = faults.UpperProbability(9);                      // 0.028
var limit = faults.UpperQuantile(0.01);                                // 11, so at most 1% of boxes have more than 11.
```

```fsharp
open Axiotypic.Numerics.Distributions
open Axiotypic.Numerics.RandomNumbers

let calls = PoissonDistribution(mean = 6.)  // Calls in an hour.
let ten = calls.Probability 10              // 0.041
let moreThanTen = calls.UpperProbability 10 // 0.043
let tenOrMore = calls.UpperProbability 9    // 0.084
let enough = calls.UpperQuantile 0.01       // 12, so more than 12 calls come in at most 1% of hours.
let hours = calls.Sample(1000, Philox(seed = 42))

let faults = BinomialDistribution(trials = 100, probability = 0.05) // Faulty parts in a box of 100.
let tenOrMoreFaults = faults.UpperProbability 9                     // 0.028
let limit = faults.UpperQuantile 0.01                               // 11, so at most 1% of boxes have more than 11.
```

For positive `k`, use `UpperProbability(k)` for more than `k` and `UpperProbability(k - 1)` for at least `k`.

To compare how well distributions fit some counts, add up `LogProbability` for each, as with
[log densities](#log-densities). It stays finite where the probability is too small for a `double`. It is minus infinity
for a count that is not possible, such as one below zero.

The quantile of 0 is 0, the smallest count. A Poisson count has no upper limit, so `Quantile(1)` and `UpperQuantile(0)`
throw `OverflowException`, unless the mean is zero. So does a quantile above `int.MaxValue`, which only a mean near that
limit has. For a binomial count, both are the number of trials, or 0 if no trial can succeed. A probability that is NaN
or outside 0 to 1 throws `ArgumentOutOfRangeException`.

`Sample` draws the same counts as `NextPoisson` or `NextBinomial` from the same source. It does not apply `Quantile` to
a uniform draw.

Compared with exact values, the largest relative error found is 2.5e-14 for probabilities from 1e-8, and 1.1e-12 for
those down to 1e-300. The largest error found in a logarithm is 2e-15 times one plus its size.

### Fixed totals and groups

`MultinomialDistribution` divides a fixed number of trials among mutually exclusive categories. The constructor
accepts finite probabilities from zero to one with sum within 10⁻¹² of one. It snapshots and normalizes them.
Use `FromWeights` to normalize arbitrary finite nonnegative weights, such as independent Poisson rates given the
total count. At least one weight must be positive. A positive normalized weight too small to represent is an error.

```csharp
var counts = MultinomialDistribution.FromWeights(7, [2, 3]);
var mass = counts.Probability([3, 4]);       // 0.290304
var sample = new MultinomialDistribution(50, [0.04, 0.12, 0.84]);
var firstTwo = sample.Marginal([0, 1]);    // Binomial with 50 trials and probability 0.16
var pair = sample.Conditional(8, [1, 0]);  // Given 8 in these categories, in the requested order
var expected = pair.Mean(0);                // 6
var covariance = sample.Covariance(0, 1);   // -0.24
```

The conditional law needs a possible subtotal and a positive probability for the selected categories.
`Covariance(i, i)` gives the variance. A zero count in a category of probability zero contributes a factor of
one. A positive count there, a negative count or a wrong total has probability zero and log probability minus
infinity. A wrong vector length is an argument error. `LogProbability` adds conditional binomial log masses,
so a positive mass can retain a finite logarithm even when `Probability` underflows.

`ProductMultinomialDistribution` fixes a separate total for each independent group. It concatenates the groups
in input order. `GroupStarts` gives their positions even when they have different widths or zero trials.

```fsharp
open System
open Axiotypic.Numerics.Distributions

let a = MultinomialDistribution.FromWeights(30, ReadOnlySpan [| 2.; 28. |])
let b = MultinomialDistribution.FromWeights(20, ReadOnlySpan [| 6.; 14. |])
let groups = ProductMultinomialDistribution(a, b)
let covariance = groups.Covariance(0, 2) // 0, with means 2 and 6 as before
let cells = groups.SampleByGroup(seed = 42UL, run = 5L, firstJob = 16L)
```

`Sample(rng)` draws from a caller-owned stream. Within a group, the largest category takes the remainder
(first in a tie). The others use conditional binomial draws in input order. `SampleByGroup` gives each group a
separate `PhiloxStreams.Create` stream with operation `NumericsMultinomial` (514), the supplied seed and run,
and job `firstJob + group index`. Empty groups reserve their job. Record the stream scheme, arguments, category
order and group order. Use different runs or disjoint job ranges to keep replicate draws independent.

### Priors for correlation matrices

`LkjCorrelationDistribution` is a prior for a correlation matrix, from Lewandowski, Kurowicka and Joe (2009). Its
density is proportional to the determinant raised to the power η − 1. With η = 1 every correlation matrix is equally
likely, and a larger η favors weaker correlations. It works with the lower Cholesky factor L of the matrix L Lᵀ.
`CorrelationCholesky` converts between that factor and q(q − 1)/2 unconstrained numbers, where q is the order.

```csharp
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using System.Numerics.Tensors;

var prior = new LkjCorrelationDistribution(order: 3, eta: 2);
double[] t = [Math.Log(4), -Math.Log(9), Math.Log(4)];
var factor = new TensorSpan<double>(new double[9], [3, 3]);
CorrelationCholesky.Constrain(t, factor); // approximately [1, 0, 0], [0.6, 0.8, 0], [-0.8, 0.36, 0.48]
double density = prior.LogDensityOfCoordinates(t); // approximately -7.2573
prior.SampleFactor(new Pcg64Dxsm(seed: 12345), factor);
CorrelationCholesky.Unconstrain(factor, t);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Numerics.Distributions
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.RandomNumbers

let prior = LkjCorrelationDistribution(order = 3, eta = 2.)
let t = [| log 4.; -(log 9.); log 4. |]
let lower = Array.zeroCreate<float> 9
let shape = [| 3n; 3n |]
CorrelationCholesky.Constrain(t, TensorSpan<float>(lower, ReadOnlySpan shape))
let density = prior.LogDensityOfCoordinates(t) // approximately -7.2573
prior.SampleFactor(Pcg64Dxsm(12345UL), TensorSpan<float>(lower, ReadOnlySpan shape))
CorrelationCholesky.Unconstrain(ReadOnlyTensorSpan<float>(lower, ReadOnlySpan shape), t)
```

- **Coordinates.** Each is ln((1 + c) / (1 − c)) for a partial correlation c, one for each entry below the diagonal, row
  by row. This is twice Stan's unconstrained coordinate. The partial correlation in row i and column j allows only for
  the variables before j, unlike [`ColumnStatistics.PartialCorrelationMatrix`](#every-pair-of-columns), which allows for
  all the others.
- **Densities.** `LogDensityOfCoordinates` includes the whole change of variables, so use it alone when you sample the
  unconstrained numbers. `LogDensityOfFactor` gives the log density of the entries below the diagonal. Both include the
  normalization constant.
- **Range.** A matrix can be too close to singular for a factor in double precision. `Constrain` and `SampleFactor` then
  throw `ArithmeticException` and leave the destination as it was. In `SampleFactor` this is likely only when η is far
  below one.

## Proportion intervals and count mixtures

In `Axiotypic.Numerics.Statistics`, `ProportionInterval` takes a count of successes, a positive trial count and a
central confidence level between 0 and 1 (default 0.95). All three methods use the normal approximation without a
continuity correction.

| Method | At zero or all successes | With both outcomes observed |
| --- | --- | --- |
| `Wilson` | One limit is exactly 0 or 1 | Inverts the score test and stays within [0, 1] |
| `Wald` | Both limits equal the observed proportion | Can extend outside [0, 1] |
| `Logit` | Throws `ArgumentOutOfRangeException` because the log odds are undefined | Computes limits on the log odds and transforms them back |

```csharp
var (lower, upper) = ProportionInterval.Wilson(0, 10); // 0 to about 0.278
var (mean, variance) = CountMoments.MixedPoisson(rateMean: 2, rateVariance: 2); // 2 and 4
var (index, test) = CountMoments.PoissonDispersion([10, 20, 30]); // 5, chi-squared 10 on 2 df
```

```fsharp
open System
open Axiotypic.Numerics.Statistics

let struct (lower, upper) = ProportionInterval.Wilson(0, 10)
let struct (mean, variance) = CountMoments.MixedPoisson(rateMean = 2., rateVariance = 2.)
let struct (index, test) = CountMoments.PoissonDispersion(ReadOnlySpan [| 10; 20; 30 |])
```

Supply the moments of the random rate or probability to `CountMoments`. A Poisson count with random rate has
variance equal to the rate mean plus the rate variance. Two conditionally independent counts sharing that rate
have covariance equal to the rate variance. For `MixedBinomial`, all n trials share one probability with mean p
and variance v. This adds n(n − 1)v to the usual variance np(1 − p).

For a fixed total n and Dirichlet concentrations summing to A, `DirichletMultinomialCovariance` multiplies the
ordinary multinomial covariance at the mean probabilities by (n + A)/(1 + A). Pass the same index twice for a
variance. The category indices start at zero.

Use `PoissonDispersion` for independent counts with equal exposure and a common rate under the null hypothesis.
The index is the sample variance divided by the sample mean. Conditional on the total, the expected counts are
equal. The test uses the approximate upper chi-squared tail with one fewer degree of freedom than the number of
counts. A large index suggests overdispersion. With all counts zero, the index, statistic and p-value are undefined.

## Hypothesis tests

`TTest` and `ChiSquaredTest` accept spans, tensor spans and series of numbers and report results as `double`.
`Independence` takes a `NumericMatrix<T>`, `ReadOnlyNumericMatrix<T>` or rank-two tensor span.

| Method | SciPy name | Question |
| --- | --- | --- |
| `TTest.OneSample(sample, mean)` | `ttest_1samp` | Is the population's mean this value? |
| `TTest.Paired(x, y)` | `ttest_rel` | Is the mean difference between pairs zero? |
| `TTest.TwoSample(x, y)` | `ttest_ind` with `equal_var=False` | Do two populations have the same mean? |
| `ChiSquaredTest.GoodnessOfFit(observed, expected)` | `chisquare` | Do counts fit a distribution? |
| `ChiSquaredTest.Independence(table)` | `chi2_contingency` | Are the rows and columns of a table independent? |

```csharp
using Axiotypic.Numerics.Statistics;

double[] treated = [10.2, 11.5, 9.8, 12.1, 10.9];
double[] control = [8.9, 9.4, 10.1, 9.0];

var result = TTest.TwoSample(treated, control);
var p = result.PValue;                                // 0.0188
var (lower, upper) = result.GetConfidenceInterval();  // 0.353 to 2.747, for the difference of 1.55.
```

`TwoSample` is Welch's test, which does not assume that the variances are equal. SciPy assumes it by default. For the
same result, set `equalVariances: true`. Pass an `AlternativeHypothesis` for a one-sided test, and a `difference` to
test for one other than zero.

A missing or infinite value gives a p-value of NaN. With no sample spread, a nonzero difference from the
tested value gives an infinite statistic. The p-value is zero, or one for a one-sided test in the opposite
direction. If the difference is zero too, both the statistic and p-value are NaN.

`Paired` and `TwoSample` keep the small differences between large integers and decimals, also if the two samples have
different types. Their values can even be too large for a `double`, such as those of a `BigInteger`. The differences
between them must fit in one. If only one sample has a number type of your own, convert it to the type of the other
first, unless it is an integer type that converts to `BigInteger`.

The chi-squared tests take counts. Without expected counts, `GoodnessOfFit` tests whether every category is equally
likely. `Independence` applies Yates's correction to a table of two rows and two columns, as SciPy and R do, unless
`continuityCorrection` is `false`. A row or column of zeros gives NaN, so leave it out. The p-values are
approximations, so check `SmallestExpectedCount`. A common rule is that it should be at least five.

If summing counts could round a margin, `Independence` uses whole units. For `long` and `ulong` it stores only row and
column totals. Other types may need extra storage proportional to the number of cells.

## Simple linear regression

`LinearRegression.Fit(x, y)` fits a straight line by least squares, as SciPy's `linregress` does. Supply two spans
or two series with one response in `y` for each predictor value in `x`. The element types can differ.

```csharp
using Axiotypic.Numerics.Statistics;

int[] x = [0, 1, 1, 3, 3, 4];
double[] y = [1, 3, 5, 3, 4, 7];
var fit = LinearRegression.Fit(x, y);
var estimate = fit.Predict(3);                     // 4.75
var (low, high) = fit.GetSlopeConfidenceInterval(); // −0.397 to 2.231
var p = fit.PValue;                                // 0.125
```

The fit reports the slope and intercept, their standard errors, the residual standard deviation, Pearson's
`Correlation` and `RSquared`. The t statistic and p-value test whether the slope is zero. Pass
`AlternativeHypothesis.Greater` or `Less` for a one-sided test and slope interval. The intercept interval is
always two-sided. Inference assumes independent normal errors of equal variance.

The default fit needs at least two distinct predictor values. With only two pairs, the line is determined but
there are no residual degrees of freedom, so the errors, test and intervals give NaN. A constant response gives
a horizontal line and undefined correlation and slope test. Set `includeIntercept: false` to fit through zero.
Then at least one predictor must be nonzero, the correlation and R² are uncentered, and the fixed intercept has
no standard error or interval. Both fits require at least two pairs.

For a nearly perfect fit, rounding the slope before computing the errors can turn a straight line into one
with apparent scatter, or hide a small residual. A rounded slope can also distort a small intercept when both samples
are far from zero. In these cases, or when scaling would lose a small value, the fit can use exact integer sums and
products before converting the results to `double`. This costs extra time and memory.
The sums read integers, decimals and binary floating-point values exactly. They round a fractional number type of
your own to `double` first, which can merge close values.

Values such as those of a `BigInteger` or a `Decimal128` can be too large for a `double`. A fit with an intercept
still works if the distances between them fit in one, and also uses exact sums. A line through zero needs the values
themselves, so its slope and statistics are NaN.

The exact sums of such values cannot read a number type of your own that holds fractions or does not convert to
`BigInteger`. A straight line can then show a little scatter. The intercept is NaN if every value of a sample is too
large for a `double`.

If an estimate is itself too large for a `double`, it is infinite. The end of its confidence interval nearer zero is
then NaN, because it may still fit, unless the standard error is too small to matter.

## Least squares and multiple linear regression

Use `LeastSquares.Solve(design, response)` for a complete design matrix. Include a column of ones yourself if required.
To reuse the same pivoted Householder QR decomposition for several responses, call `LeastSquares.Create(design)`
once and `Solve(response)` on it for each response. Results include `Coefficients`, `FittedValues`, `Residuals`,
`ResidualNorm`, `ResidualSumOfSquares`, `Rank` and residual `DegreesOfFreedom`.

`MultipleLinearRegression.Fit` takes just the predictors and adds an intercept by default. Each row is one observation.
A response can be a span or a rank-one tensor. Use `MultipleLinearRegression.FitPredictor` for prediction alone. It
keeps the coefficients and scaling information and skips the per-observation diagnostics and coefficient covariance.

```csharp
using Axiotypic.Numerics.Statistics;
using System.Numerics.Tensors;

double[] data = [0, 0, 1, 1, 2, 0, 3, 1, 4, 0, 5, 1];
double[] response = [3, 4, 7, 9, 10, 12];
var predictors = new ReadOnlyTensorSpan<double>(data, [6, 2]);
var model = MultipleLinearRegression.Fit(predictors, response);
double prediction = model.Predict([6, 1]);
var firstSlope = model.GetCoefficientTest(1);
var interval = firstSlope.GetConfidenceInterval();
```

An estimated intercept comes first in `Coefficients`, `StandardErrors` and the row-major `Covariance` matrix. `Slopes`
follows the predictor order. With `includeIntercept: false`, index zero selects the first slope, and R² uses uncentered
sums of squares. The model reports `RSquared`, `AdjustedRSquared`, `ResidualStandardDeviation`, `FStatistic` and
`FProbability`. The F test considers all slopes jointly. Each two-sided t test considers one coefficient.

If rounding could change the tests, `GetCoefficientTest` and `ApplyCovarianceFactor` throw `InvalidOperationException`,
and the F statistic and its p-value are NaN. The columns of the design then nearly depend on each other, or the model fits
the response exactly. A steep trend over a predictor far from zero, such as Unix time, keeps its tests, because the
solver stores each coefficient as two numbers if one loses too many digits.
[Least squares](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Least-squares.md) has the details.

The QR solver and regression require a nonempty finite design with full numerical column rank and at least
as many observations as coefficients. A saturated regression gives NaN for standard errors,
tests and intervals. Inference assumes independent normal errors of equal variance.

`LeastSquares.SolveMinimumNorm(design, response)` uses SVD and accepts wide and rank-deficient designs. It reports the
rank retained after truncation. The optional `relativeTolerance` defaults to the larger matrix dimension times 2⁻⁵².
Singular values at or below this fraction of the largest are discarded. The same cutoff applies to `svd.GetRank()`,
`svd.Solve()` and `svd.GetPseudoInverse()`.

## Shapiro–Wilk test

`ShapiroWilkTest.Normality(sample)` tests whether independent observations could come from a normal population.
A small p-value is evidence against normality. The input span or series stays in its original order.

```csharp
using Axiotypic.Numerics.Statistics;

int[] sample = [0, 1, 1, 2, 0, 1, 2, 3, 1];
var result = ShapiroWilkTest.Normality(sample);
var w = result.Statistic; // 0.9035
var p = result.PValue;    // 0.2729
```

At least three values are required. The p-value is exact for three values. Larger samples use Royston's
approximation (AS R94). Above 5,000 observations the p-value can be unreliable. A constant sample gives NaN
for both W and its probability because the sample has no spread.

`LinearRegression.Fit` and `ShapiroWilkTest.Normality` calculate in `double`. A missing or infinite observation gives
NaN for the estimated quantities. `LeastSquares` and `MultipleLinearRegression` throw `NumericsArgumentException` for
one. Remove unwanted observations before calling any of them, keeping pairs together.

## Tests of an even spread

If a model predicts well, its probability integral transform (PIT) values spread evenly between 0 and 1. The PIT value of
an observation is the probability that the model gave to a value at or below it. If the chains of a sampler agree, the
ranks of each chain among all the draws spread evenly too. The two need different methods:

| Values | Call | Allows for |
| --- | --- | --- |
| PIT values, including leave-one-out ones | `UniformityTest.PitValues` | Values where a high one makes others lower, but not values that rise and fall together |
| Ranks of two or more chains or other samples | `RankBand` | Ranks that depend on each other between samples, but not draws that do within one |

### PIT values

```csharp
using Axiotypic.Numerics.Statistics;

double[] pit = [0.42, 0.003, 0.88, 0.991, 0.17, 0.996, 0.65, 0.008];
var test = UniformityTest.PitValues(pit);
var p = test.PValue;                     // 0.0142
var contributions = test.Contributions;  // -5.50, -3.04, -4.58, 21.44, -5.20, -3.66, -5.50, 28.46
```

```fsharp
open Axiotypic.Numerics.Statistics

let test = UniformityTest.PitValues [| 0.42; 0.003; 0.88; 0.991; 0.17; 0.996; 0.65; 0.008 |]
let p = test.PValue // 0.0142
```

A small p-value is evidence against an even spread. `Contributions` shows where the evidence comes from, and adds up to
`Statistic`. Look first at the largest. A few large contributions can make the others negative, even for a value as
unusual as 0.003 here.

This is the POT-C test of [Tesso and Vehtari (2026)](https://arxiv.org/abs/2603.02928). Before you rely on it, know its
limits:

- **The p-value is approximate.** At a nominal 5%, the test rejected 6% to 7% of 10,000 good samples of each of the
  sizes 20, 100 and 1,000.
- **Some dependence makes it reject good models.** Leave-one-out values depend on each other. If a high value makes the
  others lower, as when the rows of a group share an unknown mean, the test is cautious. It rejected less than 2% of such
  samples. If the values rise and fall together, it rejects too often. With 100 values and a correlation of 0.05 between
  every two, it rejected about 40% of good samples.
- **The p-value is at most 0.5.** Compare it with a small level. A value near 0.5 is not strong support for the model.
- **It finds predictions that are too narrow more easily than ones that are too wide.** With 20 values, it rejected 97%
  of samples from a model with half the true spread, and 33% from one with twice the true spread.
- **The values must be continuous.** For counts, choose a random point inside each step. A value of exactly 0 or 1 makes
  the p-value almost 0.
- **A share of simulated draws needs a correction.** Calculate PIT values from the distribution of the model where you
  can. The share of S draws at or below an observation is 0 or 1 by chance about twice in S + 1 times. With 1,000
  observations and 4,000 draws, the test then rejected about 40% of good samples. Pass a corrected share instead:

```csharp
// share holds the part of the 4,000 draws for each observation that is at or below it.
var corrected = Array.ConvertAll(share, s => ((4_000 * s) + rng.NextDouble()) / 4_001);
```

### Ranks of several chains

`RankBand.Create` simulates samples from a common distribution and estimates simultaneous limits for all their rank
curves. The limits depend on the simulation settings and random draws. Reuse a band for quantities with the same
number and size of samples. `Compare` ranks the draws and gives a curve for each sample.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

var rng = new Philox(42);
var band = RankBand.Create(sampleCount: 4, sampleSize: 250, rng); // targets 95% simultaneous coverage

// 250 draws of the first chain, then 250 of the second, and so on. The third chain is out of place.
var draws = new double[1_000];
rng.Fill(draws.AsSpan());
for (var i = 500; i < 750; i++)
{
    draws[i] += 0.3;
}

var curves = band.Compare(draws, rng);
var agree = curves.AreInside;     // false
var third = curves.GetCurve(2);   // its height at each of band.Points, between band.Lower and band.Upper if it agrees
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Statistics

let rng = Philox 42
let band = RankBand.Create(4, 250, rng)
let draws = Array.init 1_000 (fun i -> rng.NextDouble() + (if i / 250 = 2 then 0.3 else 0.0))
let curves = band.Compare(ReadOnlySpan draws, rng)
let agree = curves.AreInside // false
```

- **The draws of a chain must be nearly independent.** Draws that resemble the ones before them make good chains leave the
  band too often. Keep only every kth draw first.
- **One chain that differs moves the ranks of the others.** In the example, all four curves leave the band. Compare the
  curves to see which one goes the other way.
- **Equal draws are put in a random order,** so that no chain is favored. This is what `Compare` needs the generator for.
- **Do not use the band for leave-one-out PIT values.** It assumes that they are independent.

This is the simulation method for several samples of
[Säilynoja et al. (2022)](https://doi.org/10.1007/s11222-022-10090-6).

## Resampling

`Resampler.Resample` groups observations into calendar periods, with weeks starting on Sunday. Supply one timestamp per
value in nondecreasing order. Equal times retain their input order. `DateTimeOffset` and `DateTime64` use UTC periods.
`DateTime` uses the supplied wall-clock times. Local times repeat an hour when daylight saving time ends, and are then
out of order, so use `DateTimeOffset` for them. The result has `period` and `value` columns. By default it skips periods
that contain no observations. Values keep their type, and the mean of a period is the one that `Stats.Mean`
gives. An integer mean drops its fraction, so resample `double` values to keep it. For a sum or a mean, the integers
of a period are added in order. A running total that does not fit throws `OverflowException`, even if the final one
would fit, so widen narrow integers first.

When periods are skipped, a lag of one row can skip a month. With values in January, February and April, it compares
April with February. Pass `ResamplingOptions` to give every period a row before you compare rows:

```csharp
DateTime[] dates = [new(2024, 1, 10), new(2024, 2, 20), new(2024, 4, 3)];
double[] income = [10, 20, 40];
var options = new ResamplingOptions { EmptyPeriods = EmptyPeriods.Missing, DataThrough = new(2024, 4, 15) };
var months = Resampler.Resample<double>(
    dates, income, ResamplingFrequency.Monthly, ResamplingMethod.Sum, options);
// value: 10, 20, NaN, 40
// complete: true, true, true, false
```

```fsharp
let dates = [| DateTime(2024, 1, 10); DateTime(2024, 2, 20); DateTime(2024, 4, 3) |]
let income = [| 10.0; 20.0; 40.0 |]
let options = ResamplingOptions(EmptyPeriods = EmptyPeriods.Missing, DataThrough = DateOnly(2024, 4, 15))
let months =
    Resampler.Resample<float>(
        ReadOnlySpan dates, ReadOnlySpan income, ResamplingFrequency.Monthly, ResamplingMethod.Sum, options)
```

- **Empty periods.** `EmptyPeriods.Missing` gives a period without observations NaN or NA. `EmptyPeriods.Zero` gives it
  zero, which suits a sum of payments and rarely suits a mean or a balance. A `decimal` or plain integer cannot be
  missing, so `Missing` throws `OverflowException` for one if a period is empty. Use `double` or `NaInt<T>` instead.
- **Start of the year.** `FirstMonthOfYear` moves the years and quarters. A period is known by its first day, so with 4,
  March 2024 is in the year that starts on 1 April 2023.
- **How far the data runs.** A half-finished month looks like a fall in income. `DataThrough` is the last day that the
  data covers in full. It adds a `complete` column, which is false for each period that ends after that day. With
  `Missing` or `Zero`, it also adds the empty periods up to that day. Without it, the result says nothing about
  completeness, because a last entry on 3 April can belong to a complete month.

## Lags, changes and rolling statistics

`Lag`, `Difference` and `RelativeChange` compare each row with an earlier one. `RollingVariance` and
`RollingCorrelation` cover each row and the ones just before it. All of them keep the length and name of the series and
mark the first values, which are undefined, as missing. They drop categories and value labels. After a lag of category
codes, attach them again with `WithCategories` and `WithValueLabels`.

```csharp
var income = Series.Create([10.0, 11, 22, 22], "income");
var last = income.Lag(1);                   // NaN, 10, 11, 22
var change = income.Difference(1);          // NaN, 1, 11, 0
var growth = income.RelativeChange(1);      // NaN, 0.1, 1, 0
var variance = income.RollingVariance(2);   // NaN, 0.5, 60.5, 0

var exact = Series.Create([10m, 11m]);
var converted = exact.Difference<decimal, double>(1);   // NaN, 1

double[] values = [10, 11, 22, 22];
var results = new double[4];                            // yours to use again, so the call allocates nothing
Stats.RollingVariance(values, 2, results);     // NaN, 0.5, 60.5, 0
```

```fsharp
let income = Series.Create([| 10.0; 11.0; 22.0; 22.0 |], "income")
let growth = income.RelativeChange<float> 1        // nan, 0.1, 1, 0
let variance = income.RollingVariance<float> 2     // nan, 0.5, 60.5, 0

let results = Array.zeroCreate<float> 4            // yours to use again, so the call allocates nothing
Stats.RollingVariance(ReadOnlySpan [| 10.0; 11.0; 22.0; 22.0 |], 2, Span results)
```

- **Rows, not dates.** A lag counts rows. Give every period a row first, as [Resampling](#resampling) shows, or a lag of
  one row can skip a month.
- **Percentage changes.** `RelativeChange` gives a fraction, so 0.1 is a rise of 10%. A change from zero is infinite, or
  NaN if both values are zero. A change from an infinite value to a finite one is -1. A change to or from a missing
  value is missing, and no gap is filled. The values can be outside the range of a `double`, as those of `Decimal128`
  and `BigInteger` can. Your own number type must always convert to `double`. If it holds fractions, or does not convert
  to `BigInteger` as well, its finite values and the differences between them must be zero or in the normal range of a
  `double`.
- **`decimal` and plain integers.** They cannot hold the missing first values, so a lag or a difference throws
  `OverflowException`. Name a result type that can: `double` for `decimal`, and `double` or `NaInt<int>` for integers. An
  integer result drops the fraction of each value first, so the change from 10.95 to 11.05 would be 1. A relative change
  needs a floating-point result.
- **`float` and `Half` results.** A difference or relative change is rounded once, from its exact value. The exception
  is a number type of your own that holds fractions or does not convert to `BigInteger`. Its change can be rounded to
  `double` first, so the result can be one unit in the last place away.
- **F#.** Name the type of the values, as above, so that the compiler can choose between the two forms of a method.
- **Rolling windows.** Only complete windows have a result. This matches pandas and differs from `MovingAverage.Simple`,
  which leaves the incomplete windows out and so returns a shorter array. A missing value makes each window that
  holds it NaN. Each window is computed afresh, so the time grows with the length times the window.
- **Rolling windows of a span.** `Stats.RollingVariance` and `RollingCorrelation` write to a span of yours,
  whose type sets that of the results. It needs one element for each value, and may be the input itself.

## Missing values

`NaInt<T>`, `NaFloat<T>` and `NaValue<T>` hold a value or NA. `NaFloat<T>` uses NaN for NA. `NaValue<T>` stores
a separate flag, so a [decimal series](#series-storage) can use the full decimal range. It also works for types
such as `string` and `bool`. `NaValue<T>`, `Trilean` and `DateTime64` come from
[Axiotypic.Core](https://github.com/axiotypic/axiotypic-dotnet/blob/main/core/src/Axiotypic.Core/README.md),
in the `Axiotypic` namespace.

`NaInt<T>` reserves `T.MaxValue` for NA. The constructor, `FromValue`, `Parse` and both implicit inputs (`T` and
`T?`) reject that integer with `ArgumentOutOfRangeException`. A nullable input with no value becomes NA. Use
`TryFromValue` to check an integer before storing it. If the maximum is real data, choose a representation that can
hold it, such as `NaInt<long>` for an `int`.

```csharp
bool accepted = NaInt<int>.TryFromValue(int.MaxValue, out var value); // false
int? input = null;
NaInt<int> missing = input; // NA
```

```fsharp
let accepted, value = NaInt<int>.TryFromValue System.Int32.MaxValue // false
let missing: NaInt<int> = NaInt<int>.op_Implicit (System.Nullable<int>()) // NA
```

Arithmetic or a checked conversion that reaches the reserved integer throws `OverflowException`. A saturating or
truncating conversion gives `T.MaxValue - 1` instead. Division and remainder by zero give NA.

`default` is 0 for `NaInt<T>` and `NaFloat<T>`, and NA for `NaValue<T>`.

`CopySign` returns NA when the value or the sign is NA. With a plain `double`, it copies the sign bit of a NaN.

`==` is false when either side is NA, but `Equals` treats two NA values as equal. `<` and `>` are also false for NA in
`NaInt<T>` and `NaFloat<T>`, while `NaValue<T>` orders NA before every other value.

## Categories

A series with a nonempty category set is categorical. Each element is one of the categories or is missing. A missing
element is NA, or NaN in a floating-point series, and the set need not list it. Any other value throws
`NumericsArgumentException`.

A set made with `CategorySet.CreateOrdered`, `ReadOnlyCategorySet.CreateOrdered` or `ordered: true` keeps the
order in which the categories were given, from lowest to highest. `IsOrdered` is then true. The series is
ordinal (`IsOrdinal`) when the set is nonempty. For example, the order 50, 10, 90 puts 10 in the middle.

```csharp
var stages = CategorySet.CreateOrdered("not_yet", "emerging", "achieved");
var series = Series.Create(["emerging", "achieved", "not_yet", "emerging"], "stage", stages);

series.CategoryMedian();        // "emerging"
series.CategoryMax();           // "achieved"
series.CategoryCounts();        // [1, 2, 1]
series.CategoryCodes();         // [1, 2, 0, 1]
bool comesFirst = stages.Compare("not_yet", "achieved") < 0; // true
```

Only an ordered set has positions. `IndexOf`, the indexer and `Compare` throw `InvalidOperationException` for an
unordered set. An ordered set refuses a category listed twice, null and a missing value. `Add` makes the new
category the highest, and removing a category moves the higher ones down. A collection expression gives an
unordered set, as does a constructor that takes only a plain sequence. A set or view made over an ordered category
set, of this library or another, shares its order. To copy an ordered read-only set, call `ToCategorySet`, because
the `CategorySet<T>` constructor reads it as a plain sequence.

`CategoryMin`, `CategoryMax`, `CategoryMedian` and `CategoryQuantile` need ordered categories. A quantile is the
lowest category whose cumulative share of the elements reaches the probability, which is `QuantileMethod.InvertedCdf`
applied to the positions. The result is always a category: the median of an even-sized sample is the lower of its two
middle categories, where the numeric `Median` of the codes 10 and 50 would be 30. Recoding the categories in the
same order gives the same answers. One missing element makes each of these statistics missing, and an empty series
throws `EmptySequenceException`.

`CategoryCodes` gives the position of each element's category, and NA for a missing element. `CategoryCounts` counts
the elements in the order the set lists its categories. It skips missing elements unless an unordered set
explicitly lists the missing value. Even if a comparer treats NaN as equal to zero, NaN has no rank
and does not count toward zero. Counts and copies preserve the comparers of the built-in hash,
frozen and sorted sets, including immutable sets. A sorted set's iteration order does not make it ordinal.
`Median`, `Quantile` and the other numeric statistics ignore categories. The one exception is `CorrelationRatio`. It
uses the categories of the groups, and ignores those of the numbers.

### Custom category equality

If you own a custom set, implement `ICategorySetComparerProvider<T>` and expose its
`IEqualityComparer<T>` through `Comparer`. Otherwise, pass the comparer when wrapping the set with
`CategorySet.Create` or `ReadOnlyCategorySet.Create`.

```csharp
var source = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "low", "high" };
var view = new System.Collections.ObjectModel.ReadOnlySet<string>(source);
var levels = ReadOnlyCategorySet.Create(view, source.Comparer);
var copy = levels.ToCategorySet();
source.Clear();
bool added = copy.Add("LOW"); // false, because the copy already contains "low"
```

The comparer must agree with the set and work independently of its contents. Copies share the comparer and store their
own categories. Series views and copies retain ordering and comparer rules even when the category set is empty. Ordered
copies keep their positions. Without a supplied or recognized comparer, a copy uses default equality. If the copy
would merge distinct categories, it throws `InvalidOperationException`.

### Stable category positions

Use `CategoryLookup<T>` to snapshot a key order for later observations. The supplied order must include each category
exactly once and preserve the declared order of an ordinal set. A lookup rejects missing keys. An unordered set can list
a missing category for counting, but a lookup rejects such a set with an `ArgumentException` on `categories`, even if
the supplied order omits that category. It uses the source equality or sorted comparer and rejects sets with unknown
membership rules. For an opaque set supply its comparer when creating the category set. The keys and comparer must
continue to behave consistently after the snapshot.

```csharp
var keys = CategorySet.Create(new HashSet<string>(["B", "A"], StringComparer.OrdinalIgnoreCase));
var lookup = new CategoryLookup<string>(keys, ["A", "B"]);
keys.Clear();
int position = lookup.IndexOf("b"); // 1
```

`IndexOf` returns −1 for missing and unknown values. Use `CategorySet.IsMissing(value)` to distinguish
the two cases. The [Modeling builder](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/README.md)
uses this distinction to preserve missing rows and reject previously unseen levels.

## Series storage

A series holds one of the 40 element types that `SeriesDataType` tags. The `IEquatable<T>` constraint
cannot name them, so generic code checks `Series<T>.IsSupported`. Every creation path throws
`ArgumentException` for any other type before it allocates or copies.

A `decimal` series stores ordinary .NET decimals, including zero and both extrema. Use `NaValue<decimal>` when
a value can be missing. Its default value is NA. Both forms store present decimals unboxed in arrays and spans.
Reading a present decimal through `SeriesValue` or a frame row boxes it. Use the typed column for repeated calculations.

```csharp
var amounts = Series.Create([1m, 1.0000000000000001m]);
decimal total = amounts.SumChecked();   // 2.0000000000000001
decimal average = amounts.Mean();       // 1.00000000000000005
```

The default sum, mean, extrema and median use decimal arithmetic for decimal inputs. Ordinary decimal rounding applies,
including division in a mean. Checked accumulation can overflow even if the final mean would fit. General quantiles
require an explicit IEEE 754 result type as in `amounts.Quantile<decimal, double>(0.25)`. Conversion can round
distinct decimals to the same value. The same rules apply to tensor reductions. For F# arrays with units of measure, use
`Axiotypic.Numerics.FSharp` and `Measured.meanDecimal`.

In this example, one participant paid nothing and the next has no recorded fee. The frame keeps that distinction
and the two decimal places in `12.50` when it passes through JSON.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

NaValue<decimal>[] fees = [0m, NaValue<decimal>.Na, 12.50m];
DataFrame frame = [Series.Create(fees, name: "fee")];
var options = NumericsJsonSharedOptions.SourceGenerated;
var json = JsonSerializer.Serialize(frame, options);
var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
bool missing = copy.Rows[1][0].ToNaDecimal().IsNa;      // true
byte scale = copy.Rows[2][0].ToNaDecimal().Value.Scale; // 2
```

```fsharp
open System.Text.Json
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Serialization

let present (value: decimal) = NaValue<decimal>.op_Implicit(value)
let fees = [| present 0M; NaValue<decimal>.Na; present 12.50M |]
let frame = DataFrame.Create(Series.Create(fees, name = "fee"))
let options = NumericsJsonSharedOptions.SourceGenerated
let json = JsonSerializer.Serialize(frame, options)
let copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options) |> nonNull
let missing = (copy.Rows[1][0]).ToNaDecimal().IsNa // true
let scale = (copy.Rows[2][0]).ToNaDecimal().Value.Scale // 2
```

Use `ToDecimal()` for a plain decimal cell and `ToNaDecimal()` for a cell that allows NA. Each rejects the other
tag. Check `HasValue` before reading `Value`. The series reports numeric data, but `NaValue<decimal>` does not
implement generic arithmetic. Before calling `Mean` or `SumChecked`, decide how to handle missing values and
extract the decimals. Here the two recorded fees have a mean of 6.25. Replacing the missing fee with zero
would count a third fee and lower the mean.

Choose what to share when creating a series or taking a slice. Both mutable and read-only series offer these slices.

| Call | Elements | Categories and value labels |
| --- | --- | --- |
| `Series.Wrap(array)` or `Series.Wrap(memory)` | Shared | Shared if supplied with the array |
| `Series.Copy(array)` or `Series.Copy(span)` | Copied | Copied if supplied with the array |
| `x.Slice(start, length)` | Shared | Shared if already present |
| `x.SliceWithCopiedMetadata(start, length)` or `x.Slice(start, length, copy: true)` | Shared | Copied |
| `x.CopySlice(start, length)` | Copied | Copied |

```csharp
int[] values = [1, 2];
var shared = Series.Wrap(values);
var copy = Series.Copy(values);
var view = shared.SliceWithCopiedMetadata(0, 1);
var snapshot = shared.CopySlice(0, 1);
values[0] = 3; // shared[0] and view[0] are 3. Both copies still hold 1.
var colors = Series.Repeat("red", 2);
```

```fsharp
let values = [| 1; 2 |]
let shared = Series.Wrap values
let copy = Series.Copy values
let view = shared.SliceWithCopiedMetadata(0, 1)
let snapshot = shared.CopySlice(0, 1)
values[0] <- 3
let colors = Series.Repeat("red", 2)
```

`Series.Repeat("red", 2)` fills both slots. `Series.Create<string>(2, name: "red")` names two empty slots. Fill null
string slots before writing JSON.

Constructors, `Create` and implicit conversions wrap an array or `Memory<T>`. A span, tensor, collection expression,
length, scalar or JSON input gives a series its own array. `AsReadOnly` and the `With` methods share the elements.
`AsReadOnly` shares the categories of a categorical series and takes a snapshot of its value labels.
Writes through the array bypass the indexer's category check and remain visible to read-only views.

Equality compares the name and the elements. The hash uses only the element type and the length, so a
series used as a key stays findable after its name or elements change.

## Data frames

A data frame holds series of equal length as its columns. A `DataFrame` can gain, lose and replace columns. It names each
unnamed column with its position, or with the next free number. A `ReadOnlyDataFrame` keeps the columns and names that
it was given. On both frames, `RowCount` equals `Rows.Count` and `ColumnCount` equals `Count`.

Assigning `frame["new"] = column` renames the series wherever it is used. Use `SetSharedColumn` to give the frame its
own name for the same values. It replaces the first matching column or appends a new one. The name indexer returns
null for a missing column and rejects null on assignment. Check `TryGetValue` before using a label lookup result.
A failed lookup returns the type's default, which can be null or a valid value such as zero.

```csharp
var column = Series.Repeat("red", 2).WithName("color");
column.ValueLabels.Add("red", "Red");
var first = DataFrame.Create(column);
var second = new DataFrame();
second.SetSharedColumn("shade", column); // first still has "color"
var size = (second.RowCount, second.ColumnCount); // (2, 1)
if (column.ValueLabels.TryGetValue("Red", out var color))
    Console.WriteLine(color.Length);
```

```fsharp
let column = Series.Repeat("red", 2).WithName("color")
column.ValueLabels.Add("red", "Red")
let first = DataFrame.Create column
let second = DataFrame()
second.SetSharedColumn("shade", column)
let size = second.RowCount, second.ColumnCount // (2, 1)
match column.ValueLabels.TryGetValue "Red" with
| true, color -> printfn "%s" color
| _ -> ()
```

`Create` takes the columns in order. C# can also use a collection expression.

```csharp
var age = ReadOnlySeries.Create([34, 51], name: "age");
var income = ReadOnlySeries.Create([31.5, 48.0], name: "income");

var frame = ReadOnlyDataFrame.Create(age, income);
ReadOnlyDataFrame same = [age, income];

var row = frame.Rows[1];
double second = row[1].ToFloat64(); // 48
```

```fsharp
open Axiotypic.Numerics

let age = ReadOnlySeries.Create([| 34; 51 |], name = "age")
let income = ReadOnlySeries.Create([| 31.5; 48.0 |], name = "income")

let frame = ReadOnlyDataFrame.Create(age, income)
let row = frame.Rows[1]
let second = row[1].ToFloat64() // 48

// An array of columns with different element types needs its type.
let columns: ReadOnlySeries array = [| age; income |]
let same = ReadOnlyDataFrame.Create columns
```

`Create` copies the list of columns but not the series, so a frame sees later writes to the storage of its columns. If
you pass a `ListCollection<Series>`, the `DataFrame` keeps that list instead of a copy.

### Print a frame

`Console.WriteLine` shows a frame, a series or the result of `Describe` as a table:

```csharp
var dose = Series.Create<NaFloat<double>>([1234.5678, NaFloat<double>.Na, 0.5], name: "dose");
var site = Series.Create(["north", "south", "south"], name: "site");
var trial = new DataFrame("trial") { dose, site };
Console.WriteLine(trial);
```

```fsharp
open System
open Axiotypic
open Axiotypic.Numerics

let present (value: float) = NaFloat<float>.op_Implicit value
let dose = Series.Create([| present 1234.5678; NaFloat<float>.Na; present 0.5 |], name = "dose")
let site = Series.Create([| "north"; "south"; "south" |], name = "site")
let trial = DataFrame.Create(dose, site)
trial.Name <- "trial"
Console.WriteLine trial
```

```text
trial

   dose  site
-------  -----
1234.57  north
     NA  south
    0.5  south

3 rows and 2 columns.
Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Rows.** At most 20 show, from the start and the end, and the table says how many are left out. It reads only the rows
  that it shows, so a long frame costs no more to print than a short one.
- **Columns.** At most 100 show, from the start and the end, and a note says how many are left out. Set `MaxColumns` to
  change the limit, or to `null` to show them all.
- **Numbers.** Only floating-point numbers are rounded. A `decimal` keeps all its digits.
- **Words.** `NA` is a missing value, `NaN` is a number that is not one and `NULL` is a null string. A string that holds
  one of these words looks the same.
- **Value labels.** A column with value labels shows the stored values, which are what your code compares and
  calculates with.
- **Culture.** The text is the same on every machine. Dates look like `2026-12-08`.

To choose the limits or the culture, or to fit the width of a terminal, use a writer from
[Axiotypic.Content](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md):

```csharp
using Axiotypic.Content;

using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { MaxRows = 50, MaxDigits = 4 });
page.Write(trial);
```

```fsharp
open Axiotypic.Content

use page = new ConsoleContentWriter(Console.Out, ContentOptions(MaxRows = 50, MaxDigits = 4))
page.Write trial
```

At a terminal that is too narrow, the writer leaves out more columns from the middle and says how many.

### Bind columns by name and type

Use `frame.Column<double>("hours")` to require one column named `hours` that stores `double` values.
To reuse that requirement, give it a name with `Col.Named<double>("hours")`. A reference holds no data.
The examples ask for the site first even though it is the second column.

```csharp
using Axiotypic.Numerics;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var schema = FrameSchema.Create(site, hours);

ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([0d, 2d], name: "hours"),
    ReadOnlySeries.Create(["A", "B"], name: "site")
];
var columns = visits.Bind(schema);
var secondSite = columns.Column(site)[1]; // "B"
var mean = columns.Column(hours).Mean();  // 1
var first = visits.Column<double>(0);     // the same series as visits.Column(hours)
```

```fsharp
open Axiotypic.Numerics

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let schema = FrameSchema.Create(site, hours)

let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2. |], name = "hours"),
        ReadOnlySeries.Create([| "A"; "B" |], name = "site")
    )

let columns = visits.Bind(schema)
let secondSite = columns.Column(site)[1] // "B"
let mean = columns.Column(hours).Mean<float>() // 1
let first = visits.Column<float>(0) // the same series as visits.Column(hours)
```

These calls work on any `IReadOnlyDataFrame`. Names must be nonblank and match by ordinal, case-sensitive
comparison. If two columns are called `hours`, the exception gives both positions, even when only one column
holds `double`. The name indexer still returns the first match. Use a zero-based position for an unnamed or
repeated column. A lookup never converts values. For example, a `decimal` column cannot supply `NaValue<decimal>`.

For a lookup by name, `Column` scans names without building an index. When you need many columns, `Bind`
indexes the names in one pass. The binding shares the selected series, so later edits to their values are
visible. Bind again after replacing a column or changing a name.

A caller can replace a series through a shared `ListCollection<Series>` without going through the frame.
For these frames and custom frames, even a lookup by position checks all column lengths. Unequal lengths
cause an `ArgumentException`. A binding made before the replacement keeps the original series and row count.

Call `DescribeColumns()` for the names, positions, types and category sets. It reads no cells.
The category sets remain shared.

`Check` reports all missing, ambiguous and mistyped fields in schema order. Extra columns are allowed.
Set `exact` to reject extras, including unnamed columns. This still allows a different column order.

```csharp
var required = FrameSchema.Create(hours, Col.Named<int>("score"));
var check = visits.Check(required, exact: true);
// "score" is missing. "site" at index 1 is extra.
foreach (var issue in check.Issues)
    Console.WriteLine(issue.Code);
```

```fsharp
let required = FrameSchema.Create(hours, Col.Named<int>("score"))
let check = visits.Check(required, exact = true)
// "score" is missing. "site" at index 1 is extra.
for issue in check.Issues do
    printfn "%A" issue.Code
```

### Select rows and columns

Keep visits with a recorded duration and convert hours to minutes. A zero counts as recorded.
Use the same selection for the frame and the weights so that each weight stays with its visit.

```csharp
using Axiotypic.Numerics;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([0d, double.NaN, 2d], "hours"),
    ReadOnlySeries.Create(["A", "A", "B"], "site")
];
double[] weights = [1, 3, 2];
var kept = visits.SelectRows(hours.IsPresent()); // rows 0 and 2
var knownWeights = kept.Apply(weights);          // [1, 2]
var report = visits.SelectColumns(site, hours)
    .TakeRows(kept)
    .WithColumn(hours.Map("minutes", h => 60 * h))
    .DropColumns(hours)
    .RenameColumn(site, "clinic");
// clinic = ["A", "B"], minutes = [0, 120]
```

The F# pipeline uses the `Axiotypic.Numerics.FSharp` package.

```fsharp
open Axiotypic.Numerics
open Axiotypic.Numerics.FSharp

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; nan; 2. |], "hours"),
        ReadOnlySeries.Create([| "A"; "A"; "B" |], "site")
    )

let weights = [| 1.; 3.; 2. |]
let kept = visits |> Frame.selectRows (hours.IsPresent()) // rows 0 and 2
let knownWeights = kept.Apply(weights) // [| 1.; 2. |]
let report =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.takeRows kept
    |> Frame.withColumn (hours.Map("minutes", fun h -> 60. * h))
    |> Frame.dropColumns [ hours ]
    |> Frame.renameColumn site "clinic"
// clinic = [| "A"; "B" |], minutes = [| 0.; 120. |]
```

`SelectColumns` follows your order. `DropColumns` keeps the original order. Each reference must match one column
and appear only once. Use `RenameColumn(0, "clinic")` for an unnamed or repeated name. The result must have
unique names. A frame with rows must keep at least one column.

`WithColumn` replaces an existing name in place or adds a new column at the end. Pass a named series of
matching length or a calculation such as `hours.Map(h => h * 2)`. The calculation reads the input once,
including missing values, and produces a column without categories or labels. Chain calls to use a result
in the next calculation. If your calculation or predicate throws, the operation stops and propagates
the exception. The frame operations leave the input alone. Keep callbacks free of side effects.

Use `visits.FilterRows(hours.Matches(h => h > 0))` when only the frame needs filtering. Both `FilterRows`
and `SelectRows` also accept a Boolean array with one entry per row. `IsPresent()` excludes null, NA and NaN.
It keeps both infinities. If a function passed to `MatchesNullable` returns null, the operation fails unless
you choose `UnknownRowPolicy.Keep` or `UnknownRowPolicy.Discard`.

`TakeRows([2, 0, 2])` copies rows in that order, including the repeat. To reuse the positions, call
`var first = RowSelection.Create(3, [2, 0, 2])`. If `next` selects rows from that result, `first.Then(next)` gives
their positions in the original frame. A selection checks the input length. It cannot detect a different
order in another array of the same length.

`SelectRows` returns a `RowSelection`. Operations that produce a frame return a `ReadOnlyDataFrame`.
Keep the source stable during the call.

| Operation | What the result shares |
| --- | --- |
| Select, drop, rename or supply a series | Built-in series share values. Renaming leaves the source name alone. |
| `SliceRows(start, length)` | A range of the built-in values, even when the input is mutable. |
| `TakeRows`, `FilterRows` or `Snapshot()` | Each copies values, categories and labels. Unused levels and their order survive an empty selection. |

Views share existing category membership. A view of a mutable series copies its value labels.
For a custom series that only exposes a span, even a view copies the values and metadata. The span length
must match `Length`. The copy rejects a series whose `IsCategorical` flag disagrees with its category set.

### Clean and group rows

Each row represents a participant. Trim the site names before grouping so that `" A "` and `"A"` count
toward the same site. Omit missing hours only from the mean. See also the [F# example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.FSharp/README.md#clean-and-group-rows).

```csharp
using System.Collections.Generic;
using Axiotypic.Numerics;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var visits = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([0.0, 2, 0, 2, double.NaN], "hours"));

var clean = visits.WithColumn(site.Trim());
var profile = clean.Profile(); // profile[1].MissingCount is 1
var groups = clean.GroupByColumns(site);
var bySite = groups.Summarize(
    Rows.Count().As("participants"),
    hours.CountPresent().As("recorded"),
    hours.Mean(Missing.Omit).As("mean_hours"));

var firstSite = clean.TakeRows(groups.Members(0)); // rows 0, 3 and 4
var repeated = clean.GroupByColumns(site, hours).DuplicateRows(); // no repeated pairs
var latest = clean.DistinctRows(DuplicateRetention.Last, site); // rows 4 and 2
```

| site | participants | recorded | mean_hours |
| --- | ---: | ---: | ---: |
| A | 3 | 2 | 1 |
| B | 2 | 2 | 1 |

`Profile()` scans each column for missing, present and distinct present counts. It stores one key per distinct
present value. Use `DescribeColumns()` for metadata alone.

`Rows.Count()` includes everyone. `hours.CountPresent()` counts zero hours as recorded. If both B durations
are missing, B still has two participants. Its recorded count is zero and its mean is missing. Calling
`clean.DropMissing(hours)` before grouping would remove B and reduce the participant count at A.

`Mean()` propagates missing entries. `Mean(Missing.Omit)` uses the present entries. Both reject category codes.
The default names are `count`, `hours_present` and `hours_mean`. Use `As` to give each output a unique name.

For `decimal` and `NaValue<decimal>` inputs, the result is `NaValue<decimal>`. The calculation uses the ordinary
decimal mean's rounding and throws on overflow. Other numbers give a `double` with NaN for a missing mean.
`Mean` and `ConvertChecked` require numeric types. A `char` column can serve as a group key. To work with
its UTF-16 code units as numbers, use an explicit calculation such as `code.Map("unit", c => (int)c)`.

`GroupByColumns` records membership once. Reuse it for more summaries or apply a group's `RowSelection` to
another array in the same row order. Keep the original values and metadata stable while using the groups.
Call `Snapshot()` before grouping if the source may change. Each key uses the column's equality rules.
Missing keys match each other. The summary keeps the first spelling and order of observed keys. Unused
categories remain in the metadata without adding rows. An empty input gives an empty summary.

`HasDuplicates` tests whether any key repeats. `DuplicateRows()` selects all occurrences of repeated keys in
input order. `DistinctRows` keeps the first or last row per key, in the order the keys first appeared.
Here `Last` assumes that visits arrived in time order.

For a separate report, suppose a scheduling rule assigns three hours to anyone without a recorded duration.
Apply the rule to a new frame so that it cannot affect the means above.

```csharp
var whole = Col.Named<int>("whole_hours");
var report = clean
    .WithColumn(site.Recode(new Dictionary<string, string> { ["A"] = "Alpha" }))
    .WithColumn(hours.FillMissing(3.0))
    .WithColumn(hours.ConvertChecked(whole))
    .SortRows(whole.Descending(MissingPlacement.Last));
// whole_hours = 3, 2, 2, 0, 0
```

`Trim` and `Recode` leave missing values alone. They translate category keys and value labels, including unused
levels. A merged level keeps its first position. Merging two labeled keys raises an error. A missing value
keeps its own label even when a category comparer treats it as equal to a present value. `Recode` copies
the mapping and applies each replacement once. `FillMissing` requires a present value and, for categories,
a declared level. `ConvertChecked` can round or truncate. It rejects overflow and a missing value the target
cannot store. The converted column has no categories or labels.

Pass sort keys in priority order. Each key needs a direction and a missing placement. `SortRows` respects
declared category order and keeps tied rows in their input order. Text uses ordinal order by default.
For [custom category sets](#custom-category-equality), supply the comparer so that grouping, sorting, profiles
and recoding can match the same values.

### Combine and reshape frames

Two score files list the same visits in different orders. A site table gives the fee for each visit.
The [C# and F# programs](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/CombineVisits)
show the inputs and output. All the operations below copy values and metadata. Each input needs unique,
nonblank column names. Names are case-sensitive.

```csharp
var stage = Col.Named<string>("stage");
var score = Col.Named<double>("score");
var visits = before.AppendRows(after).PivotWider(stage, score, maxColumns: 4);
var joined = visits.JoinWithPositions(fees, Col.Named<string>("site"), Col.Named<string>("code"),
    JoinKind.Left, JoinRelationship.ManyToOne, maxRows: 3);
var scores = joined.Frame.PivotLonger("stage", "score", Col.Named<double>("before"), Col.Named<double>("after"));
```

```fsharp
let stage = Col.Named<string>("stage")
let score = Col.Named<float>("score")
let visits = before.AppendRows(after).PivotWider(stage, score, maxColumns = 4)
let joined =
    visits.JoinWithPositions(fees, Col.Named<string>("site"), Col.Named<string>("code"),
                             JoinKind.Left, JoinRelationship.ManyToOne, maxRows = 3)
let scores =
    joined.Frame.PivotLonger("stage", "score", Col.Named<float>("before"), Col.Named<float>("after"))
```

`AppendRows` keeps the first frame's column order. The second frame can list those columns in any order.
Their names, element types, value labels and category sets must agree, including unused levels, comparison
rules and any declared order. Select the same subset on both frames to append just those columns.

**Choose the relationship.** Each visit has a site, and several visits can share a site. A second fee row for
site A would count both its visits twice. `ManyToOne` rejects that duplicate, even if the site has no visits.

| Relationship | Which present keys must be unique? |
| --- | --- |
| `OneToOne` | Both sides |
| `ManyToOne` | Right only |
| `OneToMany` | Left only |
| `ManyToMany` | Neither side. Each matching pair gets a row. |

Keys must have the same type and comparison rules. Their sets of observed or allowed values can differ.
Missing keys never match and do not count as duplicates. `JoinKind.Inner` keeps matching pairs.
`JoinKind.Left` also keeps each unmatched left row once. The result follows left order, then right order
within each match. The join counts rows against `maxRows` before allocating the result. It keeps all left
columns and omits the right key. Resolve every remaining name collision with `RenameColumn` or `DropColumns`.

`Join` returns the frame alone. `JoinWithPositions` also gives zero-based `LeftRows` and `RightRows`.
In the example, the right positions are 0, -1 and 0. The middle visit had no fee row. A nonnegative
position with a missing fee means that the site supplied a row but left the fee blank.

**Choose the observations.** `PivotWider` uses all columns except the name and value as identifiers.
It gives one row per identifier combination and one value column per observed name, both in first appearance
order. Name categories determine which spellings match. The first spelling supplies the heading. A blank
heading or a collision with an identifier fails. With no identifiers, a nonempty input gives one row.
Both `maxColumns` and the optional `maxCells` include identifiers. Set a cell limit for a sparse input.

Two observations for the same identifier and name fail unless you specify how to combine them. For
additive quantities, pass `combine: (a, b) => a + b` in C# or `combine = fun a b -> a + b` in F#.
The function combines values in input order, including NA. For a group mean, use `GroupByColumns` and
`Summarize` before widening. Averaging successive pairs would give later observations more weight.

`PivotLonger` repeats identifiers for each selected column in turn, then moves to the next row. Selected columns
must agree on type, categories and labels. The result includes missing observations.

Gaps in a wide frame and unmatched right fields in a left join need a type that accepts NA or NaN, such as
`NaValue<decimal>`, `NaInt<int>` or `double`. Keep a separate presence indicator if you need to distinguish
an absent observation from a recorded NA.

## JSON

A data frame stores its columns in `col`. A collection stores its frames in `frames`. Both have an
optional `name`. Mutable frames assign positional names to unnamed columns. Read-only frames
preserve unnamed columns, including inside a collection.

A series stores its values in `vec` and its categories, if any, in `cat`. Both objects have a data-type tag
`d`, a length `l` and an array of values `v`. Readers require `d` before `v` and accept `l` before or after
`v` or omitted. Only `cat` accepts `ord`.

An ordered set has `"ord": true` and lists `v` from the lowest category to the highest. An unordered
set omits `ord`, so its payload is unchanged, and a reader also accepts `"ord": false`. A payload that marks a set
as ordered and lists a missing value fails with `JsonException`. Readers older than `ord` reject the property, so
they refuse an ordinal series instead of reading it as unordered. A series omits `cat` if its set has no
categories, so an ordered set that is empty reads back unordered. JSON does not store custom comparers.
For a round trip, use categories and elements that also match under default equality.

The type-erased mutable and read-only value-label converters read the embedded `d` data-type tag,
`l` length and `v` label-to-value object. The tag and length precede values. Empty collections may omit
`v`. Each metadata property may occur only once. Read-only label collections are snapshots.

`NumericsJsonSharedOptions.SourceGenerated`, which is also `Default`, knows only the types that
`NumericsJsonSerializationContext` lists. For another type, such as a `NaInt<int>` or a `CategorySet<int>` on
its own, it throws `NotSupportedException`. Use `Reflected`, or add a context of your own to a copy of the options.

`JsonSerializer` writes a category set, or a label collection declared with its element type, as a plain array when it
stands alone. The array has no tag and no `ord`, so an ordered set reads back unordered, and the read-only forms cannot
be read back. To keep the order, put the set in a series or call `CategorySetJsonWriter` and `CategorySetJsonReader`.

The `decimal` tag carries JSON numbers. The `na_decimal` tag also accepts `null` for NA. Both tags require exact
decimals in series, categories, labels and individual `SeriesValue` cells. The reader keeps the scale after applying
the exponent, so `12.50` and `1250e-2` both read as `12.50`. It drops trailing zeros only when needed to fit the
28-place scale limit or the 96-bit coefficient. It accepts `10e-29` as `1e-28` and rejects `1e-29`. A number that
would require rounding, a quoted number or `"NA"` raises `JsonException`. A `decimal` vector also rejects `null`.

For a bare JSON array of numbers and nulls, call `SeriesValuesJsonReader.ReadNaDecimalValues` on the opening
bracket. Pass the expected length or `-1` if it is unknown. This reader checks the same precision limits.

Use a decimal-aware reader when exchanging these numbers with other systems. A standalone `NaValue<decimal>` uses
the configured decimal converter. That converter and the reader for a `decimal` data point coordinate can round.

Every reader rejects a number outside the declared type's range with `JsonException`. For a whole-number type it also
rejects a number with a fractional part. A whole number written as `1.0` or `1e3` is accepted and is read from its
digits, so none is rounded away. A floating-point type takes the nearest value it can hold, which must be finite. For
example, `1e39` is out of range for `float32`, and an infinity is written as the string `"Infinity"`.

A series element of a binary floating-point type can also be `"NaN"`, `"NA"`, `"Infinity"` or `"-Infinity"`, in any
case. `"NA"` reads as NaN. In a series of `NaInt<T>` or `NaFloat<T>`, `null`, `"NaN"`, `"NA"` and `"NULL"` all read as
NA, which is written as `null`. The data-type tags also match in any case.

Writing throws `JsonException` for a null `string` element or category, where `NaValue<string>` is the type for missing
text. It also throws for a lone surrogate, which JSON cannot carry, in any `char`, text, label or name.

A data point is written as `{"x":1,"y":2}`. For built-in number types such as `int` and `double`, the shared options
write the array `[1,2]` instead. Neither form can be read as the other.

A coordinate that is NaN or infinite is written as `"NaN"`, `"Infinity"` or `"-Infinity"`, and exactly those three are
read back, when the serializer options allow named floating-point literals. Under strict number handling both directions
fail with `JsonException`, except that writing a `double` or `float` in the object form fails with the
`ArgumentException` of System.Text.Json. `NaInt<T>` and `NaFloat<T>` follow the same rules, as a coordinate or as a
property of another type: a value is a number and NA is `"NaN"`.

`NaValue<T>` is written as the plain value and `Trilean` as `true` or `false`. NA is `null` in both, so a nullable
`NaValue<T>?` or `Trilean?` that holds NA reads back as null. A `SeriesValue` carries its data-type tag, as in
`{"d":"int32","v":5}`, and the tag comes first. It keeps the ticks of a `DateTime` but not its kind, and writes them as
UTC, so convert a local time first. For a `DateTimeOffset` it keeps the instant and writes it with an offset of zero.

A local `DateTime` in a series is written with its offset, and it reads back as local time in the zone of the reader. Two
different times can then become equal, and the categories or value labels of a series cannot hold two equal values. Use
UTC times or `DateTimeOffset` for data that you save.

A series or a `SeriesValue` can hold `Int128`, `UInt128` and their `NaInt<T>` forms, but JSON excludes them. Writing one
throws `NotSupportedException`, and a payload naming one of their tags fails with `JsonException`.

Each series, category set and label collection can contain up to 1,048,576 entries. A declared length
must match the number of entries. The readers reject duplicate metadata properties, duplicate categories,
repeated label names or label values, and nested elements with `JsonException`. Series elements may repeat.
Frame columns may share a name. Lookup by name returns the first match.
