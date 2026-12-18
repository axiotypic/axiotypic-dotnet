# Axiotypic.Numerics

`Sequence` accepts `IEnumerable<T>` inputs, `SpanPrimitives` accepts spans and `SeriesPrimitives`
accepts series.

`SpanPrimitives` provides statistics, checked sums and element-wise equality by operator. It writes
to a caller's span or returns a scalar. Median and quantiles rent scratch buffers and mode builds
a frequency table. For element-wise maths over spans, call `TensorPrimitives` directly.

`SeriesPrimitives` adds the series forms of those statistics, and element-wise operations that
allocate a new series for the result, carry the name across and drop categories and value labels.
`Sum`, `Max` and `Min` call `TensorPrimitives`. Integer sums can wrap, and NaN propagates
through both extrema. Use `SumChecked` to detect integer overflow. To write into an
existing buffer or to work in place, call `TensorPrimitives` with `AsSpan()` and `AsReadOnlySpan()`.
Choose the result type explicitly when the input's type cannot represent the calculation, such as
`Sequence.Variance<int, double>(values)`. Input conversions use `CreateChecked`. An integer
result truncates fractional division.

## Mode and variance

Mode requires at least one value. A missing value makes the mode missing too. For example,
the mode of 1, 2, 2 and NaN is NaN. A missing value is one that
the element type reports as `IsNaN`, which covers floating NaN and the NA of `NaInt<T>` and `NaFloat<T>`.
`NaValue<T>` is not a numeric type, so it has no mode here. Other values are compared with
`EqualityComparer<T>.Default`. For tied final frequencies, the first value to reach that frequency wins.
The result is converted only after the mode is chosen. The input is read at most once, stopping at the
first missing value, and the count map uses memory proportional to its distinct values.

Sample variance requires at least two values and divides the sum of squared deviations by `n - 1`.
Population variance requires at least one value and divides by `n`. Both use a supplied mean as the
centre, reuse available spans and materialize other input sequences once. Mean and
variance use checked arithmetic, so choose an integer type wide enough for intermediate sums,
differences and squares. IEEE NaN and infinity follow the arithmetic of the selected result type.

A mean, variance or standard deviation with a `double`, `float` or `Half` result, or the NA form of one, is
computed in `double`. The arithmetic mean of finite values stays finite in `double` even when their sum overflows.
Variance and standard deviation preserve differences between neighbouring large integers, including when you
supply the mean for variance. The variance itself can still overflow or round to zero.
Geometric and harmonic means with a `Half` or `float` result also accumulate in `double`.

An integer or `decimal` result cannot hold NaN or NA. Mode, mean, median, variance, harmonic mean and
checked sum then throw `OverflowException` with a message that says the input contains a missing value.
A number outside the result type's range throws the same exception with its own overflow message. If an
input has both faults, the message names the one reached first.
Choose a result type such as `double` or `NaInt<T>` to get a missing result instead.

## Floating-point summation

The floating-point `SumChecked` overloads accept four `SummationCompensation` values.

| Method | Evaluation |
| --- | --- |
| `None` | Tensor sum for a span of the result type, otherwise left to right |
| `Pairwise` | Adjacent equal-sized blocks merge into a binary tree. Remaining blocks combine largest first |
| `KahanBabushka` | A running sum with Kahan's subtraction correction |
| `KahanBabushkaNeumaier` | A running sum and Neumaier's correction for larger addends |

Compensated sums use the same order for span and sequence inputs. The streaming pairwise method retains at most
64 partial sums. Empty inputs return zero. NaN propagates. A lone infinity keeps its sign, and
opposite infinities produce NaN. IEEE overflow remains infinity. An unknown method is rejected
even for empty input.

## Quantiles

`Quantile` takes one probability from 0 to 1. `Quantiles` takes several, or divides the data into equal
intervals and returns the cut points. `QuantileMethod` names the nine methods of Hyndman and Fan as NumPy
does. The default is `Linear`, which is also the default in NumPy and R.

Positions outside the sample take its smallest or largest value. They are not extrapolated. A singleton
repeats its value at each cut point. A missing value makes every quantile NaN. Name the result type for an
integer or NA input, as in `series.Quantile<NaInt<int>, double>(0.9)`.

## Skewness, kurtosis and Describe

`Skewness` and `Kurtosis` are the sample forms, as `Variance` is. They need at least three and four values.
`PopulationSkewness` and `PopulationKurtosis` are the uncorrected forms, which SciPy returns by default.
Kurtosis is excess kurtosis, so a normal distribution has a kurtosis of zero. Data whose values are all the
same has neither, and gives NaN.

`Describe` returns the count, mean, sample standard deviation, extrema, quartiles, skewness and kurtosis. A
statistic that needs more values than the sample has is NaN. A missing value makes every statistic except the
count NaN.

## Correlation

`PearsonCorrelation` measures how close pairs lie to a straight line, and `SpearmanCorrelation` how
consistently one value rises with the other. Equal values share the mean of their ranks. Both need at least
two pairs. A missing value on either side, or a side whose values are all the same, gives NaN. To correlate
two element types, name them and the result: `ages.PearsonCorrelation<int, double, double>(scores)`.

## Distributions

`NormalDistribution`, `StudentTDistribution`, `ChiSquaredDistribution` and `FDistribution` calculate in `double`.
Degrees of freedom can be fractions, from 0.01 to 1e15.

| Method | SciPy name | Result |
| --- | --- | --- |
| `Density(x)` | `pdf` | The probability density at `x` |
| `CumulativeProbability(x)` | `cdf` | The probability of a value up to `x` |
| `UpperProbability(x)` | `sf` | The probability of a value above `x` |
| `Quantile(p)` | `ppf` | The value with probability `p` below it |
| `UpperQuantile(p)` | `isf` | The value with probability `p` above it |

```csharp
var t = new StudentTDistribution(degreesOfFreedom: 24);
var pValue = 2 * t.UpperProbability(Math.Abs(statistic)); // Two-sided.
var critical = t.UpperQuantile(0.025);                    // 2.0639 for a 95% interval.
```

For a small probability in the upper tail use the upper methods. `1 - CumulativeProbability(x)` loses digits, and
is zero once the probability is below about 1e-16. NaN gives NaN, and a probability outside 0 to 1 throws
`ArgumentOutOfRangeException`. A quantile too close to zero for a normal `double`, or too large for one, can be zero
or infinite. These few exist only for very small degrees of freedom or probabilities.

Compared with exact values, the normal distribution is right to within two units in the 16th digit. For the others,
the largest relative error found is about 2e-14 for probabilities from 1e-8 and at least one degree of freedom. It
reaches 2e-13 for a probability of 1e-300 or less than one degree of freedom. These checks go up to a million degrees
of freedom, or 1e9 for t.

## Hypothesis tests

`TTest` and `ChiSquaredTest` accept spans and series of any number type, and calculate in `double`. `Independence`
takes its table as a `NumericMatrix<T>` or `ReadOnlyNumericMatrix<T>`.

| Method | SciPy name | Question |
| --- | --- | --- |
| `TTest.OneSample(sample, mean)` | `ttest_1samp` | Is the population's mean this value? |
| `TTest.Paired(x, y)` | `ttest_rel` | Is the mean difference between pairs zero? |
| `TTest.TwoSample(x, y)` | `ttest_ind` with `equal_var=False` | Do two populations have the same mean? |
| `ChiSquaredTest.GoodnessOfFit(observed, expected)` | `chisquare` | Do counts fit a distribution? |
| `ChiSquaredTest.Independence(table)` | `chi2_contingency` | Are the rows and columns of a table independent? |

```csharp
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

The chi-squared tests take counts. Without expected counts, `GoodnessOfFit` tests whether every category is equally
likely. `Independence` applies Yates's correction to a table of two rows and two columns, as SciPy and R do, unless
`continuityCorrection` is `false`. A row or column of zeros gives NaN, so leave it out. The p-values are
approximations, so check `SmallestExpectedCount`. A common rule is that it should be at least five.

## Resampling

`Resampler.Resample` groups observations into calendar periods, with weeks starting on Sunday.
Supply one timestamp per value in nondecreasing order. Equal times retain their input order.
`DateTimeOffset` and `DateTime64` use UTC periods. `DateTime` uses the supplied wall-clock times.
The result has `period` and `value` columns and skips periods that contain no observations.
Values keep their type, and the mean of a period is the one that `SpanPrimitives.Mean` gives. An integer mean
drops its fraction, so resample `double` values to keep it.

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
category the highest, and removing a category moves the higher ones down. A collection expression and the other
constructors give an unordered set, as before. A set or view made over an ordered category set, of this library or
another, shares its order.

`CategoryMin`, `CategoryMax`, `CategoryMedian` and `CategoryQuantile` need ordered categories. A quantile is the
lowest category whose cumulative share of the elements reaches the probability, which is `QuantileMethod.InvertedCdf`
applied to the positions. The result is always a category: the median of an even-sized sample is the lower of its two
middle categories, where the numeric `Median` of the codes 10 and 50 would be 30. Recoding the categories in the
same order gives the same answers. One missing element makes each of these statistics missing, and an empty series
throws `EmptySequenceException`.

`CategoryCodes` gives the position of each element's category, and NA for a missing element. `CategoryCounts` counts
the elements in the order the set lists its categories. It skips missing elements unless an unordered set
explicitly lists the missing value. Even if a comparer treats NaN as equal to zero, NaN has no rank
and does not count towards zero. Counts and copies preserve the comparers of the built-in hash,
frozen and sorted sets, including immutable sets. A sorted set's iteration order does not make it ordinal.
`Median`, `Quantile` and the other numeric statistics ignore categories.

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

The comparer must agree with the set and work independently of its contents. Copies share the comparer
and store their own categories. Series views and copies retain ordering and comparer rules even
when the category set is empty. Ordered copies keep their positions. A copy fails if the supplied
comparer would merge distinct categories. Without a supplied or recognised comparer, a copy uses
default equality and may reject values the original set accepted.

## Series storage

A series holds one of the 38 element types that `SeriesDataType` tags. The `IEquatable<T>` constraint
cannot name them, so generic code checks `Series<T>.IsSupported`. Every creation path throws
`ArgumentException` for any other type before it allocates or copies.

Constructors, `Create` and implicit conversions wrap an array or `Memory<T>`. A span, collection
expression, length, scalar or JSON input gives the series its own array. `AsReadOnly`, all slices
and the `With` methods share element storage. For a slice, `copy: true` copies only categories and
value labels. Use `ToSeries` or `ToArray` for an independent copy of the elements. Writes through
shared storage bypass the indexer's category check and remain visible to read-only views.

Equality compares the name and the elements. The hash uses only the element type and the length, so a
series used as a key stays findable after its name or elements change.

## JSON

A data frame stores its columns in `col`. A collection stores its frames in `frames`. Both have an
optional `name`. Mutable frames assign positional names to unnamed columns. Read-only frames
preserve unnamed columns, including inside a collection.

A categorical series stores its category set in `cat`, with the `d` data-type tag, the `l` length and the `v`
values. An ordered set also has `"ord": true` and lists `v` from the lowest category to the highest. An unordered
set omits `ord`, so its payload is unchanged, and a reader also accepts `"ord": false`. A payload that marks a set
as ordered and lists a missing value fails with `JsonException`. Readers older than `ord` reject the property, so
they refuse an ordinal series instead of reading it as unordered. JSON does not store custom comparers.
For a round trip, use categories and elements that also match under default equality.

The type-erased mutable and read-only value-label converters read the embedded `d` data-type tag,
`l` length and `v` label-to-value object. The tag and length precede values. Empty collections may omit
`v`. Each metadata property may occur only once. Both reflected and source-generated options support
the same JSON types. Read-only label collections are snapshots.

Every reader rejects a number outside the declared type's range with `JsonException`. For a
whole-number type it also rejects a number with a fractional part. A whole number written as `1.0` or
`1e3` is accepted and is read from its digits, so none is rounded away. A floating-point type takes
the nearest value it can hold, which must be finite. For example, `1e39` is out of range for `float32`, and an
infinity is written as the string `"Infinity"`.
The series writer throws `JsonException` for a null in a `string` series, where `NaValue<string>` is
the type for missing text, and for a lone surrogate in a `char` series, which JSON cannot carry.

A data point writes a coordinate that is NaN or infinite as `"NaN"`, `"Infinity"` or `"-Infinity"`,
and reads exactly those three back, when the serializer options allow named floating-point literals.
Under strict number handling both directions fail with `JsonException`. The coordinate type is asked
what it holds, so a point of `NaFloat<T>` behaves like one of `T` and writes NA as `"NaN"`.

A series can hold `Int128`, `UInt128` and their `NaInt<T>` forms, but JSON excludes them.
Writing one throws `NotSupportedException`, and a payload naming one of their tags fails with
`JsonException`.

Each series, category set and label collection can contain up to 1,048,576 entries. A declared length
must match the number of entries. The readers reject duplicate metadata properties, duplicate categories,
repeated label names or label values, and nested elements with `JsonException`. Series elements may repeat.
Frame columns may share a name. Lookup by name returns the first match.
