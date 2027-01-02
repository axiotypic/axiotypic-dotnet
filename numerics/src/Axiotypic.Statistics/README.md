# Axiotypic.Statistics

Descriptive statistics, hypothesis tests, probability distributions, resampling and linear regression, for arrays,
spans, tensor spans and series. `Stats` provides descriptive statistics, correlations and checked sums for arrays, spans
and tensor spans. For series, use `SeriesStatistics` for summaries and correlations and `SeriesPrimitives` for sums.
`Sequence` computes sums, extrema, means, modes, variances and standard deviations for `IEnumerable<T>` inputs.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

Call the methods of `Stats` on the values or by name:

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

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
open Axiotypic.DataFrames
open Axiotypic.Statistics

let before = [| 12.1; 11.4; 13.0; 12.6; 11.9 |]
let mean = Stats.Mean<float>(ReadOnlySpan before) // 12.2
```

In C#, the first form works on an array, a `Span<T>`, a `ReadOnlySpan<T>` or a `ReadOnlyTensorSpan<T>`. For a `List<T>`,
call `Sequence.Mean(list)`. In F#, call the methods by name and pass a `ReadOnlySpan`. `Stats.MedianInPlace` sorts your
values, so you can call it only by name. The same is true of the older `Stats.Median` overloads that take a comparer.

A method writes to a caller's span or returns a value. Median, quantiles, `Describe`, the correlation ratio and every
correlation except Pearson's rent scratch buffers. Mode builds a frequency table, and the correlation ratio builds a
table of groups. `SpanPrimitives` compares spans for element-wise equality by operator. For element-wise math over spans,
call `TensorPrimitives` directly.

For a series (one column of a data frame), use `SeriesStatistics` for statistics such as the mean and median.
`SeriesPrimitives` provides sums, minimums, maximums and element-wise operations. Its element-wise operations create a
new series, keep the name and drop categories and value labels. To write into an existing buffer or to work in place,
call `TensorPrimitives` with `AsSpan()` and `AsReadOnlySpan()`.

## Statistics on integers

Use `MeanAsDouble`, `VarianceAsDouble` and `PopulationVarianceAsDouble` to keep fractions. The same names work on
series, on arrays and spans, on [rank-one tensors](#tensor-spans), and on sequences through `Sequence`.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var x = Series.Wrap([1, 2]);
double mean = x.MeanAsDouble();                     // 1.5
double sample = x.VarianceAsDouble(mean);           // 0.5
double population = x.PopulationVarianceAsDouble(); // 0.25
double lower = x.Quantile<int, double>(0.25);       // 1.25
double same = x.Variance<int, double>();            // 0.5
int truncated = x.Mean();                           // 1
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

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
center. For F# arrays with units, use `Measured.mean` and `Measured.variance` in `Axiotypic.Statistics.FSharp`.

With LINQ in scope, `series.Sum()` still uses series arithmetic. For `[int.MaxValue, 1]` it wraps to `int.MinValue`.
Both `series.SumChecked()` and LINQ's `series.AsEnumerable().Sum()` throw `OverflowException`. For
`[1.0, double.NaN, 3.0]`, both series extrema return NaN. LINQ's `Max()` returns 3 and its `Min()` returns NaN.

## Variance of complex numbers

Two different statistics are called the variance of complex numbers, so each has its own name here. Take the difference
of each value from the mean. `ComplexVariance` adds the squared magnitudes of these differences, so the result is a real
number that is never negative. `PseudoVariance` adds the squares themselves, so the result is complex and can be
negative. The values i and -i have a mean of 0. Their magnitudes are both 1, and their squares are both -1.

```csharp
using System.Numerics;
using Axiotypic.Statistics;

Complex[] z = [Complex.ImaginaryOne, -Complex.ImaginaryOne];
double sample = z.ComplexVariance();                 // 2
double population = z.PopulationComplexVariance();   // 1
Complex pseudo = z.PseudoVariance();                 // -2
Complex whole = z.PopulationPseudoVariance();        // -1
```

```fsharp
open System
open System.Numerics
open Axiotypic.Statistics

let z = [| Complex.ImaginaryOne; -Complex.ImaginaryOne |]
let sample = Stats.ComplexVariance(ReadOnlySpan z)               // 2
let population = Stats.PopulationComplexVariance(ReadOnlySpan z) // 1
let pseudo = Stats.PseudoVariance(ReadOnlySpan z)                // -2
let whole = Stats.PopulationPseudoVariance(ReadOnlySpan z)       // -1
```

| Statistic | Divisor | NumPy |
| --- | --- | --- |
| `ComplexVariance` | `n - 1` | `np.var(z, ddof=1)` |
| `PopulationComplexVariance` | `n` | `np.var(z, ddof=0)` |
| `PseudoVariance` | `n - 1` | `((z - z.mean()) ** 2).sum() / (len(z) - 1)` |
| `PopulationPseudoVariance` | `n` | `((z - z.mean()) ** 2).mean()` |

All four take arrays, spans and rank-one tensors of `System.Numerics.Complex`. For a series, pass
`series.AsReadOnlySpan()`. The sample statistics need two values and the population statistics need one. A NaN or an
infinity in the values or in a supplied mean gives NaN.

The generic `Variance` and `PopulationVariance` also add the squares of complex values, so they give the
pseudo-variance. Use `ComplexVariance` for results that you compare with NumPy's variance.

## Namespaces

| Namespace | Contents |
| --- | --- |
| `Axiotypic.Statistics` | Summaries such as `Mean`, `Quantile` and `PearsonCorrelation`, [hypothesis tests](#hypothesis-tests), [intervals and rates from counts](#proportion-intervals-and-count-mixtures), [pooled estimates](#pool-estimates-from-several-studies), [tests of an even spread](#tests-of-an-even-spread), [bootstrap, jackknife and permutation tests](#bootstrap-jackknife-and-permutation-tests), [linear regression](#simple-linear-regression), the [shape of a sample](#shape-of-a-sample), [density curves](#density-curves), the [density of several variables](#density-of-several-variables), and measures for [columns](#every-pair-of-columns) and [tables of counts](#tables-of-counts) |
| `Axiotypic.Statistics.Distributions` | [Probability distributions](#distributions) |

## Tensor spans

A tensor span is a view of values that need not be next to each other, such as one column of a table. A series gives one
with [`AsReadOnlyTensorSpan()`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#tensor-spans).

```csharp
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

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
- `Quantiles` and `WriteCutPoints` write to a span or a rank-one tensor. `MedianInPlace` sorts a writable tensor only at
  its logical positions. NA addition permits an exact input view as the destination.
- `ChiSquaredTest.Independence` and `ContingencyTableStatistics` read a rank-two table. `LinearRegression.Fit` takes two
  rank-one samples or a single tensor with one row per pair and columns X and Y, as returned by `points.ToTensorSpan()`.
- `Fill` and distribution `Sample` write any rank in logical row-major order, with the last index changing
  fastest. Skipped storage consumes no draws. Writable destinations must have distinct elements.

## Summaries by group

How much do scores vary within each site? Trim the site names and keep the same groups for every calculation.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var site = Col.Named<string>("site");
var score = Col.Named<double>("score");
var visits = DataFrame.Create(
    Series.Create([" A ", " B ", "B", "A", "A"], "site"),
    Series.Create([5d, 8, 6, 7, 6], "score"));
var groups = visits.WithColumn(site.Trim()).GroupByColumns(site);
var report = groups.Summarize(score.Variance(), score.StandardDeviation(),
    score.Median(), score.Quantile(0.25).As("lower_quartile"));
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

let site = Col.Named<string>("site")
let score = Col.Named<float>("score")
let visits =
    DataFrame.Create(
        Series.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        Series.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
    )
let groups = visits.WithColumn(site.Trim()).GroupByColumns(site)
let report =
    groups.Summarize(
        score.Variance(), score.StandardDeviation(),
        score.Median(), score.Quantile(0.25).As("lower_quartile"))
```

| site | score_variance | score_standard_deviation | score_median | lower_quartile |
| --- | ---: | ---: | ---: | ---: |
| A | 1 | 1 | 6 | 5.5 |
| B | 2 | √2 | 7 | 6.5 |

The sample variance divides the sum of squared distances from the mean by one less than the number of scores.
The standard deviation is its square root. Both give NaN for fewer than two scores. At B the middle two scores
are 6 and 8. The median is halfway between them, and the lower quartile is a quarter of the way from 6 to 8.
To choose a different quantile rule, pass it after the probability, as in
`score.Quantile(0.25, QuantileMethod.InvertedCdf)`. Use `As` for distinct names when requesting several quantiles.

All four methods return `double` columns and reject category codes. By default, one missing score makes the
group's result NaN. Use `score.Variance(Missing.Omit)` or `score.Quantile(0.25, missing: Missing.Omit)` in C#
and `score.Quantile(0.25, missing = Missing.Omit)` in F# to use recorded scores. A group with no recorded scores
keeps its row and gets NaN. The [DataFrames guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#summarize-a-column-by-group)
shows how to add a calculation of your own.

## Mode and variance

The mode is the most frequent value. In `[1, 2, 2, 1]`, both values occur twice, but 2 reaches its second occurrence
first, so `Mode` returns 2. It requires at least one value. A missing value makes the mode missing too. For example,
the mode of 1, 2, 2 and NaN is NaN. Missing values are those reported by `IsNaN`, including floating NaN and the NA of
`NaInt<T>` and `NaFloat<T>`. `Mode` needs `INumberBase<T>`, which `NaValue<T>` lacks. Other values are compared with
`EqualityComparer<T>.Default`. The method converts the result after it chooses the mode. It reads the input at most once,
stops at the first missing value and uses memory proportional to the number of distinct values. Above 1,000 distinct
values the map uses random keys to guard against many values with the same hash code. `BigInteger` and custom number
types keep their own hash codes.

Variance measures spread by squaring each value's distance from the mean. To describe all `n` values as a population,
divide the sum of these squares by `n`. To estimate the variance of a larger population from an independent random
sample, divide by `n - 1`. The sample mean uses one degree of freedom because the deviations must sum to zero.
The standard deviation is the square root of the variance, so it has the same units as the measurements.

Sample variance requires at least two values and population variance at least one. Both use a supplied mean as the
center, reuse available spans and materialize other input sequences once. Mean and variance use checked arithmetic,
so choose an integer type wide enough for intermediate sums, differences and squares. IEEE NaN and infinity follow the
arithmetic of the selected result type.

A mean, variance or standard deviation with a `double`, `float`, `Half`, `BFloat16` or `Decimal32` result is computed in
`double`. So is a mean or variance with the NA form of one. If every value is finite in `double`, so is the arithmetic
mean, even when the sum overflows. A mean with a `Decimal32` result adds decimals, and integers of up to 64 bits, in
`Decimal128` if a `double` would round them. For `double` values, with or without NA, the mean adds value i to running
sum i mod 8. The eight sums combine in a fixed order. The values after the last whole block of eight are added from
left to right in a sum of their own, which is added last. Variance and standard deviation normally add the squared
deviations in the same order. They can rescale to avoid overflow or loss of precision. Results have the same bits on
every processor for a span, series, tensor or sequence of the same values. Fewer than eight values, and other element
types, add from left to right. Variance and standard deviation preserve differences between neighboring large integers,
even with a supplied mean. The variance can still overflow or round to zero. For `decimal`, `Decimal64` and `Decimal128`,
both correct for rounding of the mean. Geometric and harmonic means with a `Half`, `BFloat16`, `float` or `Decimal32`
result also accumulate in `double`.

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

`Quantile` takes one probability from 0 to 1. For example, 0.25 asks for the 25th percentile. The default method,
`Linear`, places this percentile a quarter of the way from the first position to the last. In `[10, 20, 30, 40]`
that is three quarters of the way from 10 to 20, giving 17.5.

`Quantiles` takes several probabilities or uses equally spaced probabilities. Ties can give repeated cut points, so
the resulting groups can differ in size. To put each row in its group, use
[`QuantileBins`](#groups-of-about-equal-size). `QuantileMethod` names the nine methods of Hyndman and Fan as NumPy does.
NumPy and R also default to linear interpolation at the same positions.

Positions outside the sample take its smallest or largest value. They are not extrapolated. A singleton
repeats its value at each cut point. A missing value makes every quantile NaN. Name the result type for an
integer or NA input, as in `series.Quantile<NaInt<int>, double>(0.9)`.

`Stats.Quantiles` writes results in the order of the probabilities. The destination may overlap
the sample or the probabilities. A shifted overlap with the probabilities needs a temporary copy.

When a quantile falls between a negative and a positive integer or decimal, rounding the two values to `double`
first can erase the result. When computing in `double`, `Quantile`, `Quantiles` and `Describe` keep the original
pair if conversion could lose digits. `Median` does the same for a midpoint. For example,
`Stats.Median<long, double>([long.MinValue, long.MaxValue])` gives −0.5. Converting the two values first would give zero.

### Ask for your own probabilities or for equal cuts

On arrays, spans and tensors, name both arguments of `Quantiles` to ask for your own probabilities. Call `WriteCutPoints`
for equally spaced cuts. The length of its destination sets how many.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

double[] x = [0, 10, 20, 30];
double[] p = [0.1, 0.9];
var q = new double[2];

x.Quantiles(probabilities: p, destination: q);    // q is about [3, 27]
var same = new Series<double>(x).Quantiles(p);    // a new array, about [3, 27]
x.WriteCutPoints(q);                              // q is about [10, 20]

int[] doses = [3, 1, 2];
int median = doses.Median();                      // 2, and doses is unchanged
int sorted = Stats.MedianInPlace<int, int, Comparer<int>>(
    doses, Comparer<int>.Default);                // 2, and doses is now [1, 2, 3]
```

```fsharp
open System
open System.Collections.Generic
open Axiotypic.DataFrames
open Axiotypic.Statistics

let x = [| 0.0; 10.0; 20.0; 30.0 |]
let p = [| 0.1; 0.9 |]
let q = Array.zeroCreate<float> 2

Stats.Quantiles<float>(ReadOnlySpan x, probabilities = ReadOnlySpan p, destination = Span q) // about 3 and 27
let same = (Series.Wrap x).Quantiles<float>(ReadOnlySpan p)                                  // about 3 and 27
Stats.WriteCutPoints<float>(ReadOnlySpan x, Span q)                                          // about 10 and 20

let doses = [| 3; 1; 2 |]
let median = Stats.Median<int>(ReadOnlySpan doses)                                           // 2
let sorted = Stats.MedianInPlace<int, int, Comparer<int>>(Span doses, Comparer<int>.Default) // 2, and sorts doses
```

| Task | C# | NumPy | R |
| --- | --- | --- | --- |
| Your own probabilities | `x.Quantiles(probabilities: p, destination: q)` | `np.quantile(x, p)` | `quantile(x, p)` |
| Two equally spaced cuts | `x.WriteCutPoints(q)`, where `q` has length 2 | `np.quantile(x, [1/3, 2/3])` | `quantile(x, c(1, 2) / 3)` |

**A single array after the sample is a destination.** In NumPy and R the second argument holds probabilities. On an
array, span or tensor, `x.Quantiles(p)` writes equally spaced cuts over `p`. On a series it reads `p`.

The comparer of `MedianInPlace` sets the order of the sort. If a value is missing, the values keep their order, and the
median is missing if the result type supports it. Otherwise the call throws `OverflowException`.

The older `Median` overloads that take a comparer sort your values in the same way. `Median` without a comparer works on
a copy and leaves them as they are.

On an array, a span or a tensor view of neighboring elements, `MedianInPlace` avoids that copy. A call that fails can
leave these values sorted, for example if the median does not fit the result type. For a tensor view that skips
elements, it sorts a temporary copy and writes it back only if the call succeeds.

### Groups of about equal size

`QuantileBins` takes a number of groups and returns the
[bins](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#put-numbers-in-bins)
that split a column into them. The edges are the quantiles of the values that are present.

```csharp
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var score = Col.Named<double>("score");
ReadOnlyDataFrame training = [ReadOnlySeries.Create([31.0, 40, 44, 52, 47, 60], "score")];

var thirds = training.Column(score).QuantileBins(3).WithNames("low", "middle", "high");
var grouped = training.WithColumn(score.Bin(Col.Named<NaValue<string>>("group"), thirds));
// thirds.Edges = 42.666666666666664, 48.666666666666664
// group = low, low, middle, high, middle, high
```

```fsharp
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Statistics

let score = Col.Named<float>("score")
let training = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 31.; 40.; 44.; 52.; 47.; 60. |], "score"))

let thirds = training.Column(score).QuantileBins(3).WithNames("low", "middle", "high")
let grouped = training.WithColumn(score.Bin(Col.Named<NaValue<string>>("group"), thirds))
```

Use `thirds` on new scores to put them in the training groups. The ends are open, so a new score below 31 is low and one
above 60 is high.

Equal values always share a group. If many are equal, quantiles repeat and there are fewer groups than you asked for.
`QuantileBins` then throws `ArgumentException`. Pass `allowFewer: true` to accept them and read how many there are from
`Count`. By default a value equal to an edge goes in the group below it. `ClosedSide.Left` puts it in the group above.

A method such as `InvertedCdf` picks one of the values as the edge. Closed on the left, the lowest group can then be
empty, even if all values differ.

An edge is a `double`. If a quantile rounds across a value, the edge moves to the nearest `double` that keeps the value
in its group. Two large whole numbers can be too close for any `double` to separate them, and that is an error.

## Skewness, kurtosis and Describe

Skewness measures asymmetry. A few unusually long waits can give waiting times a long right tail and positive
skewness. Kurtosis gives distant values extra weight by raising each deviation, measured in standard deviations, to
the fourth power. Both measures are sensitive to outliers.

The sample forms `Skewness` and `Kurtosis` require at least three and four values, respectively.
`PopulationSkewness` and `PopulationKurtosis` are the uncorrected forms, which SciPy returns by default.
Both kurtosis methods subtract three to give excess kurtosis, which is zero for a normal population.
If all values are equal, skewness and kurtosis are undefined and return NaN.

`Describe` returns the count, mean, sample standard deviation, extrema, quartiles, skewness and kurtosis. A statistic
that needs more values than the sample has is NaN. A missing value makes every statistic except the count NaN.
`Console.WriteLine` shows the result as a table with a line for each statistic.

## Shape of a sample

These statistics are for figures and summaries. They are in `Axiotypic.Statistics`, and each accepts a span,
a rank-one tensor or a series.

| Call | Result |
| --- | --- |
| `EmpiricalDistribution.Create(sample)` | The share of the values at or below each point |
| `SampleShape.QuantileDots(sample, count)` | Positions of dots that each stand for an equal share of the values |
| `SampleShape.BinEdges(sample)` | Edges for the bins of a histogram |
| `SampleShape.MedianAbsoluteDeviation(sample)` | The median distance of the values from their median |
| `SampleShape.InterquartileRange(sample)` | The distance between the quantiles at 0.25 and 0.75 |

```csharp
using Axiotypic.Statistics;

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
open Axiotypic.Statistics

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

Both measures of spread use differences from a value near the median for large integers and decimals. For example,
the sample `[0, n - 3, n - 2, n - 1, n]` with `n = long.MaxValue` has a median absolute deviation of 1 and an
interquartile range of 2. Converting the sample to `double` first makes the last four values equal.

## Density curves

`KernelDensity.Estimate` turns a sample into a smooth curve that shows its shape. It replaces each value by a normal
curve centered on it, and averages them. The area under the result is 1 to within 0.0001.

```csharp
using Axiotypic.Statistics;

double[] deviations = [0.2, 0.4, 0.5, 0.9, 1.1, 1.6, 2.5];
var curve = KernelDensity.Estimate(deviations, new KernelDensityOptions { Lower = 0 });
ReadOnlyMemory<double> x = curve.Points;   // 512 points from 0 to about 4.14
ReadOnlyMemory<double> y = curve.Heights;
var bandwidth = curve.Bandwidth;           // 0.4096
var mode = curve.Mode;                     // 0.1975, the position of the highest peak
```

```fsharp
open System
open Axiotypic.Statistics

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
- **Fractional weights.** Give each sorted value a stretch as long as its weight, starting at zero. For total weight
  `n`, the lower and upper quartiles average one unit of weight starting at `(n - 1) / 4` and `3(n - 1) / 4`.
- **Cases without a curve.** A missing or infinite value gives a curve with no points, whose bandwidth and mode are NaN.
  So do one value or equal values, unless you set `Bandwidth`. A value outside the limits throws.
- **Points.** They are evenly spaced, unless a few extreme values make 512 points too few. The curve then leaves out the
  long stretches without values, where its height is zero. Join the points with straight lines, and do not assume equal
  steps.

### Density of several variables

`MultivariateKernelDensity.Fit` estimates the joint density of several variables from a table with one observation in
each row and one variable in each column. A joint density shows which combinations of values are common. A separate curve
for each variable cannot show, for example, that taller people tend to be heavier. The method centers a multivariate
normal density, called a kernel, on each row and averages them. Fit once, and then ask for the density at any number of
points.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics;

// Each row is one person: height in centimeters and mass in kilograms.
double[] people = [158, 52, 163, 61, 168, 59, 171, 70, 176, 72, 183, 81];
var density = MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(people, [6, 2]));
var factor = density.BandwidthFactor;            // 0.742, from Scott's rule
var typical = density.Density([170, 66]);        // 0.00314 per centimeter and kilogram
var logarithm = density.LogDensity([170, 66]);   // -5.765

// One result for each row of a table of points.
double[] points = [170, 66, 175, 66];
var results = new double[2];
density.Density(new ReadOnlyTensorSpan<double>(points, [2, 2]), results); // 0.00314 and 0.00115

// Half the scale that Scott's rule gives.
var narrow = MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(people, [6, 2]), factor / 2);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics

let densityAt (height: float) (mass: float) =
    let people = [| 158.0; 52.0; 163.0; 61.0; 168.0; 59.0; 171.0; 70.0; 176.0; 72.0; 183.0; 81.0 |]
    let table = ReadOnlyTensorSpan<float>(people, ReadOnlySpan [| 6n; 2n |])
    let density = MultivariateKernelDensity.Fit(&table)
    density.Density(ReadOnlySpan [| height; mass |])

let typical = densityAt 170.0 66.0 // 0.00314
```

- **Scale.** Every kernel has the covariance matrix of the sample times the square of the bandwidth factor. Along each
  variable, the standard deviation of a kernel is therefore the factor times that of the sample. A small factor gives a
  separate peak at each row. A large one joins the peaks and hides detail.
- **Scott's rule.** Without a factor, `Fit` uses `n^(-1 / (d + 4))` for `n` rows and `d` columns, from
  [Scott (2015)](https://doi.org/10.1002/9781118575574). It suits a sample with one peak that is close to normal.
- **Separate groups.** Scott's rule is too wide for them, because the distances between groups add to the covariance. For
  1,000 rows from two normal populations whose means are 8 standard deviations apart in one of two variables, it drew the
  peaks 42% too low on average over 400 samples. Half the factor drew them 17% too low. A smaller factor also follows
  the chance differences between samples more closely.
- **Number of variables.** Each further variable needs many more rows for the same accuracy. For 1,000 rows from a normal
  population, Scott's rule drew the peak 3% too low on average with one variable, 10% with two, 38% with five and 79%
  with ten.
- **Points far from the data.** The density can be too small for a `double`, and is then zero. `LogDensity` still gives
  its logarithm.
- **Samples without a density.** `Fit` throws if there are no more rows than columns, or if a value is missing or
  infinite. It also throws if a column has the same value in every row or is a weighted sum of other columns plus a
  constant, such as one length in two units. Leave out such a column.
- **SciPy.** `scipy.stats.gaussian_kde` gives the same density for the same factor. It takes one variable in each row, so
  give it the transpose of the table and of the points.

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
using Axiotypic.Statistics;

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
open Axiotypic.DataFrames
open Axiotypic.Statistics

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

All need at least two pairs. Bias-corrected distance correlation needs four. A missing value on either side gives
NaN. An infinite measurement also gives NaN, except for Spearman and Kendall, which use only the order.

A constant measurement gives NaN, except for concordance correlation. That gives 0 unless every value on both sides
is the same, when it gives NaN. Bias-corrected distance correlation also gives NaN if all but the smallest and the
largest are the same, as in `hours`. The groups of a correlation ratio are labels, even if written as numbers. A single
group with varying measurements gives 0. To correlate two element types, name them and the result, as in
`ages.PearsonCorrelation<int, double, double>(scores)`.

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

**P-values.** For Pearson correlation, use `PermutationTest.PearsonPairings`. Both samples must have the same type,
either `double`, `int`, `long` or `decimal`. The test compares sums of products exactly, even when different
correlations round to the same number. For other measures that take two sequences of numbers, pass a callback to
`PermutationTest.Pairings`. The default counts results that are extreme in either direction, which suits Pearson,
Spearman, Kendall and concordance correlations. For distance correlations and the correlation ratio, only a large
result shows a connection, so pass `AlternativeHypothesis.Greater`.

If values repeat, rounding error can hide ties near zero, and the p-value is then too small. To prevent that, square a
distance correlation or a correlation ratio and round the square to 13 decimal places. For the concordance and
bias-corrected correlations, round the result itself. Spearman and Kendall need neither. Results count as tied if
they round to the same number. Rounding too coarsely can make the p-value too large, especially with outliers.
If the means are far apart, all permutations can give concordance correlations that round to zero. Use Pearson
correlation instead. It has the same unrounded permutation p-value because only the covariance changes.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Numerics.RandomNumbers;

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
using Axiotypic.Statistics;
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
open Axiotypic.DataFrames
open Axiotypic.Statistics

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
using Axiotypic.Statistics;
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
open Axiotypic.DataFrames
open Axiotypic.Statistics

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
using Axiotypic.Statistics;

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
open Axiotypic.Statistics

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

**Tetrachoric and polychoric correlation.** Both assume that the ordered categories come from two measurements with a
joint normal distribution. The row and column totals set the limits between categories. The estimate maximizes the
likelihood of the observed counts for those limits, following [Olsson (1979)](https://doi.org/10.1007/BF02296207).
Estimating the limits and correlation together can give a different result.

At least two rows and two columns must have positive totals. Otherwise the result is NaN. If no pair of observations
rises in row order and falls in column order, the estimate is 1. Tetrachoric correlation is the two-by-two case.
One zero cell then gives 1 or −1. Some programs add a half to a zero first.

### Compare counts in two groups

In two independent samples, 309 of 500 people and 319 of 600 people answered yes. Put each sample in a row with
yes first. `TwoWayTable.Analyze` copies the counts in row order. The first sample has about 8.63 percentage points
more yes answers. Its odds of yes are about 1.43 times those in the second sample.

```csharp
using Axiotypic.Statistics;

var survey = TwoWayTable.Analyze([309, 191, 319, 281], 2, 2);
var score = survey.CompareProportions(pooled: true);
var odds = survey.LocalOdds(0, 0, 1, 1);
var pearson = survey.Independence(continuityCorrection: false);
var likelihood = survey.PowerDivergence(0);
var cell = survey.Cell(0, 0);
```

```fsharp
open System
open Axiotypic.Statistics

let survey = TwoWayTable.Analyze(ReadOnlySpan [| 309; 191; 319; 281 |], 2, 2)
let score = survey.CompareProportions(pooled = true)
let odds = survey.LocalOdds(0, 0, 1, 1)
let pearson = survey.Independence(continuityCorrection = false)
let likelihood = survey.PowerDivergence(0.)
let struct (observed, expected, residual, adjusted) = survey.Cell(0, 0)
```

The pooled score test uses the common proportion under equality. Its squared z statistic agrees with Pearson's
uncorrected statistic (8.298). Request Yates's correction for 7.949 instead. The unpooled Wald test estimates each
variance separately. Both tests report two-sided normal probabilities and the same unpooled interval for the
difference. `LogInterval` gives limits on the natural log scale. Exponentiate both for an odds ratio interval.
With a zero cell the odds ratio can be zero, infinite or undefined. The log interval then has two NaN limits.

`Cell` reports the independence estimate and signed Pearson and adjusted residuals. For larger tables, choose
adjacent rows and columns in `LocalOdds` or keep a reference row and column fixed. The likelihood ratio statistic
(8.322 here) equals twice the total times the mutual information in nats. `Partition()` compares each new row with
the preceding rows combined and each new column with the preceding columns combined. Reordering categories
changes these comparisons. The components add to the full likelihood ratio.

### Paired observations and strata

When the same people answer twice, use the same category order on both axes. Of 205 people, 28 changed from yes
to no and 20 from no to yes. McNemar's test uses these 48 pairs. For independent groups observed in several
strata, keep the strata separate. In the example below the common odds ratio is 1.5 even though pooling the counts
reverses the direction of association.

```csharp
using Axiotypic.Statistics;

var pairs = TwoWayTable.Analyze([60, 28, 20, 97], 2, 2);
var change = PairedTable.McNemar(pairs, continuityCorrection: false);
var first = TwoWayTable.Analyze([3, 1, 10, 5], 2, 2);
var second = TwoWayTable.Analyze([2, 4, 1, 3], 2, 2);
var common = StratifiedTable.MantelHaenszel([first, second], continuityCorrection: false);
```

```fsharp
open System
open Axiotypic.Statistics

let pairs = TwoWayTable.Analyze(ReadOnlySpan [| 60; 28; 20; 97 |], 2, 2)
let change = PairedTable.McNemar(pairs, continuityCorrection = false)
let first = TwoWayTable.Analyze(ReadOnlySpan [| 3; 1; 10; 5 |], 2, 2)
let second = TwoWayTable.Analyze(ReadOnlySpan [| 2; 4; 1; 3 |], 2, 2)
let strata = [| first; second |]
let struct (ratio, difference, variance, test) =
    StratifiedTable.MantelHaenszel(ReadOnlySpan strata, continuityCorrection = false)
```

For more than two paired categories, `Symmetry` compares each direction of change with its reverse.
`MarginalHomogeneity` tests whether the overall category proportions changed. For rectangular strata,
`GeneralAssociation` conditions on both margins in each stratum and uses up to 1,024 contrasts. Both covariance
tests return NaN if the matrix fails Cholesky factorization or its estimated reciprocal condition number is at
most the number of contrasts times 2⁻⁵².

The chi-squared tests use the upper tail. They are large-sample approximations. Sparse counts, few discordances
or little variation within strata can make them unreliable. For a small table with two rows and two columns, use an
exact test.

### Exact tests for small tables

`FisherExact.Test` compares two independent groups. `McNemar.Exact` compares two answers from the same people. Both add
up exact probabilities and need no minimum count. You must say which counts are as extreme as the observed one:

| `ExactTail` | Counts in the p-value |
| --- | --- |
| `Lower` | The observed count and every smaller one |
| `Upper` | The observed count and every larger one |
| `Doubled` | Twice the smaller of the two above, up to 1 |
| `ProbabilityOrder` | Every count that is no more likely than the observed one |

Every choice includes the observed count. `ProbabilityOrder` also includes any other count with exactly the same
probability. Suppose 3 of 5 people in one group recover, and 7 of 8 in the other:

```csharp
using Axiotypic.Statistics;

var recovery = TwoWayTable.Analyze([3, 2, 7, 1], 2, 2);
var test = FisherExact.Test(recovery, ExactTail.ProbabilityOrder);
var p = test.PValue;                                              // 0.510
var observed = test.ObservedProbability;                          // 0.280
var (fewest, most) = test.Support;                                // 2 and 5
var fewer = FisherExact.Test(recovery, ExactTail.Lower).PValue;   // 0.315
var twice = FisherExact.Test(recovery, ExactTail.Doubled).PValue; // 0.629

var answers = TwoWayTable.Analyze([60, 28, 20, 97], 2, 2);
var change = McNemar.Exact(answers, ExactTail.Doubled).PValue;    // 0.312
```

```fsharp
open System
open Axiotypic.Statistics

let recovery = TwoWayTable.Analyze(ReadOnlySpan [| 3; 2; 7; 1 |], 2, 2)
let test = FisherExact.Test(recovery, ExactTail.ProbabilityOrder)
let p = test.PValue                                              // 0.510
let observed = test.ObservedProbability                          // 0.280
let struct (fewest, most) = test.Support                         // 2 and 5
let fewer = FisherExact.Test(recovery, ExactTail.Lower).PValue   // 0.315
let twice = FisherExact.Test(recovery, ExactTail.Doubled).PValue // 0.629

let answers = TwoWayTable.Analyze(ReadOnlySpan [| 60; 28; 20; 97 |], 2, 2)
let change = McNemar.Exact(answers, ExactTail.Doubled).PValue    // 0.312
```

Fisher's test fixes the row and column totals and looks at the first cell. `Upper` looks for an odds ratio above 1. Here
ten people recovered in all, so the first cell can only be 2, 3, 4 or 5. The two-sided p-values differ because these four
counts do not have symmetric probabilities. Choose the tail before you see the results. SciPy's `fisher_exact` and R's
`fisher.test` use the probability order for a two-sided test. They also count a table that is more likely by a tiny
relative amount, to allow for rounding. `FisherExact` compares whole numbers where rounding could matter.

McNemar's exact test looks at the first row and second column, and uses only the pairs that differ. `Upper` looks for
more pairs there than in the opposite cell. If the change is equally likely in either direction, the count is binomial
with a probability of a half. That is symmetric, so the two-sided p-values always agree.

No p-value can be smaller than the probability of the least likely count. With few observations, that can be large, so
no result could count against the hypothesis. `Support` gives the possible counts. In Fisher's test, an empty row or
column leaves only one possible count. In McNemar's test, that happens only if no pair differs. The p-value is then 1.
Fisher's test takes at most `int.MaxValue` observations. McNemar's test takes at most `int.MaxValue` pairs that differ.

### Exact test of one proportion

`BinomialTest.Exact` tests whether a count of successes in independent trials agrees with a stated probability. It suits
small numbers, where a normal approximation can be poor. Suppose a supplier says that 1 part in 4 needs rework, and 3
of the first 4 parts do:

```csharp
using Axiotypic.Statistics;

var parts = BinomialTest.Exact(successes: 3, trials: 4, nullProbability: 0.25, ExactTail.ProbabilityOrder);
var proportion = parts.Proportion;                                    // 0.75
var either = parts.PValue;                                            // 13/256, about 0.051
var more = BinomialTest.Exact(3, 4, 0.25, ExactTail.Upper).PValue;    // Also 13/256
var twice = BinomialTest.Exact(3, 4, 0.25, ExactTail.Doubled).PValue; // 26/256, about 0.102
```

```fsharp
open Axiotypic.Statistics

let parts = BinomialTest.Exact(3, 4, 0.25, ExactTail.ProbabilityOrder)
let proportion = parts.Proportion                                    // 0.75
let either = parts.PValue                                            // 13/256, about 0.051
let more = BinomialTest.Exact(3, 4, 0.25, ExactTail.Upper).PValue    // Also 13/256
let twice = BinomialTest.Exact(3, 4, 0.25, ExactTail.Doubled).PValue // 26/256, about 0.102
```

If the supplier is right, zero to four such parts have probabilities of 81, 108, 54, 12 and 1 over 256. Only four parts
are less likely than three, so `ProbabilityOrder` adds nothing from the lower side here. Doubling adds as much again.
SciPy's `binomtest` uses the probability order for a two-sided test.

A `double` cannot hold most probabilities exactly. With two trials and a probability of 1/3, zero and one success are
equally likely, but the nearest `double` makes one success slightly less likely. So `BinomialTest` treats a count as
equally likely if its probability is at most 1 + 10⁻⁷ times the observed one, as SciPy does. `FisherExact` and
`McNemar.Exact` need no such allowance, because they can compare exactly.

If the stated probability is 0 or 1, only one count is possible, and its p-value is 1. Any other count has a two-sided
p-value of 0. For limits on the probability itself, see
[proportion intervals](#proportion-intervals-and-count-mixtures).

## Pairwise distances and hierarchical clustering

Use a rank-two `ReadOnlyTensorSpan<T>` with one observation per row and one feature per column.
The input can have padding or strided features. Distances and merge heights use double precision.

```csharp
using Axiotypic.Statistics;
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
open Axiotypic.Statistics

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
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using System.Numerics.Tensors;

int[] data = [1, 10, 2, 20, 3, 30, 4, 40, 5, 50, 6, 60];
var samples = new ReadOnlyTensorSpan<int>(data, [2, 3, 2]);
Span<double> means = stackalloc double[4];
TensorStatistics.Mean(samples, 1, means); // [2, 20, 5, 50]
```

## Bootstrap, jackknife and permutation tests

To estimate how a statistic varies across samples, the bootstrap draws new samples of the same size with replacement.
The jackknife leaves out each observation in turn. A permutation test asks a different question. If the labels were
interchangeable, how often would rearranging them produce a statistic as extreme as the one observed?

Supply a statistic that accepts read-only spans and returns a `double`. For randomized operations, pass a generator
or a seed and worker count. To replay a run, use the same overload, seed and stream.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Numerics.RandomNumbers;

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

If neighboring values tend to rise and fall together, drawing them one at a time can give intervals that are too narrow.
For monthly observations, you can draw blocks of consecutive months.

```csharp
double[] monthly = [3, 5, 4, 8, 9, 7, 2, 1, 4, 6, 8, 5];
DateTime[] dates = [.. Enumerable.Range(0, 12).Select(i => new DateTime(2024, 1, 1).AddMonths(i))];
var months = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
var inBlocks = Bootstrap.BlockConfidenceInterval<double>(monthly, Stats.Mean, months,
    blockLength: 3, iterations: 1_999, rng: new Philox(236));
```

```fsharp
let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)
let inBlocks =
    Bootstrap.BlockConfidenceInterval(
        ReadOnlySpan monthly, (fun values -> Stats.Mean<float> values), months, 3, 1_999, Philox 236UL)
```

A block that reaches the last value continues with the first, so every value is equally likely. You choose the length, and
`BlockLength` on the result repeats it. At least two blocks must fit, and BCa is refused. In a committed
[simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Tests/BlockBootstrapTests.cs)
with 120 values and a correlation of 0.8 between neighbors, single values held the true mean in 47% of cases and blocks
of ten in 81%. Blocks help, and the intervals are still too short.

```csharp
double[] before = [4, 9, 1, 5];
double[] after = [2, 2, 1, 3];
var change = PermutationTest.Paired(before, after,
    (x, y) => Stats.Mean(x) - Stats.Mean(y),
    iterations: 999, rng: new Philox(292)); // All 16 within-pair swaps.
var association = PermutationTest.PearsonPairings(before, after,
    iterations: 999, rng: new Philox(292)); // All 24 matches with before held fixed.
```

Use `PermutationTest.TwoSample` for independent groups. Each permutation test enumerates all assignments when they fit
the iteration budget and consumes no random words in that case. Otherwise it samples assignments with replacement and
includes the observation in each tail count. Check `IsExact`, `Permutations` and `PValue` on the result.

A `double` cannot hold every decimal or large whole number. `TwoSampleBy`, `PairedBy` and `PairingsBy` can count a
[score of another type](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Statistical-resampling.md#count-a-score-in-place-of-the-statistic),
such as `decimal` or `BigInteger`, and still show the usual estimate.

To use several processor cores, pass a seed and a number of workers in place of the generator. The result is the same
for any number of workers if the statistic is deterministic. Calls can run concurrently, so the statistic must
be safe to call from several threads. `BlockReplicates` and `BlockConfidenceInterval` take a seed in the same way.

```csharp
var median = Bootstrap.ConfidenceInterval(sample, x => x.Median(),
    iterations: 1_999, seed: 811, maxDegreeOfParallelism: -1); // -1 means no limit.
```

```fsharp
open System
open Axiotypic.Statistics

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

## Distributions

For a continuous distribution, the curve's height is a density. The area under the curve over an interval gives the
probability of a draw in that interval. For a discrete [count](#counts), a single value can have positive probability.

`NormalDistribution`, `StudentTDistribution`, `ChiSquaredDistribution` and `FDistribution` serve tests and confidence
intervals. `NoncentralStudentTDistribution` and `NoncentralFDistribution` describe a t and an F statistic when there is
an effect, so they give the [power](#power-and-sample-size) of a test. `StudentizedRangeDistribution` describes the
[largest difference between several means](#largest-difference-between-means). [More distributions](#uncertain-amounts)
describe amounts, shares and spreads that are not known. All of them calculate in `double`. Degrees of freedom can be
fractions, from 0.01 to 1e15, or from 1 for the studentized range.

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
using Axiotypic.Statistics.Distributions;

var t = new StudentTDistribution(degreesOfFreedom: 24);
double statistic = 2.5;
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

### Largest difference between means

The more groups you compare, the larger the largest difference between two of their means tends to be, even if nothing
sets the groups apart. `StudentizedRangeDistribution` allows for this. Its value is the largest mean less the smallest,
divided by the standard error of one mean. It needs independent normal observations with the same variance, and groups of
the same size.

Suppose that three groups of five leave 12 degrees of freedom for the pooled variance:

```csharp
using Axiotypic.Statistics.Distributions;

var range = new StudentizedRangeDistribution(groups: 3, degreesOfFreedom: 12);
double limit = range.UpperQuantile(0.05);    // 3.773 standard errors of one mean
double chance = range.UpperProbability(4.5); // 0.0200
```

```fsharp
open Axiotypic.Statistics.Distributions

let range = StudentizedRangeDistribution(groups = 3, degreesOfFreedom = 12.)
let limit = range.UpperQuantile 0.05     // 3.773 standard errors of one mean
let chance = range.UpperProbability 4.5  // 0.0200
```

If the groups do not differ, the largest difference is more than 3.773 standard errors with a chance of 5%. With two
groups the value is √2 times the size of a t statistic. SciPy calls the distribution `studentized_range`, and its first
argument `k` is the number of groups. SciPy's `sf` subtracts from one, so it loses the digits of a tail below about 1e-8.

With more than two groups, each probability is a double integral. It takes about a millisecond, or up to about 15 with
fewer than four degrees of freedom. A quantile or a random draw needs several of them.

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
| `WeibullDistribution` | A lifetime when the failure rate can rise or fall with age | `shape` and `scale`, both positive and finite |
| `BetaDistribution` | A share or a probability, between 0 and 1 | `alpha` and `beta`. The mean is `alpha` over their sum |
| `HalfNormalDistribution` | A spread or another size that is zero or more | `scale`. The size is below about twice the scale in 95% of cases |
| `HalfStudentTDistribution` | The same, if large sizes are more likely. With one degree of freedom it is the half-Cauchy distribution | `degreesOfFreedom` and `scale` |

The shapes of the gamma and beta distributions can be from 0.005 to 5e14. SciPy takes a scale for the gamma and
exponential distributions, which is one over the rate. The scale of a t distribution is not its standard deviation.

At a limit the density can be infinite. For a gamma distribution the density at 0 is infinite for a shape below 1, the
rate for a shape of 1, and otherwise 0. For a beta distribution it is the same with `alpha`, and is `beta` for an `alpha`
of 1. At 1 the two shapes swap.

```csharp
using Axiotypic.Statistics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

var cost = new TriangularDistribution(low: 80, mode: 100, high: 150);
var expected = cost.Mean;                    // 110, which is above the most likely cost.
var overBudget = cost.UpperProbability(120); // 0.257
var ninetieth = cost.Quantile(0.9);          // 131.3
double[] costs = cost.Sample(10_000, new Philox(seed: 42));
```

```fsharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Numerics.RandomNumbers

let cost = TriangularDistribution(low = 80., mode = 100., high = 150.)
let expected = cost.Mean                    // 110, which is above the most likely cost.
let overBudget = cost.UpperProbability 120. // 0.257
let ninetieth = cost.Quantile 0.9           // 131.3
let costs = cost.Sample(10_000, Philox(seed = 42))
```

For a Weibull lifetime with shape k and scale s, the probability of surviving past time x is `exp(-(x/s)^k)` for x ≥ 0.
The failure rate falls with age for k below 1 and rises for k above 1. At k = 1 the lifetime is exponential with rate
1/s. The density at zero is infinite, 1/s or zero for k below, equal to or above 1, respectively. In SciPy use
[`stats.weibull_min(c=k, loc=0, scale=s)`](https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.weibull_min.html).

For example, suppose a part wears out faster as it ages. With a shape of 2 and a scale of 10 years, about 78% of the
parts last more than five years.

```csharp
var lifetime = new WeibullDistribution(shape: 2, scale: 10);
var pastFiveYears = lifetime.UpperProbability(5); // 0.779
var medianYears = lifetime.Quantile(0.5);        // 8.33
```

```fsharp
let lifetime = WeibullDistribution(shape = 2., scale = 10.)
let pastFiveYears = lifetime.UpperProbability 5. // 0.779
let medianYears = lifetime.Quantile 0.5          // 8.33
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

The distributions in `Axiotypic.Statistics.Bayesian` can use different sampling methods, so the same seed can give
different values there.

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
up. For the distributions in the table, the largest found in a mean, variance or standard deviation is 2e-15, apart from
the noncentral t distribution and the studentized range. The errors are measured against exact values and are not
guarantees. `ProbabilityBetween` can lose more digits when its ends are close together.

| Distribution | Probabilities from 1e-8 | Down to 1e-300 |
| --- | ---: | ---: |
| Standard normal, exponential, log-normal, triangular | 1e-15 | 1e-15 |
| Normal with another mean or standard deviation, half-normal, t, half-t | 2e-14 | 5e-13 |
| Chi-squared, gamma, beta | 3e-14 | 2e-12 |
| F | 6e-14 | 4e-12 |
| Noncentral t, with a noncentrality up to 30 | 6e-14 | 8e-13 |
| Noncentral F, with a noncentrality up to 1,000 | 2e-14 | 6e-13 |
| Studentized range, with more than two groups | 8e-15 | 7e-14 |

- **Range.** The checks cover scales and rates from 1e-10 to 1e10, and every shape and number of degrees of freedom that
  the distributions take. At a large shape even a small relative change in the rate or scale, such as its rounding, can
  cause a much larger relative change in a tail.
- **Small shapes.** With less than one degree of freedom, or a shape below a half, the error for probabilities from 1e-8
  can reach 3e-13 for F, 2e-13 for chi-squared and gamma, and 5e-14 for beta and half-t.
- **Noncentral t.** The checks cover probabilities down to 1e-276. A larger noncentrality loses digits, because each
  term subtracts it from a rounded number close to it. For probabilities from 1e-8, the errors reach 3e-12 with a
  noncentrality of 1,000 and 2e-10 with one of 100,000. The variance has errors up to 5e-14, because two terms nearly
  cancel.
- **Noncentral F.** The checks cover probabilities down to 1e-287. For probabilities from 1e-8, the errors reach 2e-13
  with a noncentrality of 100,000 to a million.
- **Studentized range.** The checks cover probabilities down to 1e-224 and up to a million groups. The error in a mean
  is below 1e-14. In a variance it reaches 3e-14 with up to 1,000 groups and 3e-13 with a million.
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

`HypergeometricDistribution` describes the number of successes when you draw from a finite population and put nothing
back. Each draw changes what is left, so the draws are not independent. It takes the number of items, the number of them
that are successes and the number drawn. `Support` gives the smallest and the largest possible count.

`NegativeBinomialDistribution` describes a count that varies more than a Poisson count with the same mean. It takes the
mean μ, from 0 to `int.MaxValue`, and the precision r, which is any positive finite number. The variance is μ + μ² / r,
so a smaller precision gives more variation. As the precision grows, the distribution approaches the Poisson
distribution. With a mean of zero the count is always zero.

If r is an integer, a negative binomial count is also the number of failures before success number r, in independent
trials that each succeed with probability r / (r + μ). With r = 1 this is a geometric distribution that starts at 0. For
the same distribution in SciPy, use `nbinom` with `n` = r, `p` = r / (r + μ) and `loc` = 0.

| Method | SciPy name | Result |
| --- | --- | --- |
| `Probability(k)` | `pmf` | The probability of exactly `k` |
| `LogProbability(k)` | `logpmf` | The natural logarithm of that probability |
| `CumulativeProbability(k)` | `cdf` | The probability of `k` or less |
| `UpperProbability(k)` | `sf` | The probability of more than `k` |
| `Quantile(p)` | `ppf` | The smallest count whose `CumulativeProbability` is at least `p` |
| `UpperQuantile(p)` | `isf` | The smallest count whose `UpperProbability` is at most `p` |

```csharp
using Axiotypic.Statistics.Distributions;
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

var hearts = new HypergeometricDistribution(population: 52, successes: 13, draws: 5); // Hearts in a hand of five.
var allFive = hearts.Probability(5);                                                  // 0.000495
var threeOrMore = hearts.UpperProbability(2);                                         // 0.093

var visits = new NegativeBinomialDistribution(mean: 6, precision: 3); // Visits in a year, which differ between people.
var variance = visits.Variance;                                       // 18, and 6 for a Poisson count.
var none = visits.Probability(0);                                     // 1/27, about 0.037
var moreThanTenVisits = visits.UpperProbability(10);                  // 0.139
var most = visits.UpperQuantile(0.01);                                // 19, so at most 1% of people make more than 19.
```

```fsharp
open Axiotypic.Statistics.Distributions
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

let hearts = HypergeometricDistribution(population = 52, successes = 13, draws = 5) // Hearts in a hand of five.
let allFive = hearts.Probability 5                                                  // 0.000495
let threeOrMore = hearts.UpperProbability 2                                         // 0.093

let visits = NegativeBinomialDistribution(mean = 6., precision = 3.) // Visits in a year, which differ between people.
let variance = visits.Variance                                       // 18, and 6 for a Poisson count.
let none = visits.Probability 0                                      // 1/27, about 0.037
let moreThanTenVisits = visits.UpperProbability 10                   // 0.139
let most = visits.UpperQuantile 0.01                                 // 19, so at most 1% of people make more than 19.
```

For positive `k`, use `UpperProbability(k)` for more than `k` and `UpperProbability(k - 1)` for at least `k`.

To compare how well distributions fit some counts, add up `LogProbability` for each, as with
[log densities](#log-densities). It stays finite where the probability is too small for a `double`. It is minus infinity
for a count that is not possible, such as one below zero.

By convention, `Quantile(0)` and `UpperQuantile(1)` are 0. The smallest possible hypergeometric count can be larger, and
`Support.Lower` gives it. A Poisson or negative binomial count has no upper limit, so `Quantile(1)` and
`UpperQuantile(0)` throw `OverflowException`, unless the mean is zero. So does a quantile above `int.MaxValue`. A Poisson
count has one only if its mean is near that limit. A negative binomial count can have one with a much smaller mean, if
the precision is small. For a binomial count, `Quantile(1)` and `UpperQuantile(0)` are the number of trials, or 0 if no
trial can succeed. For a hypergeometric count, both are the largest possible count. A probability that is NaN or outside
0 to 1 throws `ArgumentOutOfRangeException`.

`Sample` draws the same Poisson and binomial counts as `NextPoisson` and `NextBinomial` from the same source. It does not
apply `Quantile` to a uniform draw. For a negative binomial count, it draws a mean from a gamma distribution and then a
Poisson count with that mean. It throws `OverflowException` if either is above `int.MaxValue`. The time that a
hypergeometric tail or draw takes grows with the standard deviation, which is at most about 11,600.

Compared with exact values, the largest relative error found is 2.5e-14 for probabilities from 1e-8, and 1.1e-12 for
those down to 1e-300. The largest error found in a logarithm is 2e-15 times one plus its size.

### Fit a sample

`Fit` finds the parameters that make the sample most likely, which is called maximum likelihood. The normal, exponential
and Poisson distributions have it. It assumes that the values are independent and come from one distribution of the family
that you name.

```csharp
using Axiotypic.Statistics.Distributions;

double[] waits = [1, 2, 3];                          // Minutes between calls.
var fit = ExponentialDistribution.Fit(waits);
if (fit.Succeeded)
{
    var rate = fit.Distribution.Rate;                // 0.5 a minute.
    var late = fit.Distribution.UpperProbability(5); // 0.082, so 8% of waits last more than 5 minutes.
    var logLikelihood = fit.LogLikelihood;           // -5.08
}

var normal = NormalDistribution.Fit(waits);          // Mean 2 and variance 2/3.
var calls = PoissonDistribution.Fit([1, 2, 3]);      // Mean 2.
```

```fsharp
open System
open Axiotypic.Statistics.Distributions

let waits = [| 1.; 2.; 3. |]                                    // Minutes between calls.
let fit = ExponentialDistribution.Fit waits
if fit.Succeeded then
    let rate = fit.Distribution.Rate                            // 0.5 a minute.
    let late = fit.Distribution.UpperProbability 5.             // 0.082, so 8% of waits last more than 5 minutes.
    printfn $"{rate} {late} {fit.LogLikelihood}"                // The log likelihood is -5.08.

let normal = NormalDistribution.Fit waits                       // Mean 2 and variance 2/3.
let calls = PoissonDistribution.Fit(ReadOnlySpan [| 1; 2; 3 |]) // Mean 2.
```

| Distribution | Estimates | Fixed | SciPy fit with the same convention |
| --- | --- | --- | --- |
| Normal | The mean, and the variance as the average squared distance from it | Nothing | `norm.fit(x)` |
| Exponential | The rate, which is one over the mean | The start, at zero | `expon.fit(x, floc=0)`, whose scale is one over the rate |
| Poisson | The mean | The start, at zero | `stats.fit(poisson, x, bounds)`, which keeps `loc` at zero unless you give it bounds |

- **The normal variance divides by n.** On average it is (n − 1)/n times the variance that the values came from.
  `Stats.Variance` divides by n − 1 to correct for that.
- **SciPy can also move the start.** `expon.fit(x)` without `floc=0` starts the distribution at the smallest value, so
  its scale and log likelihood differ.
- **Counts can be `int` or `double`.** A `double` count is never rounded.

`Status` says whether there is a distribution, and if not, why:

| `Status` | `Succeeded` | Meaning | Examples |
| --- | --- | --- | --- |
| `Success` | Yes | The maximum is inside the range of the parameters | |
| `Boundary` | Yes | The maximum is at the end of the range | Counts that are all zero give a Poisson mean of zero |
| `OutsideSupport` | No | The family cannot give one of the values | A negative wait, or a count of 2.5 |
| `NoMaximum` | No | The likelihood always rises as a parameter approaches a limit | Normal values that are all the same, or waits that are all zero |
| `OutOfRange` | No | A value or an estimate does not fit its type | A count above `int.MaxValue` |
| `NotConverged` | No | A search stopped before it found the maximum | None yet, because these three fits have a formula |

If `Succeeded` is false, `Distribution` and `LogLikelihood` throw `InvalidOperationException` with the reason. A family
that needs a search reports `NotConverged` in the same way and does not give the point where the search stopped. An empty
sample throws `EmptySequenceException`, and a value that is NaN or infinite throws `NumericsArgumentException`.

A fitted Poisson mean of zero says that an event can never happen. The sample shows only that events are rare.

`LogLikelihood` is the sum of the [log densities](#log-densities) or log probabilities of the values. A higher sum is a
closer fit to the same values, but it does not show that the family suits them. If one family includes the other, as the
gamma family includes the exponential, its best log likelihood is at least as high. A small gain may only reflect the
extra freedom to fit this sample. Do not compare a sum of log densities with one of log probabilities, or with one for
values in other units.

Small differences between large values keep their digits, so the spread of values near 1e15 is still right. Their mean is
rounded to a `double`, which there is a multiple of 0.125.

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
open Axiotypic.Statistics.Distributions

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
using Axiotypic.Statistics.Distributions;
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
open Axiotypic.Statistics.Distributions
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

In `Axiotypic.Statistics`, `ProportionInterval` takes a count of successes, a positive trial count and a
central confidence level between 0 and 1 (default 0.95). `ClopperPearson` uses binomial probabilities. The other three
methods use the normal approximation without a continuity correction.

| Method | At zero or all successes | With both outcomes observed |
| --- | --- | --- |
| `ClopperPearson` | One limit is exactly 0 or 1 | Inverts two one-sided binomial tests and stays within [0, 1] |
| `Wilson` | One limit is exactly 0 or 1 | Inverts the score test and stays within [0, 1] |
| `Wald` | Both limits equal the observed proportion | Can extend outside [0, 1] |
| `Logit` | Throws `ArgumentOutOfRangeException` because the log odds are undefined | Computes limits on the log odds and transforms them back |

```csharp
var (lower, upper) = ProportionInterval.Wilson(0, 10); // 0 to about 0.278
var exact = ProportionInterval.ClopperPearson(0, 10);  // 0 to about 0.308
var cases = RateInterval.Exact(3, exposure: 2);        // 0.31 to 4.4 per 1,000, from 3 cases in 2,000 births
var (mean, variance) = CountMoments.MixedPoisson(rateMean: 2, rateVariance: 2); // 2 and 4
var (index, test) = CountMoments.PoissonDispersion([10, 20, 30]); // 5, chi-squared 10 on 2 df
```

```fsharp
open System
open Axiotypic.Statistics

let struct (lower, upper) = ProportionInterval.Wilson(0, 10)
let struct (_, exactUpper) = ProportionInterval.ClopperPearson(0, 10)
let struct (fewest, most) = RateInterval.Exact(3, exposure = 2.)
let struct (mean, variance) = CountMoments.MixedPoisson(rateMean = 2., rateVariance = 2.)
let struct (index, test) = CountMoments.PoissonDispersion(ReadOnlySpan [| 10; 20; 30 |])
```

`ClopperPearson` and `RateInterval.Exact` are exact: whatever the true value is, they contain it at least as often as the
level says. The price is an interval that is often wider than necessary. We worked out how often each 95% interval
contains the true probability, for probabilities spread evenly from 0 to 1.

| Trials | `Wilson`, on average | `Wilson`, at worst | `ClopperPearson`, on average | `ClopperPearson`, at worst |
| ---: | ---: | ---: | ---: | ---: |
| 10 | 95.4% | 83% | 98.4% | 96.1% |
| 50 | 95.2% | 84% | 96.9% | 95.1% |

Use `Wilson` for most estimates. It is usually narrower, and on average it is right about as often as it says. Its worst
cases are probabilities near 0 or 1. Use `ClopperPearson` when it must never fall short, such as for an upper limit on a
rare harm.

Use `RateInterval` when there is no fixed number of trials, only a count of events and the time, people or births in which
they could happen. It assumes that the events are independent and that the rate is constant. Cases that come in clusters
vary more than that, and the interval is then too narrow.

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

### Standardized rates

In the United States, 17.4 women per 100,000 births died of causes linked to pregnancy in 2018, and 22.3 in 2022. The
risk rises with age, and mothers were older in 2022. How much of the increase does that explain?
`StandardizedRate.Direct` gives the rate that 2022 would have had with the ages of 2018. It averages the rates of the age
groups, weighted by the births in 2018.

```csharp
using Axiotypic.Statistics;

// Women under 25, from 25 to 39, and 40 or over
var rate = StandardizedRate.Direct(
    counts: [113, 578, 126],
    populations: [784_299, 2_738_802, 144_657],
    weights: [907_782, 2_756_974, 126_956]); // The births in 2018
double deaths = 1e5 * rate.Rate;                   // 21.7 per 100,000 births
var (lower, upper) = rate.GetConfidenceInterval(); // 20.2 to 23.3 per 100,000 births
```

```fsharp
open System
open Axiotypic.Statistics

let rate =
    StandardizedRate.Direct(
        counts = ReadOnlySpan [| 113; 578; 126 |],
        populations = ReadOnlySpan [| 784_299.; 2_738_802.; 144_657. |],
        weights = ReadOnlySpan [| 907_782.; 2_756_974.; 126_956. |]
    )
let deaths = 1e5 * rate.Rate
let struct (lower, upper) = rate.GetConfidenceInterval()
```

Age explains about 0.6 of the increase of 4.9. The counts come from the
[National Center for Health Statistics](https://www.cdc.gov/nchs/data/hestat/maternal-mortality/2022/maternal-mortality-rates-2022.htm).

- **Order.** The three lists describe the same groups in the same order. The method checks their lengths, but it cannot
  check the order.
- **Weights.** Use the same weights for every rate that you compare. A standardized rate is for comparison. It depends on
  the weights, so it does not say how many people died.
- **Interval.** This is the gamma interval of [Fay and Feuer (1997)](https://pubmed.ncbi.nlm.nih.gov/9131766/). With one
  group it is the exact interval from `RateInterval`. With more it is approximate, and usually wider than necessary.
- **Empty groups.** A group with a weight needs a population. Without one it has no rate, and the method throws
  `ArgumentOutOfRangeException`. Combine it with the group next to it. A group with no events is valid.

## Growth of a running total

`GrowthRate` estimates how fast a running total grows, such as the number of words that a child knows. Give it the gain
between each visit and the one before, and the time between them.

```csharp
using Axiotypic.Statistics;

double[] months = [0, 1, 2.5, 3, 5, 6, 7.5];
int[] words = [120, 124, 135, 137, 150, 158, 163];

int[] gains = [.. words.Zip(words.Skip(1), (earlier, later) => later - earlier)];
double[] times = [.. months.Zip(months.Skip(1), (earlier, later) => later - earlier)];

var growth = GrowthRate.Estimate(gains, times);
double rate = growth.Rate;                           // 5.7 new words a month
var (lower, upper) = growth.GetConfidenceInterval(); // 3.5 to 8.0
```

```fsharp
open System
open Axiotypic.Statistics

let months = [| 0.; 1.; 2.5; 3.; 5.; 6.; 7.5 |]
let words = [| 120; 124; 135; 137; 150; 158; 163 |]
let gains = words |> Array.pairwise |> Array.map (fun (earlier, later) -> later - earlier)
let times = months |> Array.pairwise |> Array.map (fun (earlier, later) -> later - earlier)

let growth = GrowthRate.Estimate(ReadOnlySpan gains, ReadOnlySpan times)
let struct (lower, upper) = growth.GetConfidenceInterval()
```

**The first total is a starting point and not a gain.** It holds every word that the child knew before the first visit.
The code above uses it only to work out the first gain. As a gain of its own, it would make the rate far too high.

The rate is the sum of the gains divided by the sum of the times. It is an average over the whole period, so it does not
show whether the growth speeds up or slows down.

### Why not fit a line through the totals

[`LinearRegression`](#simple-linear-regression) assumes that the points are independent, and totals are not. Each one
contains all the earlier ones. If a child learns more words than usual in one month, every later total is higher too. The
interval for the slope is then far too narrow, and more visits make it worse.

This table shows how often a 95% interval held the true rate in a simulation. Each cell has 20,000 people, who learn six
new words a month on average and have visits half a month to two months apart. The variance of an uneven gain is three
times its mean. The line goes through the total after each gain.

| Method | Gains | 6 gains | 12 gains | 24 gains |
| --- | --- | --- | --- | --- |
| Line through the totals | Steady | 63% | 39% | 27% |
| Line through the totals | Uneven | 61% | 39% | 26% |
| `GrowthRate` | Steady | 99% | 98% | 97% |
| `GrowthRate` | Uneven | 94% | 94% | 94% |

### What the interval allows for

The method assumes that the gains are independent, that the true rate stays the same, and that the variance of a gain is
a fixed multiple of its mean. It estimates that multiple from the gains and returns it as `Dispersion`. Poisson counts
have a multiple of 1. A few gains can look steadier than that by chance, so `Dispersion` is never less than 1.

A reported dispersion of 1 means that the observed spread was at or below that of Poisson counts. It does not show that
the gains are independent or that the rate is constant. Those are assumptions of the method.

**The interval is approximate, and it can miss the true rate too often when the gains add up to only a few.** This can
happen even when growth is steady. The next table shows how often a 95% interval holds the true rate for steady gains
over equal periods. The shares are calculated and not simulated. They leave out people without any gain, who have no
interval.

| Gains | Average sum of the gains | Intervals that hold the true rate |
| --- | --- | --- |
| 7 | 3.5 | 89% |
| 24 | 3.1 | 85% |
| 24 | 10 | 94% |

Uneven gains need a larger sum. In the simulation above with one new word a month and 12 uneven gains, which add up to 15
on average, the interval held the true rate 88% of the time. In all these cases, most of the intervals that missed were
too low.

| Case | Result |
| --- | --- |
| The lower limit is below zero | It becomes zero, because a total that never falls cannot have a negative rate. The interval still holds the true rate just as often. |
| Every gain is zero | The rate is zero. `Dispersion`, `StandardError` and both limits are NaN, because these gains say nothing about how much a gain varies. |
| There are fewer than two gains, or not one time for each gain | `Estimate` throws `NumericsArgumentException`. |
| A gain is negative, or a time is not positive and finite | `Estimate` throws `ArgumentOutOfRangeException`. If a total can fall, this method does not suit it. Leaving out the falls would make the rate too high. |

This is a Poisson regression with only an intercept, an offset for time and an estimated dispersion. Apart from the two
rules for `Dispersion` and the lower limit, it gives the results of R's `glm` with the `quasipoisson` family.

## Hypothesis tests

`TTest`, `ChiSquaredTest`, `MannWhitneyTest` and `WilcoxonSignedRankTest` accept spans, tensor spans and series of
numbers and report results as `double`. `Independence` takes a `NumericMatrix<T>`, `ReadOnlyNumericMatrix<T>` or
rank-two tensor span.

| Method | SciPy name | Question |
| --- | --- | --- |
| `TTest.OneSample(sample, mean)` | `ttest_1samp` | Is the population's mean this value? |
| `TTest.Paired(x, y)` | `ttest_rel` | Is the mean difference between pairs zero? |
| [`KolmogorovSmirnovTest.TwoSample(x, y)`](#compare-two-whole-distributions) | `ks_2samp` | Do two independent samples come from the same distribution? |
| `TTest.TwoSample(x, y)` | `ttest_ind` with `equal_var=False` | Do two populations have the same mean? |
| [`WelchTest.IndependentSamples(samples)`](#compare-the-means-of-several-samples) | `f_oneway` with `equal_var=False` | Do two or more populations have the same mean? |
| [`MannWhitneyTest.TwoSample(x, y)`](#compare-two-samples-by-rank) | `mannwhitneyu` | Do two samples come from the same distribution? |
| [`WilcoxonSignedRankTest.Paired(x, y)`](#compare-pairs-by-signed-rank) | `wilcoxon` | Are the differences between pairs symmetric about zero? |
| [`WilcoxonSignedRankTest.OneSample(differences)`](#compare-pairs-by-signed-rank) | `wilcoxon` | The same, for differences that you have already calculated |
| [`TukeyTest.PairwiseMeans(groups)`](#compare-every-pair-of-groups) | `tukey_hsd` | Which of several groups have different means? |
| [`KruskalWallisTest.IndependentSamples(samples)`](#compare-several-samples-by-rank) | `kruskal` | Do two or more samples come from the same distribution? |
| [`LogRankTest.IndependentSamples(times, hadEvent, groups)`](#compare-survival-between-groups) | `logrank` | Do groups go equally long without an event, if some people left before it? |
| `ChiSquaredTest.GoodnessOfFit(observed, expected)` | `chisquare` | Do counts fit a distribution? |
| `ChiSquaredTest.Independence(table)` | `chi2_contingency` | Are the rows and columns of a table independent? |
| [`FisherExact.Test(table, tail)`](#exact-tests-for-small-tables) | `fisher_exact` | The same, for a small table with two rows and two columns |
| [`McNemar.Exact(table, tail)`](#exact-tests-for-small-tables) | | Do paired answers change equally often in each direction? |
| [`BinomialTest.Exact(successes, trials, nullProbability, tail)`](#exact-test-of-one-proportion) | `binomtest` | Does a count of successes agree with this probability? |
| [`PValueAdjustment.BenjaminiHochberg(pValues)`](#adjust-p-values-for-several-tests) | `false_discovery_control` | Which of many results stand out, if a few may be false positives? |

```csharp
using Axiotypic.Statistics;

double[] treated = [10.2, 11.5, 9.8, 12.1, 10.9];
double[] control = [8.9, 9.4, 10.1, 9.0];

var result = TTest.TwoSample(treated, control);
var p = result.PValue;                                // 0.0188
var (lower, upper) = result.GetConfidenceInterval();  // 0.353 to 2.747, for the difference of 1.55.
```

The estimated difference is the treated mean minus the control mean. The interval excludes zero. If the populations
had equal means and the test assumptions held, the chance of a t statistic at least this far from zero in either
direction would be about 1.9%. The p-value does not give the probability that the population means are equal.

Welch's test, the `TwoSample` default, estimates the variances separately. SciPy assumes equal variances by default.
To match SciPy, set `equalVariances: true`. Pass an `AlternativeHypothesis` for a one-sided test and use
`difference` to test a difference other than zero.

A missing or infinite value gives a p-value of NaN. With no sample spread, a nonzero difference from the
tested value gives an infinite statistic. The p-value is zero, or one for a one-sided test in the opposite
direction. If the difference is zero too, both the statistic and p-value are NaN.

`Paired` and `TwoSample` keep the small differences between large integers and decimals, also if the two samples have
different types. Their values can even be too large for a `double`, such as those of a `BigInteger`. The differences
between them must not be too large for one. Differences between `Decimal64` or `Decimal128` values can be too small for
one. Then the statistic and the p-value are still right, but the estimate and the standard error can round to zero. If
only one sample has a number type of your own, convert it to the type of the other first, unless it is an integer type
that converts to `BigInteger`.

Paired differences between long integers or decimals can vary only after the digits of a `double`. `Paired` keeps that
spread, unless one difference fits every pair when each value stands for any number that its type rounds to it. The
spread could then be only rounding, as in `1m / 3m - 0m` and `4m / 3m - 1m`, so the pairs count as having none. Whole
numbers count as exact, unless they are so large that their type cannot hold thousandths. For a `double` that is from
about 9 trillion. If all the values of one sample are the same, every spread counts.

`OneSample` treats every value as exact. To do the same for pairs, subtract them first, in a type that holds the
differences exactly:

```csharp
decimal[] x = [10.1m, 12.3m, 9.8m];
decimal[] y = [9.9m, 12.0m, 9.7m];
decimal[] differences = [.. x.Zip(y, (first, second) => first - second)];
var exact = TTest.OneSample<decimal>(differences, 0.0);
```

The chi-squared tests take counts. Without expected counts, `GoodnessOfFit` tests whether every category is equally
likely. `Independence` applies Yates's correction to a table of two rows and two columns, as SciPy and R do, unless
`continuityCorrection` is `false`. A row or column of zeros gives NaN, so leave it out. The p-values are
approximations, so check `SmallestExpectedCount`. A common rule is that it should be at least five.

If summing counts could round a margin, `Independence` uses whole units. For `long` and `ulong` it stores only row and
column totals. Other types may need extra storage proportional to the number of cells.

### Compare the means of several samples

`WelchTest.IndependentSamples` tests whether two or more populations have the same mean. It does for several samples what
`TTest.TwoSample` does by default for two, and lets each population have its own variance. This is [Welch's method of
1951](https://doi.org/10.1093/biomet/38.3-4.330).

```csharp
using Axiotypic.Statistics;

double[] first = [6, 8, 4, 5, 3, 4];
double[] second = [8, 12, 9, 11, 6, 8];
double[] third = [13, 9, 11, 8, 7, 12];

var means = WelchTest.IndependentSamples([first, second, third]);
var f = means.Statistic;                             // 9.94
var numerator = means.NumeratorDegreesOfFreedom;     // 2
var denominator = means.DenominatorDegreesOfFreedom; // 9.85
var p = means.PValue;                                // 0.0043
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

let first = [| 6.; 8.; 4.; 5.; 3.; 4. |]
let second = [| 8.; 12.; 9.; 11.; 6.; 8. |]
let third = [| 13.; 9.; 11.; 8.; 7.; 12. |]

let means = WelchTest.IndependentSamples [| first; second; third |]
let f = means.Statistic                             // 9.94
let denominator = means.DenominatorDegreesOfFreedom // 9.85
let p = means.PValue                                // 0.0043

// A list of series needs its type.
let columns: IReadOnlySeries<float> list = [ Series.Create first; Series.Create second; Series.Create third ]
let same = WelchTest.IndependentSamples columns
```

F is large if the sample means are far apart for their standard errors. If the population means were equal and the
assumptions held, the chance of an F at least this large would be about 0.4%. The test does not say which means differ.
If the variances are equal, [`TukeyTest.PairwiseMeans`](#compare-every-pair-of-groups) compares each pair.

- **Why not assume equal variances.** The usual F test, which a Gaussian regression gives, assumes that they are equal.
  Take samples of 10, 20 and 40 values from normal distributions with equal means, and let the standard deviations be 3,
  2 and 1. In 400,000 simulated data sets, the usual test gave a p-value of 0.05 or less in 20%, and Welch's test in
  5.2%. With the standard deviations the other way round, the usual test did so in only 1.3%, so it would miss more real
  differences.
- **Assumptions.** The observations are independent, and each sample comes from a normal population. Do not use the test
  for repeated measurements of the same subjects.
- **Many small samples.** The p-value is an approximation. Do not rely on it for many small samples, because it is then
  often small although the population means are equal. With three values in each sample and equal standard deviations, it
  was 0.05 or less in 3.8% of the simulated data sets for three samples, 14% for 10 and 61% for 50. For 50 samples, this
  fell to 8.6% with 10 values in each and 5.8% with 20.
- **Two samples.** This is then the same test as Welch's two-sided t-test, which `TTest.TwoSample` runs by default. F is
  the square of t, and the p-values are equal. The two methods can differ for decimals or integers outside the range of
  a `double`, or close to its ends, where `WelchTest` keeps more digits. `WelchTest` also refuses a sample whose values
  are all equal.
- **No spread.** The test weights each sample by its size divided by its variance. If all the values of a sample are
  equal, its variance is zero and it has no finite weight. The test then throws `NumericsArgumentException`, and the
  message gives the index of the sample. Before you leave such a sample out, ask why its values are equal. They may be
  rounded, or at the end of a scale.
- **Input.** Pass a list of arrays or of series, which can differ in length. Each needs at least two values. A missing or
  infinite value throws `NumericsArgumentException`.
- **Extreme values.** The values of a `BigInteger` or a decimal type can be outside the range of a `double`, and so can
  their standard deviations. If F itself is too large for a `double`, it is infinite, but the p-value is still right.

#### Compare the spreads

Levene's test asks whether several populations have the same spread. It needs no method of its own. Replace each value by
its distance from the median of its sample, and compare the means of the distances with the usual F test. With medians it
is also called the Brown-Forsythe test. This example uses the package `Axiotypic.Statistics.Regression`:

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

double[][] samples = [[1, 2, 3, 4, 5], [2, 4, 6, 8, 10]];

// One row for each value, with the distance and the index of the sample.
var rows = samples.SelectMany((sample, i) =>
{
    var median = Stats.Median<double>(sample);
    return sample.Select(value => (Distance: Math.Abs(value - median), Sample: i));
}).ToArray();
var distance = Series.Create(Array.ConvertAll(rows, row => row.Distance), name: "distance");
var group = Series.Create(Array.ConvertAll(rows, row => row.Sample), name: "sample");
var groups = Categorical(group, levels: [.. Enumerable.Range(0, samples.Length)]);

var fit = GeneralizedLinearModel.FitGaussian(Gaussian(distance).On(Intercept + groups)).GetFitOrThrow();
var levene = fit.OverallTest!.Value;
var spreadF = levene.Statistic; // 2.057, or 72/35
var spreadP = levene.PValue;    // 0.189
```

```fsharp
open System
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let samples = [| [| 1.; 2.; 3.; 4.; 5. |]; [| 2.; 4.; 6.; 8.; 10. |] |]

// One row for each value, with the distance and the index of the sample.
let distances =
    samples
    |> Array.collect (fun sample ->
        let median = Stats.Median<float>(ReadOnlySpan sample)
        sample |> Array.map (fun value -> abs (value - median)))

let indexes = samples |> Array.mapi (fun i sample -> Array.replicate sample.Length i) |> Array.concat
let distance = Series.Create(distances, name = "distance")
let group = Series.Create(indexes, name = "sample")
let groups = Categorical(group, levels = [| 0 .. samples.Length - 1 |])

let fit = GeneralizedLinearModel.FitGaussian(Gaussian(distance).On(Intercept + groups)).GetFitOrThrow()
let levene = fit.OverallTest.Value
let spreadF = levene.Statistic // 2.057, or 72/35
let spreadP = levene.PValue    // 0.189
```

The second sample is twice the first, so its spread is twice as large. Ten values are too few to show that. For the three
samples at the start of this section, F is 30/59 and the p-value is 0.611. A large p-value does not show that the spreads
are equal.

At least one sample needs three or more values. Two values are equally far from their median, so their distances have no
spread. If the distances do not differ within any sample, there is nothing to test. `OverallTest` is then null, or rounding
makes the distances differ slightly and gives a huge F that means nothing.

**Do not use Levene's test to choose between the usual F test and Welch's.** According to its abstract on PubMed,
[Zimmerman (2004)](https://doi.org/10.1348/000711004849222) simulated that procedure for two samples. It failed to protect
the significance level and usually made the situation worse. The abstract recommends the test for separate variances every
time the sample sizes differ. Choose Welch's test before you see the data.

### Compare every pair of groups

A separate t-test for each pair of groups finds differences by chance too often. With five groups there are ten pairs.
`TukeyTest.PairwiseMeans` allows for all the pairs together, so if the population means are all equal, the chance of any
p-value of 0.05 or less is at most 5%.

```csharp
using Axiotypic.Statistics;

double[] first = [24, 27, 25, 28, 26];
double[] second = [31, 29, 33, 30, 32];
double[] third = [27, 25, 29, 28];

var tukey = TukeyTest.PairwiseMeans([first, second, third]);

foreach (var pair in tukey.Comparisons)
{
    var (low, high) = pair.ConfidenceInterval;
    Console.WriteLine($"{pair.First} - {pair.Second}: {pair.Difference:F2} ({low:F2} to {high:F2}), p = {pair.PValue:F4}");
}
```

```fsharp
open Axiotypic.Statistics

let first = [| 24.; 27.; 25.; 28.; 26. |]
let second = [| 31.; 29.; 33.; 30.; 32. |]
let third = [| 27.; 25.; 29.; 28. |]

let tukey = TukeyTest.PairwiseMeans [| first; second; third |]

for pair in tukey.Comparisons do
    let struct (low, high) = pair.ConfidenceInterval
    printfn $"{pair.First} - {pair.Second}: {pair.Difference:F2} ({low:F2} to {high:F2}), p = {pair.PValue:F4}"
```

```text
0 - 1: -5.00 (-7.76 to -2.24), p = 0.0013
0 - 2: -1.25 (-4.18 to 1.68), p = 0.5037
1 - 2: 3.75 (0.82 to 6.68), p = 0.0136
```

`First` and `Second` are positions in the list, from zero, and the difference is the first mean less the second. The
second group has a higher mean than the others. The first and the third could be equal, because their interval holds
zero. All the intervals hold the true differences together with 95% confidence. Pass another `level` to change that.

- **Assumptions.** The observations are independent, and each group comes from a normal population with the same variance.
  The test pools the groups to estimate that variance, `PooledVariance`. If the variances differ, the results can be
  misleading, most of all when the group sizes differ too. Do not use it for repeated measurements of the same subjects.
- **Group sizes.** They can differ. The test then uses the Tukey-Kramer method, whose p-values and intervals are slightly
  cautious. With two groups the results are those of `TTest.TwoSample` with `equalVariances: true`.
- **No spread.** A group can have one value if another has more. If no group has any spread, different means give a
  p-value of zero, and equal means give NaN.
- **Input.** Pass a list of arrays or of series. An empty group, or a missing or infinite value, throws
  `NumericsArgumentException`.
- **Time.** With three groups or more, each pair takes about a millisecond, or up to about 15 with fewer than four
  degrees of freedom. Each pair also reads both groups again, which adds about 10 milliseconds for two groups of a million
  values.

### Compare two samples by rank

`MannWhitneyTest.TwoSample` compares two independent samples by the order of their values. The size of an outlier has no
effect, because it only counts as the largest or the smallest value. To get the statistic U, compare each value of the
first sample with each value of the second. U is the number of pairs in which the first sample has the larger value. A
pair of equal values counts as half, which is the same as giving equal values their average rank.

```csharp
using Axiotypic.Statistics;

double[] treated = [10.2, 11.5, 9.8, 12.1, 10.9];
double[] control = [8.9, 9.4, 10.1, 9.0];

var ranks = MannWhitneyTest.TwoSample(treated, control);
var u = ranks.Statistic;                                   // 19 of the 20 pairs
var share = u / ((double)treated.Length * control.Length); // 0.95
var either = ranks.PValue;                                 // 2/63, about 0.032
var calculation = ranks.Method;                            // Exact

var higher = MannWhitneyTest.TwoSample(treated, control, AlternativeHypothesis.Greater).PValue; // 1/63
```

```fsharp
open System
open Axiotypic.Statistics

let treated = [| 10.2; 11.5; 9.8; 12.1; 10.9 |]
let control = [| 8.9; 9.4; 10.1; 9.0 |]

let ranks = MannWhitneyTest.TwoSample(ReadOnlySpan treated, ReadOnlySpan control)
let u = ranks.Statistic                                       // 19 of the 20 pairs
let share = u / (float treated.Length * float control.Length) // 0.95
let either = ranks.PValue                                     // 2/63, about 0.032
let calculation = ranks.Method                                // Exact

let higher =
    MannWhitneyTest.TwoSample(ReadOnlySpan treated, ReadOnlySpan control, AlternativeHypothesis.Greater).PValue // 1/63
```

If both samples come from the same distribution, the group labels are interchangeable. There are 126 ways to give the
label "treated" to five of these nine values, and two of them give a U of 19 or more. The one-sided p-value is therefore
2/126. A two-sided test doubles the smaller one-sided p-value, up to 1. `Greater` looks for larger values in the first
sample, and `Less` for smaller ones. If you exchange the samples, `Greater` and `Less` change places, and the two values
of U add up to the number of pairs.

**When a small p-value means a shift.** A small p-value is evidence that the two distributions differ. It does not say
how. If you can assume that one distribution is the other moved up or down, with the same shape and spread, then the
difference is a shift in location. The means, the medians and every quantile differ by that same amount. If the shape or
the spread also differs, the test is not a test of medians
([Hart, 2001](https://doi.org/10.1136/bmj.323.7309.391)). Suppose two clinics record these waiting times in minutes:

```csharp
double[] north = [19, 19, 19, 19, 19, 19, 19, 20, 60, 60, 60, 60, 60, 60, 60];
double[] south = [5, 5, 5, 5, 5, 5, 5, 20, 21, 21, 21, 21, 21, 21, 21];
var waits = MannWhitneyTest.TwoSample(north, south); // Both medians are 20, but p is 0.035.
```

The wait at the first clinic is longer in 161 of the 225 pairs, and one pair ties. U is therefore 161.5, and its share
of the pairs is about 0.72. You can always report this share. It estimates the probability that a value from the first
population is larger, plus half the probability that the two values are equal. If all values are equal, the share is
0.5, although no value is larger than another.

**How the p-value is calculated.** Pass a `RankTestMethod` to choose. `Method` on the result gives the one that was used.

| `RankTestMethod` | P-value |
| --- | --- |
| `Automatic`, the default | `Exact` for up to 10,000 pairs, such as 100 values against 100. Otherwise `NormalWithContinuityCorrection`. |
| `Exact` | One-sided: the share of all label assignments with a U at least as far in that direction. Two-sided: twice the smaller of those two shares, up to 1. With more than 10,000 pairs it throws a `NumericsArgumentException`. |
| `NormalWithContinuityCorrection` | From a normal distribution, with the tail starting half a unit earlier. That is half a step of U if no values tie. |
| `NormalWithoutContinuityCorrection` | From a normal distribution, with the tail starting at U |

The exact calculation keeps repeated values as separate observations, so ties need no approximation. With ties, the
distribution of U can be asymmetric. The two-sided p-value can then differ from the share of assignments with a U at
least as far from its mean. For `[1]` against `[0, 0, 0]` it is 0.5, although only one of the four assignments is that
far.

SciPy's `mannwhitneyu` ignores ties if you ask for its exact method. By default it uses the approximation if there are
ties, or if both samples have more than eight values. Its p-values can therefore differ from these. Both normal
approximations reduce the variance to allow for ties, and they match SciPy's with `use_continuity` set to `True` or
`False`.

The approximation is good if both samples are large and few values tie. For 101 values against 101 without ties, its
two-sided p-value is within 0.001 of the exact one. It is worse for very small p-values, where 0.000001 becomes
0.0000015. It is poor if either sample has only a few values, however many the other has. For 3 values against 3,334 it
can be wrong by 0.02. For 1 against 10,001 it is never below 0.083, although the smallest exact p-value is 0.0002.

The approximation can also be poor for two large samples if nearly all the values are equal. For four ones and 996 zeros
against 1,000 zeros, the default gives a two-sided p-value of 0.045. The exact one is 0.125, because U is this far from
its mean only if all four ones are in the same sample. If the data have only two different values,
[`FisherExact.Test`](#exact-tests-for-small-tables) with `ExactTail.Doubled` gives this exact p-value from a table of
the counts.

A missing value gives NaN for both U and the p-value. An infinite value counts as the largest or the smallest. If all the
values are equal, only one U is possible and the p-value is 1, where SciPy's approximation can give NaN. Values tie only
if they are exactly equal, so round calculated values first if tiny differences should not count.

### Compare pairs by signed rank

`WilcoxonSignedRankTest` compares two measurements of each subject, such as one before and one after a change. It
subtracts the second value of each pair from the first and leaves out the differences that are zero. It then ranks the
sizes of the others, without their signs, from 1 for the smallest. Equal sizes share the average of their ranks. The
results are the sum of the ranks of the positive differences, the sum for the negative ones and a p-value. An outlier
only counts as the largest or the smallest difference.

```csharp
using Axiotypic.Statistics;

int[] before = [125, 130, 118, 140, 136, 128, 122, 133];
int[] after = [118, 127, 120, 131, 136, 123, 118, 122];

var change = WilcoxonSignedRankTest.Paired<int>(before, after);
var falls = change.PositiveRankSum; // 27, from 7, 3, 9, 5, 4 and 11
var rises = change.NegativeRankSum; // 1, from -2
var either = change.PValue;         // 1/32
var calculation = change.Method;    // Exact

var lower = WilcoxonSignedRankTest.Paired<int>(before, after, AlternativeHypothesis.Greater).PValue; // 1/64

// If you already have the differences, pass them instead.
int[] differences = [7, 3, -2, 9, 0, 5, 4, 11];
var same = WilcoxonSignedRankTest.OneSample<int>(differences);
```

```fsharp
open System
open Axiotypic.Statistics

let before = [| 125; 130; 118; 140; 136; 128; 122; 133 |]
let after = [| 118; 127; 120; 131; 136; 123; 118; 122 |]

let change = WilcoxonSignedRankTest.Paired(ReadOnlySpan before, ReadOnlySpan after)
let falls = change.PositiveRankSum // 27, from 7, 3, 9, 5, 4 and 11
let rises = change.NegativeRankSum // 1, from -2
let either = change.PValue         // 1/32
let calculation = change.Method    // Exact

let lower =
    WilcoxonSignedRankTest.Paired(ReadOnlySpan before, ReadOnlySpan after, AlternativeHypothesis.Greater).PValue // 1/64

// If you already have the differences, pass them instead.
let differences = [| 7; 3; -2; 9; 0; 5; 4; 11 |]
let same = WilcoxonSignedRankTest.OneSample(ReadOnlySpan differences)
```

If the differences are symmetric about zero, each of the seven that are not zero is equally likely to be positive or
negative. There are 128 ways to choose the seven signs, and two of them give a positive sum of 27 or more. The one-sided
p-value is therefore 2/128. A two-sided test doubles the smaller one-sided p-value, up to 1. `Greater` looks for larger
values in the first sample, and `Less` for smaller ones. If you exchange the samples, the two rank sums change places,
and so do the p-values for `Greater` and `Less`.

**What a small p-value means.** It is evidence that the differences are not symmetric about zero. If you can assume that
they are symmetric about some value, that value is not zero, and it is both the median and the mean. Without that
assumption, this is not a test of the median. Here the median change is zero, but the gains are larger than the losses:

```csharp
double[] changes = [.. Enumerable.Repeat(-1.0, 12), 0, .. Enumerable.Repeat(5.0, 12)];
var skewed = WilcoxonSignedRankTest.OneSample<double>(changes); // The median is 0, but p is 0.034.
```

**Rounding can change which differences tie.** Few decimal fractions have an exact `double`, so differences that should
be equal can come out slightly apart. They then get separate ranks in place of an average. Here three of the differences
should have a size of 0.1, but all three sizes differ as `double` values:

```csharp
double[] x = [0.3, 0.3, 0.1, 0.7, 0.7];
double[] y = [0.2, 0.1, 0.2, 0.3, 0.8];
var separated = WilcoxonSignedRankTest.Paired<double>(x, y).PValue; // 0.625

// Round each difference to the precision of the measurements.
double[] rounded = [.. x.Zip(y, (first, second) => Math.Round(first - second, 1))];
var tied = WilcoxonSignedRankTest.OneSample<double>(rounded).PValue; // 0.5
```

Measurements read as `decimal` need no rounding, because a `decimal` holds 0.3 exactly. Converting a `double` to
`decimal` keeps the error of the `double`, so round after you convert. `Paired` subtracts integers and `decimal` values
exactly, also for unsigned types and for values far apart.

**How the p-value is calculated.** Pass a `RankTestMethod` to choose. `Method` on the result gives the one that was used.

| `RankTestMethod` | P-value |
| --- | --- |
| `Automatic`, the default | `Exact` for up to 500 differences that are not zero. Otherwise `NormalWithContinuityCorrection`. |
| `Exact` | One-sided: the share of all sign assignments with a positive rank sum at least as far in that direction. Two-sided: twice the smaller of those two shares, up to 1. With more than 500 differences that are not zero, it throws a `NumericsArgumentException`. |
| `NormalWithContinuityCorrection` | From a normal distribution, with the tail starting half a unit earlier. That is half a step of the rank sum if no sizes tie. |
| `NormalWithoutContinuityCorrection` | From a normal distribution, with the tail starting at the rank sum |

The exact calculation keeps equal sizes as separate observations, so ties need no approximation. Both normal
approximations reduce the variance to allow for ties. With the correction and no ties, the two-sided p-value is within
0.0004 of the exact one for 500 differences, 0.004 for 50 and 0.02 for 10. It is worse for very small p-values. For 50
differences, 0.000001 becomes 0.000005.

The approximation can be poor for a large sample if nearly all the sizes are equal. For 531 differences of 1 and 469 of
-1, the default gives 0.0499, but the exact p-value is 0.0537. With only one size, the test only counts the positive
differences, and [`BinomialTest.Exact`](#exact-test-of-one-proportion) with `ExactTail.Doubled` gives the exact p-value.

SciPy's `wilcoxon` also drops zeros by default. It gives the smaller rank sum as the statistic of a two-sided test, and
the positive one otherwise. By default it is exact for up to 50 values without ties or zeros, or up to 13 with them.
Otherwise it uses the approximation, without the correction. Its p-values can therefore differ from these. The normal
approximations match SciPy's with `correction` set to `True` or `False`.

A missing value gives NaN for both rank sums and the p-value. So does a pair of equal infinities, because their
difference is not a number. Any other infinite difference counts as the largest. If every difference is zero, both rank
sums are zero and the p-value is 1. Samples of different lengths throw a `NumericsArgumentException`.

### Compare several samples by rank

`KruskalWallisTest.IndependentSamples` ranks the values of two or more independent samples together and compares the mean
ranks. It uses only the order of the values. If one value is already larger than all the others, increasing it leaves the
result unchanged.

```csharp
using Axiotypic.Statistics;

double[] first = [27, 31, 29, 35, 30];
double[] second = [33, 38, 36, 40, 35, 41];
double[] third = [25, 28, 24, 30, 26];

var ranks = KruskalWallisTest.IndependentSamples([first, second, third]);
var h = ranks.Statistic;                 // 11.27
var degrees = ranks.DegreesOfFreedom;    // 2
var chance = ranks.PValue;               // 0.0036
var smallest = ranks.SmallestSampleSize; // 5
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

let first = [| 27.; 31.; 29.; 35.; 30. |]
let second = [| 33.; 38.; 36.; 40.; 35.; 41. |]
let third = [| 25.; 28.; 24.; 30.; 26. |]

let ranks = KruskalWallisTest.IndependentSamples [| first; second; third |]
let h = ranks.Statistic   // 11.27
let chance = ranks.PValue // 0.0036

// A list of series needs its type.
let columns: IReadOnlySeries<float> list = [ Series.Create first; Series.Create second; Series.Create third ]
let same = KruskalWallisTest.IndependentSamples columns
```

- **What a small p-value means.** It is evidence that the samples do not all come from one distribution. The test does not
  say which samples differ, so it does not replace a comparison of each pair.
- **Different spreads.** A small p-value points to larger values in one population only if the distributions have similar
  shapes and spreads. Take 10 values with a standard deviation of 10 and 100 values with one of 1, from normal
  distributions with the same mean. The p-value was below 0.05 in 24% of 20,000 simulated data sets. With 55 values in
  each sample, it was in 9%.
- **Medians.** The test compares medians only if the distributions have the same shape and spread. If one is wider or
  leans to one side, the test can reject although the medians are equal.
- **Ties.** Equal values get their mean rank, and the statistic allows for them. If all values are equal, the statistic
  and the p-value are NaN.
- **Small samples.** The p-value comes from a chi-squared approximation, so check `SmallestSampleSize`. A common rule is
  that every sample should have at least five values. For the samples [1, 2], [3, 4] and [5, 6], the approximation gives
  0.102. Only 6 of the 90 ways to share out the six ranks give a statistic as large, so the exact p-value is 0.067.
- **Many ties.** The approximation can also be poor for larger samples if most values are equal. Take nine zeros and a one
  in the first sample, and 90 zeros in the second. The approximation gives 0.0027. The one is in the smaller sample in 10
  of its 100 possible places, so the exact p-value is 0.10.
- **Input.** Pass a list of arrays or of series, which can differ in length. An empty sample, or a missing or infinite
  value, throws `NumericsArgumentException`.

Do not use it for repeated measurements of the same subjects, because it treats every value as independent.

### Adjust p-values for several tests

If you run 100 tests of true null hypotheses at 0.05, expect about five small p-values by chance. `PValueAdjustment`
allows for the number of tests. Its methods limit one of two things:

- **The chance of rejecting even one true null hypothesis.** Holm's method limits this. Use it if a single false positive
  would be costly.
- **The false discovery rate.** This is the expected share of true null hypotheses among those that you reject, counted
  as zero if you reject none. The other two methods limit this. Use one of them to pick out results for further study.

To keep either one to 5%, reject each hypothesis whose adjusted p-value is at most 0.05.

```csharp
using Axiotypic.Statistics;

double[] pValues = [0.01, 0.04, 0.03];
double[] holm = PValueAdjustment.Holm(pValues);                        // 0.03, 0.06, 0.06
double[] adjusted = PValueAdjustment.BenjaminiHochberg(pValues);       // 0.03, 0.04, 0.04
double[] anyDependence = PValueAdjustment.BenjaminiYekutieli(pValues); // 0.055, 0.0733, 0.0733
```

```fsharp
open System
open Axiotypic.Statistics

let pValues = [| 0.01; 0.04; 0.03 |]
let holm = PValueAdjustment.Holm(ReadOnlySpan pValues)                        // 0.03, 0.06, 0.06
let adjusted = PValueAdjustment.BenjaminiHochberg(ReadOnlySpan pValues)       // 0.03, 0.04, 0.04
let anyDependence = PValueAdjustment.BenjaminiYekutieli(ReadOnlySpan pValues) // 0.055, 0.0733, 0.0733
```

| Method | Limits | Use it if the tests |
| --- | --- | --- |
| `Holm` | The chance of one or more false positives | May depend on each other in any way |
| `BenjaminiHochberg` | The false discovery rate | Are independent, or depend on each other in a suitable positive way |
| `BenjaminiYekutieli` | The false discovery rate | May depend on each other in any way. It rejects fewer hypotheses than `BenjaminiHochberg`. |

At 0.05, Holm's method rejects only the first hypothesis above. Benjamini and Hochberg's method rejects all three, and
accepts that some rejections may be wrong.

The results are in the order of the input, and an empty input gives an empty array. A missing value or one outside 0 to
1 throws `NumericsArgumentException`, because leaving it out would change the other results. Pass the p-values of every
test that you ran, and not only the small ones.

## Pool estimates from several studies

Four studies measured the same difference. What is the average, and do the studies agree? `PooledEstimate` needs only the
estimate and standard error of each study. For a ratio, pass its logarithm.

```csharp
using Axiotypic.Statistics;

var pooled = PooledEstimate.DerSimonianLaird(
    estimates: [2.0, 3.0, 7.0, 4.0], standardErrors: [1.0, 1.0, 1.0, 1.0]);
double average = pooled.Estimate;                      // 4
var (lower, upper) = pooled.GetHartungKnappInterval(); // 0.56 to 7.44
var normal = pooled.GetConfidenceInterval();           // 1.88 to 6.12
double q = pooled.Q;                                   // 14, where 3 is typical of studies that agree
double share = pooled.ISquared;                        // 0.79
double spread = pooled.BetweenStudyStandardDeviation;  // 1.91
```

```fsharp
open System
open Axiotypic.Statistics

let pooled =
    PooledEstimate.DerSimonianLaird(
        estimates = ReadOnlySpan [| 2.; 3.; 7.; 4. |],
        standardErrors = ReadOnlySpan [| 1.; 1.; 1.; 1. |]
    )
let average = pooled.Estimate
let struct (lower, upper) = pooled.GetHartungKnappInterval()
let struct (normalLower, normalUpper) = pooled.GetConfidenceInterval()
let spread = pooled.BetweenStudyStandardDeviation
```

If the true effects were equal, a Q of 14 or more would occur in only 0.3% of such sets of four studies, so chance is an
unlikely explanation for the differences. The method allows the true effect to differ between studies.
`BetweenStudyStandardDeviation` estimates how much, in the units of the estimates. `ISquared` is the share of the
variation that chance does not explain. It says nothing about the size of the differences, because larger studies would
raise it.

There are two intervals for the average. A 95% interval should miss the true average 5% of the time. The table shows how
often each one missed it in [published simulations](https://doi.org/10.1186/1471-2288-14-25) with five trials that
differed.

| Method | Uses | Missed |
| --- | --- | --- |
| `GetConfidenceInterval` | A normal distribution, as if the estimated spread between the studies were the true one | 6% to 15% |
| `GetHartungKnappInterval` | A t distribution, and how far the estimates lie from their average | 5% to 10% |

- **With few studies that differ, use `GetHartungKnappInterval`.** It misses most often when one study is much more
  precise than the rest. With only two or three studies, it can be too wide to be of use.
- **Compare the two.** If the estimates happen to lie close together, the Hartung–Knapp interval can be the
  [narrower one](https://doi.org/10.1186/s12874-015-0091-1), and it has no width if they are all equal. That does not make
  the average more certain, so do not rely on the narrower of the two.

Fit a [Bayesian hierarchical model](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models)
instead in any of these cases:

- There are few studies. The data then say little about the spread, and a prior can add what you know about it. The result
  allows for the spread being uncertain.
- You need the effect to expect in a new study, or a better estimate for each study.
- Events are rare. The estimates and their standard errors are then unreliable, and a model of the counts avoids them.

No method can correct a bias that the studies share, or make up for studies that were never published.

## Power and sample size

`PlannedTTest` and `PlannedProportionTest` help you to choose the size of a study before you collect data. **Power** is
the chance that the test is significant if the true effect is the one that you assume. A study with 80% power misses
that effect one time in five. This section starts with t-tests, and most of its advice holds for [two
proportions](#two-proportions) too. For a regression, or for groups of different sizes, see [planned tests of a
term](https://axiotypic.github.io/axiotypic-dotnet/guides/regression/plan-a-test.html).
For any other plan, use [simulated studies](#simulated-studies).

Suppose that scores have a standard deviation of 10 points, and that a gain of 5 points would matter.

```csharp
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

var test = PlannedTTest.TwoSample(standardDeviation: 10);
double power = test.GetPower(size: 64, effect: 5);              // 0.801 with 64 people in each group.
int? people = test.FindSize(target: 0.9, effect: 5).Size;       // 86 in each group.
double detectable = test.FindEffect(size: 40, target: 0.8);     // 6.34 points.
double narrow = test.GetProbabilityOfWidth(size: 71, width: 7); // 0.828
```

```fsharp
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions

let test = PlannedTTest.TwoSample(standardDeviation = 10.0)
let power = test.GetPower(64, 5.0)               // 0.801 with 64 people in each group.
let people = test.FindSize(0.9, 5.0).Size        // 86 in each group.
let detectable = test.FindEffect(40, 0.8)        // 6.34 points.
let narrow = test.GetProbabilityOfWidth(71, 7.0) // 0.828
```

| Method | Question |
| --- | --- |
| `GetPower(size, effect)` | How likely is a study of this size to find this effect? |
| `FindSize(target, effect)` | How large must the study be? For two groups the answer is the number in each. |
| `FindEffect(size, target)` | What is the smallest effect that a study of this size is likely to find? |
| `GetProbabilityOfWidth(size, width)` | How likely is a confidence interval no wider than this? |
| `GetResult(size, effect)` | What are the power and the [risks](#what-a-small-study-can-get-wrong) of this study? |
| `GetProbabilityOfSuccess(size, effects)` | How likely is success if [the effect is uncertain](#an-uncertain-effect)? |

Effects, widths and standard deviations are in the units of the data. The factories match the methods of `TTest`. For
`OneSample` a size is the number of values, for `Paired` the number of pairs, and for `TwoSample` the number in each
group. `Paired` takes the standard deviation of the differences. If both values of a pair have standard deviation *s* and
correlation *r*, that is *s*√(2(1 − *r*)). Each factory also takes an `AlternativeHypothesis` and a significance level,
which is 0.05 by default.

The calculation is exact for independent values from normal populations with the standard deviation that you give. For
two groups it also assumes equal variances, so run `TTest.TwoSample` with `equalVariances: true`. Its default is Welch's
test, which has less power in small groups. If the variances are equal and the level is 5%, the most that it loses is 2.9
percentage points with 5 in each group, 0.6 with 10 and 0.13 with 20. Smaller groups lose much more, up to 11 points with
3 and 33 with 2.

### Choose an effect

The answer depends on the effect that you assume, so there is no default. Published advice differs.

- Some authors recommend the smallest effect that would matter in practice. A study that is likely to find it is even more
  likely to find a larger one. [Vankelecom and others (2025)](https://doi.org/10.5334/pb.1318) take this view.
- An effect that would matter can also be larger than any that is plausible. [Gelman and Carlin
  (2014)](https://doi.org/10.1177/1745691614551642) recommend an effect that evidence from outside the study supports.

The standard deviation is a guess too. Try several values of both. This table shows the power with 64 people in each
group.

| Standard deviation | Gain of 3 | Gain of 4 | Gain of 5 | Gain of 6 |
| --- | --- | --- | --- | --- |
| 8 | 55.8% | 80.1% | 93.9% | 98.8% |
| 10 | 39.1% | 61.2% | 80.1% | 92.0% |
| 12 | 28.9% | 46.5% | 64.8% | 80.1% |

Do not put the estimate of a finished study into `GetPower` to learn about that study. The result only restates its
p-value, as [Hoenig and Heisey (2001)](https://doi.org/10.1198/000313001300339897) show.

### An uncertain effect

If you are unsure of the effect, describe it with a distribution. `GetProbabilityOfSuccess` averages the power over that
distribution. It counts a study as a success only if the test is significant and the effect really has the direction that
the test looks for. For that reason the test must be one-sided. A one-sided test at 2.5% has the same limit in that
direction as a two-sided test at 5%.

```csharp
var upward = PlannedTTest.TwoSample(10, AlternativeHypothesis.Greater, level: 0.025);
var gain = new NormalDistribution(mean: 5, standardDeviation: 3);
double success = upward.GetProbabilityOfSuccess(64, gain); // 0.667, although a gain of 5 has a power of 0.801.
PlannedSize plan = upward.FindSize(0.8, gain);             // 148 in each group, not 64.

PlannedSize limited = upward.FindSize(0.9, gain, largestSize: 500); // LargestSizeTooSmall, with a probability of 0.890.
PlannedSize ambitious = upward.FindSize(0.96, gain);                // OutOfReach, because Ceiling is 0.952.
```

```fsharp
let upward = PlannedTTest.TwoSample(10.0, AlternativeHypothesis.Greater, level = 0.025)
let gain = NormalDistribution(5.0, 3.0)
let success = upward.GetProbabilityOfSuccess(64, gain) // 0.667, although a gain of 5 has a power of 0.801.
let plan = upward.FindSize(0.8, gain)                  // 148 in each group, not 64.
let ambitious = upward.FindSize(0.96, gain)            // OutOfReach, because Ceiling is 0.952.
```

A search can fail for two reasons, and `Status` says which one applies. `LargestSizeTooSmall` means that a larger study
would reach the target. `OutOfReach` means that none would. Here 4.8% of the distribution lies below zero, so no study
finds a gain with a probability above 95.2%. To count only gains that matter, pass the smallest one as `relevant`.

A target of 80% asks for more here than it does with one effect, because the chance that there is no gain counts against
the study. You can ask instead for 80% power on average over the gains alone, which some authors call the expected power.
Multiply the target by the chance of a gain.

```csharp
int? average = upward.FindSize(0.8 * gain.UpperProbability(0), gain).Size; // 111 in each group.
```

```fsharp
let average = upward.FindSize(0.8 * gain.UpperProbability 0.0, gain).Size // 111 in each group.
```

Say which of the two you used when you report the size.

### What a small study can get wrong

A small study of a small effect can mislead even when it is significant, because only estimates far from zero are.
`GetResult` gives the chance that a significant estimate has the wrong sign. It also gives the average size of such an
estimate as a multiple of the true effect. [Gelman and Carlin (2014)](https://doi.org/10.1177/1745691614551642) describe
both. They are NaN if the effect is zero.

```csharp
PlannedTTestResult small = test.GetResult(size: 20, effect: 2);
double found = small.Power;               // 0.095
double wrongSign = small.WrongSignRate;   // 0.053
double exaggeration = small.Exaggeration; // 3.77

// A published study has a standard error of 8.1 points. Other evidence suggests an effect of about 2 points.
PlannedTTestResult published = PlannedTTest.FromStandardError(effect: 2, standardError: 8.1);
double publishedWrongSign = published.WrongSignRate; // 0.240
```

```fsharp
let small = test.GetResult(20, 2.0)
let wrongSign = small.WrongSignRate   // 0.053
let exaggeration = small.Exaggeration // 3.77

// A published study has a standard error of 8.1 points. Other evidence suggests an effect of about 2 points.
let published = PlannedTTest.FromStandardError(effect = 2.0, standardError = 8.1)
let publishedWrongSign = published.WrongSignRate // 0.240
```

The results hold the test, its level and the other inputs. Report them with the size, so that others can repeat the
calculation. The text of a result prints them too, except that it names only the kind of an effect's distribution. Add its
mean and standard deviation, or its other parameters.

### Two proportions

`PlannedProportionTest` plans `TwoWayTable.CompareProportions`, which compares the proportions of two independent groups.
Suppose that 41% of patients recover at present, and that a treatment that raises this to 62% would matter.

```csharp
var trial = PlannedProportionTest.TwoSample(pooled: true);
double chance = trial.GetPower(size: 80, first: 0.41, second: 0.62);          // 0.758 with 80 people in each group.
int? patients = trial.FindSize(target: 0.8, first: 0.41, second: 0.62).Size;  // 91 in each group.
double falsePositives = trial.GetPower(size: 13, first: 0.5, second: 0.5);    // 0.076, although the level is 0.05.
```

```fsharp
let trial = PlannedProportionTest.TwoSample(pooled = true)
let chance = trial.GetPower(80, 0.41, 0.62)          // 0.758 with 80 people in each group.
let patients = trial.FindSize(0.8, 0.41, 0.62).Size  // 91 in each group.
let falsePositives = trial.GetPower(13, 0.5, 0.5)    // 0.076, although the level is 0.05.
```

- **Give both proportions.** The difference alone is not enough. With 91 people in each group, the power for a gain of
  20 points is 93.5% from 10% to 30%, and 76.3% from 40% to 60%.
- **Name the test that you will run.** Use the same value of `pooled` in the plan and in `CompareProportions`. The
  pooled test gives the same p-value as `ChiSquaredTest.Independence` without a continuity correction.
- **Check the false positives of a small study.** The test uses a normal distribution for counts, so its real rate of
  false positives differs from the level. Two equal proportions give `GetPower` that rate. With proportions of a half
  and a level of 5%, the pooled test has 12.5% with 2 people in each group, 7.6% with 13, 4.3% with 20 and 5.6% with
  100.
- **The size holds for every larger study.** Counts are whole numbers, so the power can fall a little as a study grows.
  Here groups of 86, 87 and 88 also reach 80%, but groups of 89 and 90 do not. If the search cannot show within its
  limit of work that a size holds, `Status` is `Undecided`. That needs a target close to the level or groups of many
  millions.

`GetResult` gives the chance of a wrong sign and the exaggeration, as it does for a t-test. There is no probability of
success for an uncertain effect yet, because that needs a one-sided test.

### Simulated studies

The calculations above cover a few common tests. `StudySimulation` covers any study that you can describe in code. It
makes up the data of a study from your assumptions, analyzes them as you will analyze the real data, and repeats this
many times. The power is the share of these studies that reach your goal.

Suppose that a new lesson adds 5 points on average, but that its scores vary more than those of the usual lesson. On
average, one pupil in ten leaves the new lesson before the final test.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

var usual = new NormalDistribution(50, 10);
var lesson = new NormalDistribution(55, 15);
var reports = StudySimulation.Run(
    sizes: [80, 100, 120],
    replicates: 10_000,
    seed: 42,
    generate: (size, random) =>
    {
        int stayed = random.NextBinomial(size, 0.9);
        return new SimulatedStudy<(double[] Usual, double[] Lesson)>(
            (usual.Sample(size, random), lesson.Sample(stayed, random)), Truth: 5);
    },
    analyze: (data, study, cancellationToken) => TTest.TwoSample<double, double>(data.Lesson, data.Usual));

foreach (var report in reports)
{
    SimulatedRate power = report.GetRate(result => result.PValue <= 0.05);
    Console.WriteLine($"{report.Size}: {power.Rate:P1}, from {power.Lower:P1} to {power.Upper:P1}");
}

// 80: 66.5%, from 65.6% to 67.5%
// 100: 76.1%, from 75.2% to 76.9%
// 120: 82.4%, from 81.7% to 83.2%
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions

let usual = NormalDistribution(50.0, 10.0)
let lesson = NormalDistribution(55.0, 15.0)

let reports =
    StudySimulation.Run(
        [| 80; 100; 120 |],
        10_000,
        42UL,
        (fun size random ->
            let stayed = random.NextBinomial(size, 0.9)
            let scores = struct (usual.Sample(size, random), lesson.Sample(stayed, random))
            SimulatedStudy(scores, 5.0)),
        fun (struct (usual, lesson)) _ _ -> TTest.TwoSample(ReadOnlySpan<float> lesson, ReadOnlySpan<float> usual)
    )

for report in reports do
    let power = report.GetRate(fun result -> result.PValue <= 0.05)
    printfn $"{report.Size}: {power.Rate:P1}, from {power.Lower:P1} to {power.Upper:P1}"
```

You decide what a size means. Here it is the number of pupils who start in each group. Each report covers one size.

- **Ask about any number of goals after the run.** `GetRate` reads the stored results, so it runs no study again. The
  goal can be a narrow interval, for example.
- **Ask about the true effect too.** The analysis never sees it, but a goal can depend on it. Use this if `generate` draws
  the effect at random. The [probability of success](#an-uncertain-effect) is then the share of studies that [claim a gain
  where there is one](#studies-without-a-result).
- **Run enough studies.** The rate has a random error. `Lower` and `Upper` give a 95% interval for it. For a rate near
  80%, the interval reaches about 2.5 points to each side with 1,000 studies and 0.8 points with 10,000. The interval
  says nothing about whether your assumptions are right. [Morris and others (2019)](https://doi.org/10.1002/sim.8086)
  give wider advice on simulation studies.
- **Compare plans with the same seed.** Each study has random numbers of its own, which depend on the seed, the size
  and the number of the study. Other sizes and the number of workers change nothing. Reusing the same draws can reduce
  the random error of the difference when the two plans tend to succeed on the same data. Use another seed to check a
  result independently.
- **Compare two analyses with one run each.** Give both runs the same seed, the same sizes and the same `generate`. They
  then analyze the same data, and each report counts its own failures. If one run did both analyses, a study in which one
  of them failed would have no result for the other either. Do not catch the exception and return null instead. The
  study then counts as completed, so `Missing` stays the same and the rate has no bounds. The goal also gets the null. A
  goal such as `result => result is { PValue: <= 0.05 }` counts it as a miss, and one that does not expect it can throw.
- **Let each analysis use one worker.** Several threads call `generate` and `analyze` at the same time, so neither may
  change anything that the calls share. If the analysis itself needs random numbers, as a bootstrap or a Bayesian
  sampler does, give it `study.AnalysisSeed`. Return only what your goals need, because the report keeps every result.
- **Plan a Bayesian study in the same way.** A goal can be a high enough probability of a gain. The
  [StudyPlanning sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/StudyPlanning/README.md)
  shows how, and keeps what you expect apart from the prior of the analysis.

A rate can write itself. In the loop above, `Console.WriteLine(power)` would print `66.5% (65.6 to 67.5)` for the first
size. You can also put a rate in a
[table](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#make-a-table-from-your-own-rows) without
a format of your own:

```csharp
using Axiotypic.Content;

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(reports,
    new("In each group", report => report.Size),
    new("Power", report => report.GetRate(result => result.PValue <= 0.05)));

// In each group  Power
// -------------  --------------------
//            80  66.5% (65.6 to 67.5)
//           100  76.1% (75.2 to 76.9)
//           120  82.4% (81.7 to 83.2)
```

```fsharp
open Axiotypic.Content

use page = new ConsoleContentWriter(Console.Out)
page.WriteTable(
    reports,
    ContentColumn("In each group", _.Size),
    ContentColumn("Power", _.GetRate(fun result -> result.PValue <= 0.05))
)
```

#### Studies without a result

If data generation or analysis fails, `Outcomes` keeps the exception and the other studies continue.
`OutOfMemoryException` ends the run. The simulation never retries with different random numbers. Leaving out
difficult data sets could make a plan look better than it is. For the same reason, `Rate` is NaN if any study has
no result. Report the range instead.

```csharp
SimulatedRate rate = reports[0].GetRate(result => result.PValue <= 0.05);
if (rate.Missing > 0)
{
    Console.WriteLine($"{rate.Missing} of {rate.Studies} studies have no result. "
        + $"The power in this run is between {rate.LowestRate:P1} and {rate.HighestRate:P1}.");
}
```

`LowestRate` counts every missing study as a miss, and `HighestRate` counts each one as a success. `Lower` and `Upper` then
allow for both the missing studies and the random error. An analysis that returns a p-value of NaN has not failed. It
only misses the goal. Throw an exception in `analyze` if such a result should count as missing. For a Bayesian fit,
`fit.CheckSampling().ThrowIfFailed()` does so if the fit does not pass its checks.

In a table, a rate with missing studies shows both ends, such as `62.0-62.5% (55.1 to 68.9)`.

If a goal depends on the true effect, give that part as a second function. This is the probability of success for a
report whose studies have different gains:

```csharp
SimulatedRate success = report.GetRate(result => result.PValue <= 0.05 && result.Statistic > 0, truth: gain => gain > 0);
```

```fsharp
let success =
    report.GetRate((fun result -> result.PValue <= 0.05 && result.Statistic > 0.0), truth = fun gain -> gain > 0.0)
```

A study without a gain cannot claim one that is there, whatever its result would have been. `GetRate` can see this from
the second function, so it does not count such a study as missing. A single goal can also compare the result with the true
effect, as in `GetRate((result, gain) => Math.Abs(result.Estimate - gain) < 2)`. Every study without a result then counts
as missing.

The report does not keep the data. To look into a failure, make the data again from the same random numbers. `generate`
is the function that you gave to `Run`:

```csharp
var report = reports[0];
var failed = report.Outcomes.First(outcome => outcome.Status == StudyStatus.Failed);
var random = PhiloxStreams.Create(report.Seed, report.Streams.Operation, report.Size, failed.Study.Index);
random.NextUInt64(); // The seed of the analysis comes first. It is also in failed.Study.AnalysisSeed.
var (data, gain) = generate(report.Size, random);
```

```fsharp
let report = reports[0]
let failed = report.Outcomes |> Seq.find (fun outcome -> outcome.Status = StudyStatus.Failed)
let random = PhiloxStreams.Create(report.Seed, report.Streams.Operation, report.Size, failed.Study.Index)
random.NextUInt64() |> ignore // The seed of the analysis comes first. It is also in failed.Study.AnalysisSeed.
let study = generate report.Size random
```

With that seed, the analysis does what it did in the run. You can also give a Bayesian fit another seed or more draws, to
see whether the data or the draws caused the failure. The study still counts as failed in the plan.

If you cancel the token, `Run` returns the studies that finished and does not throw. The others count as missing. Pass a
fresh `StudySimulationProgress` to follow a long run from another thread.

#### Save the studies

A long simulation is worth keeping. `StudySimulation.Save` writes the reports to a file, with the numbers that you name.
Another program, in C# or F#, can then ask about a new goal without running a study again.

```csharp
using (var file = File.Create("lesson.studies"))
{
    StudySimulation.Save(file, reports,
        [
            new("p", result => result.PValue),
            new("lower", result => result.GetConfidenceInterval().Lower),
            new("upper", result => result.GetConfidenceInterval().Upper),
        ],
        new Dictionary<string, string> { ["analysis"] = "Welch's t-test", ["claim"] = "p <= 0.05" });
}

using var saved = File.OpenRead("lesson.studies");
SavedStudies studies = StudySimulation.Load(saved);
SimulatedRate narrow = studies.Reports[0].GetRate(result => result["upper"] - result["lower"] <= 8);
```

```fsharp
open System.IO

let lower (result: TTestResult) =
    let struct (lower, _) = result.GetConfidenceInterval()
    lower

let upper (result: TTestResult) =
    let struct (_, upper) = result.GetConfidenceInterval()
    upper

let save () =
    use file = File.Create "lesson.studies"

    let values = [|
        StudyValue("p", fun (result: TTestResult) -> result.PValue)
        StudyValue("lower", lower)
        StudyValue("upper", upper)
    |]

    StudySimulation.Save(file, reports, values, readOnlyDict [ "analysis", "Welch's t-test"; "claim", "p <= 0.05" ])

save ()
let studies = using (File.OpenRead "lesson.studies") (fun file -> StudySimulation.Load file)
let narrow = studies.Reports[0].GetRate(fun result -> result["upper"] - result["lower"] <= 8.0)
```

- **Every study is in the file**, with those that failed, were canceled or never started. A rate has the same bounds
  after a load. `Outcomes` still has the number and the analysis seed of each study, so you can make the data of a
  failed one again as above.
- **Choose the numbers with care.** You can later ask only about the numbers that you saved. Save true or false as 1 or
  0.
- **Write down the rest in the settings.** The file has no code. Say how you made the data, which model and rule for a
  claim you used, and which version of your program ran. Decide on these before the run, or a reader cannot tell a plan
  from a choice that the results suggested.
- **The reason for a failure is the name of the exception.** Its message can hold data of yours, so pass
  `includeFailureMessages: true` only if you want to share it.
- **Use another seed to add studies.** You can save the reports of several runs together. `Save` refuses two with the
  same size and seed, because they used the same random numbers, and so does `Load`. For two analyses of the same data,
  which share a seed on purpose, save two files. To compare reports from different files, `Streams.Intersect` says
  whether they share random numbers.
- **A second attempt does not replace the first.** If you analyze a failed study again with another seed, report that
  separately. The failed study stays in the count.

The [SavedPower sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/samples/SavedPower/README.md)
is a whole program. The
[format](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-simulated-studies)
describes the file.

### Check the analysis with simulated studies

Power says how often a study finds an effect. The same simulated studies can also show how good the analysis is, because
you know the true effect behind each one. This example uses the report for 80 pupils in each group from above.

```csharp
var smallest = reports[0];
bool IsClaim(TTestResult result) => result.PValue <= 0.05;

SimulatedMean bias = smallest.GetBias(result => result.Estimate);
// 0.03 points, from −0.01 to 0.07.
SimulatedRate coverage = smallest.GetCoverage(result => result.GetConfidenceInterval());
// 94.9%, from 94.5% to 95.3%.
SimulatedMean width = smallest.GetMeanWidth(result => result.GetConfidenceInterval());
// 8.26 points.
SimulatedRate wrongSign = smallest.GetWrongSignRate(result => result.Estimate, IsClaim);
// None of 6,655 claims.
SimulatedMean exaggeration = smallest.GetExaggeration(result => result.Estimate, IsClaim);
// 1.23 times the true effect.
```

```fsharp
let smallest = reports[0]
let isClaim (result: TTestResult) = result.PValue <= 0.05

let bias = smallest.GetBias(fun result -> result.Estimate)
let coverage = smallest.GetCoverage(fun result -> result.GetConfidenceInterval())
let width = smallest.GetMeanWidth(fun result -> result.GetConfidenceInterval())
let wrongSign = smallest.GetWrongSignRate((fun result -> result.Estimate), isClaim)
let exaggeration = smallest.GetExaggeration((fun result -> result.Estimate), isClaim)
```

| Method | Question |
| --- | --- |
| `GetBias(estimate)` | Is the estimate right on average, or does it tend to be too high or too low? |
| `GetCoverage(interval)` | How often does the interval contain the true effect? |
| `GetMeanWidth(interval)` | How wide is the interval on average? |
| `GetWrongSignRate(estimate, claim)` | If a study claims an effect, how often does the estimate have the wrong sign? |
| `GetExaggeration(estimate, claim)` | If a study claims an effect, how many times the true effect is the estimate on average? |

You say what counts as a claim. The last two methods look only at the studies that make one, as [the exact
calculation](#what-a-small-study-can-get-wrong) does. Each result has an interval for the random error of the simulation.

- **Compare the coverage with the level of the interval.** A 95% interval should contain the true effect in 95% of the
  studies. Suppose that half of the pupils leave the new lesson. The smaller group is then also the one that varies
  more. If the t-test assumes equal variances, its 95% interval contains the true effect in only about 91% of the
  studies. The default, Welch's test, keeps about 95%.
- **Use one effect for the exaggeration.** It is a multiple of the true effect, so `GetExaggeration` throws an exception
  if the studies have different ones. The other methods allow different effects.
- **An effect of zero has no sign.** A claim is then a false positive. The wrong-sign rate leaves such studies out, and
  the exaggeration is NaN. `GetRate((result, truth) => IsClaim(result) && truth == 0)` counts the false positives.
- **Missing studies leave no average.** A missing study could have had any estimate, so the bias, the width and the
  exaggeration are NaN if any study has no result. The two rates have bounds, as above.

## Simple linear regression

`LinearRegression.Fit(x, y)` fits a straight line by least squares, as SciPy's `linregress` does. By default it
chooses the slope and intercept to minimize the sum of squared vertical distances from points to the line. Supply two
spans or two series with one response in `y` for each predictor value in `x`. The element types can differ.

```csharp
using Axiotypic.Statistics;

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

Rounding the slope can create or hide small residuals and distort a small intercept when both samples are far from
zero. Subtracting a small mean from large values can also hide a weak association. In these cases, or when scaling
would lose a small value, the fit can use exact integer sums and products before converting the results to `double`.
This costs extra time and memory. The sums read integers, decimals and binary floating-point values exactly. They
round a fractional number type of your own to `double` first, which can merge close values.

Values such as those of a `BigInteger` or a `Decimal128` can be too large for a `double`. A fit with an intercept
still works if the distances between them fit in one, and also uses exact sums. A line through zero needs the values
themselves, so its slope and statistics are NaN.

The exact sums of such values cannot read a number type of your own that holds fractions or does not convert to
`BigInteger`. A straight line can then show a little scatter. The intercept is NaN if every value of a sample is too
large for a `double`.

If an estimate is itself too large for a `double`, it is infinite. The end of its confidence interval nearer zero is
then NaN, because it may still fit, unless the standard error is too small to matter.

## Multiple linear regression

`MultipleLinearRegression.Fit` takes just the predictors and adds an intercept by default. Each row is one observation.
A response can be a span or a rank-one tensor. Use `MultipleLinearRegression.FitPredictor` for prediction alone. It
keeps the coefficients and scaling information and skips the per-observation diagnostics and coefficient covariance.

```csharp
using Axiotypic.Statistics;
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
and the F statistic and its p-value are NaN. This can happen when columns are nearly dependent or a fit is nearly
perfect. A line that fits exactly with representable coefficients has zero residual error when there are residual
degrees of freedom. For a steep trend over a predictor far from zero, such as Unix time, the solver can store each
coefficient as two numbers to keep more digits.
[Least squares](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Least-squares.md) has the details.

The QR solver and regression require a nonempty finite design with full numerical column rank and at least
as many observations as coefficients. A saturated regression gives NaN for standard errors,
tests and intervals. Inference assumes independent normal errors of equal variance.

## Shapiro–Wilk test

`ShapiroWilkTest.Normality(sample)` tests whether independent observations could come from a normal population.
A small p-value is evidence against normality. The input span or series stays in its original order.

```csharp
using Axiotypic.Statistics;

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

## Compare two whole distributions

`TTest.TwoSample` compares two means. `KolmogorovSmirnovTest.TwoSample` also detects a difference in spread or shape. For
any value, each sample has a share of its observations at or below it. The test finds where the two shares differ most.

```csharp
using Axiotypic.Statistics;

double[] before = [12, 15, 11, 18, 14, 13];
double[] after = [16, 21, 19, 14, 22, 20, 17];

var gap = KolmogorovSmirnovTest.TwoSample(before, after);
var size = gap.Statistic;  // 0.690
var where = gap.Location;  // 15
var sign = gap.Sign;       // 1
var chance = gap.PValue;   // 0.0676
var method = gap.Method;   // Exact

// Is the share of the first sample larger somewhere?
var smaller = KolmogorovSmirnovTest.TwoSample(before, after, AlternativeHypothesis.Greater).PValue; // 0.0338
```

```fsharp
open System
open Axiotypic.Statistics

let before = [| 12.; 15.; 11.; 18.; 14.; 13. |]
let after = [| 16.; 21.; 19.; 14.; 22.; 20.; 17. |]

let gap = KolmogorovSmirnovTest.TwoSample(ReadOnlySpan before, ReadOnlySpan after)
let size, where, sign = gap.Statistic, gap.Location, gap.Sign // 0.690, 15 and 1
let chance = gap.PValue                                       // 0.0676

let smaller =
    KolmogorovSmirnovTest.TwoSample(ReadOnlySpan before, ReadOnlySpan after, AlternativeHypothesis.Greater).PValue // 0.0338
```

At 15, five of the six values before and one of the seven after are at or below. The sign is 1 because the first sample
has the larger share. If several gaps are equally large, `Location` is the smallest value at which one occurs.

- **One-sided tests.** `Greater` looks for some value with a larger share of the first sample at or below it, and `Less`
  for one with a larger share of the second. SciPy and R use the same names. Moving a whole population to smaller values
  makes its share larger, so `TTest` uses the names the other way round.
- **What a small one-sided p-value means.** It does not show that the first sample tends to have smaller values. If one
  sample holds 1 to 10 and 31 to 40, and the other 11 to 30, both have a mean of 20.5. Half of the first lies below all
  of the second and half above, so `Greater` and `Less` both give 0.0061.
- **Ties.** The exact p-value supposes that every way to share out the observed values between the samples is equally
  likely. So it is right for rounded or discrete values too. SciPy's exact p-value ignores ties, and can be much larger.
- **Exact or approximate.** `PValueMethod.Automatic` is exact if the product of the sample sizes is at most 100 million,
  as for two samples of 10,000. Larger samples use Smirnov's approximation. `PValueMethod.Exact` has no limit. Its time
  grows at most with that product. `Method` says which one you got.
- **Error of the approximation.** It is usually too large. The figures here are the largest errors found, and not
  limits. With at least 10,000 values in each sample, it was up to 3% too large where the exact p-value is near 0.05,
  and up to 5% where that is near 0.001. If one sample is small, the approximation is poor however large the other is.
  With 10 values against a million, it was up to 1.5 times an exact p-value near 0.05 and 2.5 times one near 0.001. Use
  `Exact` then. Ties make the approximation larger still, so check `HasTies`.
- **Input.** Values can be infinite, because only their order matters. An empty sample or a missing value throws
  `NumericsArgumentException`.

## Survival curves

How long do people go without a relapse, if the study ended before everyone had one? Leaving out the others, or counting
their last visit as a relapse, makes the time look too short. `SurvivalCurve.KaplanMeier` counts each person as at risk
until their last visit and no longer. Give it each person's time, and whether the event happened then. `false` means that
the person was last seen at that time without one.

```csharp
using Axiotypic.Statistics;

int[] weeks = [6, 7, 10, 13, 16, 22];
bool[] relapsed = [true, true, false, true, false, false];

var curve = SurvivalCurve.KaplanMeier(weeks, relapsed);
var past = curve.SurvivalProbability(12); // 0.667, the chance of going past week 12
var median = curve.Median;                // 13
for (var i = 0; i < curve.Times.Length; i++)
{
    Console.WriteLine($"{curve.Times[i]} {curve.AtRisk[i]} {curve.Events[i]} {curve.Probabilities[i]:F3} {curve.StandardErrors[i]:F3}");
}

// 6 6 1 0.833 0.152
// 7 5 1 0.667 0.192
// 13 3 1 0.444 0.222
```

```fsharp
open System
open Axiotypic.Statistics

let weeks = [| 6; 7; 10; 13; 16; 22 |]
let relapsed = [| true; true; false; true; false; false |]

let curve = SurvivalCurve.KaplanMeier(ReadOnlySpan weeks, ReadOnlySpan relapsed)
let past = curve.SurvivalProbability 12. // 0.667
let median = curve.Median                // 13
```

- **Same time.** Someone last seen at the time of an event was still at risk then.
- **Standard errors.** These use Greenwood's formula. Once the curve reaches zero, nobody is left and the formula divides
  by zero, so the error is NaN. Zero would wrongly suggest that the estimate is certain.
- **Median.** This is the first time at which the curve is below one half. If the curve is exactly one half from one event
  until the next, it is the middle of the two times, as in R. So it equals `Stats.Median` if everyone had an event. It is
  NaN if the curve never falls to one half.
- **After the last time.** `SurvivalProbability` gives NaN for a time after `LastTime`, because nobody was followed for
  so long. If the curve has reached zero, it stays there.
- **People who leave early.** The curve assumes that they have the same prospects as those who stay. If people leave
  because they feel worse, it is too high.
- **Input.** Times start from zero for each person. A negative, missing or infinite time throws
  `NumericsArgumentException`. The method has no form for an event known only to lie between two visits, or for people who
  join after time zero.

### Compare survival between groups

`LogRankTest.IndependentSamples` tests whether groups have the same rate of events at every time. Give it one more column
with the group of each person, such as a name or a number.

```csharp
using Axiotypic.Statistics;

int[] weeks = [6, 7, 10, 13, 16, 22, 1, 3, 5, 8, 11, 12];
bool[] relapsed = [true, true, false, true, false, false, true, true, true, true, true, false];
string[] arms = ["new", "new", "new", "new", "new", "new", "old", "old", "old", "old", "old", "old"];

var test = LogRankTest.IndependentSamples(weeks, relapsed, arms);
var statistic = test.Statistic;      // 2.65
var degrees = test.DegreesOfFreedom; // 1
var chance = test.PValue;            // 0.104
```

```fsharp
open System
open Axiotypic.Statistics

let weeks = [| 6; 7; 10; 13; 16; 22; 1; 3; 5; 8; 11; 12 |]
let relapsed = [| true; true; false; true; false; false; true; true; true; true; true; false |]
let arms = [| yield! Array.replicate 6 "new"; yield! Array.replicate 6 "old" |]

let test = LogRankTest.IndependentSamples(ReadOnlySpan weeks, ReadOnlySpan relapsed, ReadOnlySpan arms)
let chance = test.PValue // 0.104
```

At each event time, the test compares the events in each group with the number expected if all the people still at risk
shared one rate. It adds up the differences with
[`StratifiedTable.GeneralAssociation`](#paired-observations-and-strata).

- **What a small p-value means.** It is evidence that the rates differ at some time. The test does not say which groups
  differ or by how much, so compare their curves too.
- **Curves that cross.** An early difference can cancel a later one in the other direction. A large p-value then does not
  show that the groups are alike.
- **Few events.** The p-value comes from a chi-squared approximation, which can be poor if there are few events. The number
  of people does not help if few of them had one.
- **NaN.** The result is NaN if there are no events, or if a group has nobody left at the first one. Leave such a group
  out. It is also NaN if everyone still at risk has the first event at once.
- **Missing groups.** A group that is null, NA or NaN throws `NumericsArgumentException`, so leave such people out. They
  are not a group of their own.

## Tests of an even spread

For a correct continuous predictive distribution, probability integral transform (PIT) values are uniform between 0
and 1. The PIT value is the probability the model assigned to a value at or below the observation. For independent
draws from a common distribution, the ranks of each sample among all the draws also spread evenly.

| Values | Call | Dependence |
| --- | --- | --- |
| PIT values, including leave-one-out ones | `UniformityTest.PitValues` | Dependence can make the test reject too often or too seldom. See the examples below. |
| Ranks of two or more chains or other samples | `RankBand` | The band accounts for dependence between ranks. The draws themselves should be independent. |

### PIT values

```csharp
using Axiotypic.Statistics;

double[] pit = [0.42, 0.003, 0.88, 0.991, 0.17, 0.996, 0.65, 0.008];
var test = UniformityTest.PitValues(pit);
var p = test.PValue;                     // 0.0142
var contributions = test.Contributions;  // -5.50, -3.04, -4.58, 21.44, -5.20, -3.66, -5.50, 28.46
```

```fsharp
open Axiotypic.Statistics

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
using Axiotypic.Statistics;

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
open Axiotypic.Statistics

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
