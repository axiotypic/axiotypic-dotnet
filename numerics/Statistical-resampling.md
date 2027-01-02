# Statistical resampling

Use `Bootstrap` to estimate uncertainty by sampling with replacement, `Jackknife` to measure the
effect of leaving each observation out and `PermutationTest` to test whether labels are exchangeable.
For time buckets such as monthly means, see the [time-series resampler](src/Axiotypic.DataFrames/README.md#resampling).

## Bootstrap confidence intervals

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Numerics.RandomNumbers;

double[] sample = [3, 1, -5, 3, 12, 2, 9, 17, 39];
var interval = Bootstrap.ConfidenceInterval(
    sample, Stats.Mean, iterations: 1_999, rng: new Pcg64Dxsm(811),
    level: 0.95, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated);
// Estimate 9, standard error about 3.9583, limits about 3.3333 and 20.8044.

var medians = Bootstrap.Replicates(
    sample, x => x.Median(), iterations: 1_999, rng: new Pcg64Dxsm(811));
```

Each replicate draws as many observations as the original nonempty sample, independently and
uniformly with replacement. Use independent observations as the units of resampling. For paired
data, a single observation can be a pair. `Bootstrap.Mean` returns just the means.
`Replicates` returns the estimates in draw order. Zero iterations return an empty array.

`ConfidenceInterval` requires at least two replicates. It reports the original statistic, the sample standard deviation
of the replicates, limits, confidence level, alternative, method and iteration count. The level must be strictly between
zero and one and defaults to 0.95. All methods interpolate quantiles linearly.

| `BootstrapIntervalMethod` | How the limits are obtained |
| --- | --- |
| `Percentile` (default) | Take the central fraction of the bootstrap distribution given by the level. |
| `Basic` | Reflect the percentile limits about the observed statistic and reverse their order. |
| `BiasCorrectedAndAccelerated` (BCa) | Adjust both tail probabilities using the observed statistic's rank in the bootstrap distribution and the skewness of the leave-one-out estimates. Ties contribute half their weight to the rank. |

The default `AlternativeHypothesis.TwoSided` splits the excluded probability equally between
the two tails. Use `Greater` for a lower bound with an infinite upper limit, or `Less` for an
upper bound with a lower limit of negative infinity. For example, the following call puts the
entire 5% in the lower tail and returns a lower bound of approximately 2.8889.

```csharp
var bound = Bootstrap.ConfidenceInterval(
    sample, Stats.Mean, iterations: 1_999, rng: new Pcg64Dxsm(811),
    alternative: AlternativeHypothesis.Greater);
```

For BCa, a replicate ties with the observed statistic only if the two are exactly equal. Rounding can break such ties, so
a change of units can move the limits. The move is usually much smaller than the change from another seed.

BCa requires at least two observations and a statistic defined on samples one element shorter. Constant or nonfinite
jackknife estimates, an extreme rank of zero or one, or a singular adjustment give NaN limits. The bootstrap standard
error is still available. For a constant statistic the two-sided percentile and basic methods both return a point
interval. To compare interval methods on identical resamples, pass a fresh generator with the same seed and stream to
each call. Passing the same instance continues the stream.

When estimates are already available, reuse them without drawing a new sample. For example,
compute a percentile interval from the medians above.

```csharp
var medianInterval = Bootstrap.ConfidenceIntervalFromReplicates(sample.Median(), medians);
```

Supply at least two replicates. For BCa also supply `jackknife` with one delete-one estimate per
observation, at least two in total. Input order is preserved. A nonfinite estimate or replicate gives
NaN limits and standard error. A nonfinite delete-one estimate invalidates only the BCa limits.
[Pairs bootstrap intervals](../site/guides/regression/bootstrap-a-fit.qmd#pairs-bootstrap-intervals)
use this API for each coefficient or contrast.

### Resample neighboring observations

When observations close in time tend to move together, drawing them one at a time can give intervals that are too
narrow. Use `BlockReplicates` or `BlockConfidenceInterval` to draw consecutive observations together. Pass a
`PeriodSequence` with one period per observation, in the same order. For example, take blocks of three months.

```csharp
double[] monthly = [3, 5, 4, 8, 9, 7, 2, 1, 4, 6, 8, 5];
DateTime[] dates = [.. Enumerable.Range(0, monthly.Length).Select(i => new DateTime(2024, 1, 1).AddMonths(i))];
var periods = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
var blocks = Bootstrap.BlockConfidenceInterval<double>(
    monthly, Stats.Mean, periods, blockLength: 3, iterations: 1_999, rng: new Philox(236));
```

Each block starts at a uniformly chosen observation and wraps from the last observation to the first if needed.
The last block stops when the resample reaches the original length. Choose a positive block length that lets at
least two full blocks fit. A block of one gives the ordinary bootstrap draws. Use percentile or basic intervals.
BCa is unavailable because its jackknife omits individual observations.

## Jackknife estimates

```csharp
using Axiotypic.Statistics;

double[] sample = [2, 2, 1, 5, 3, 8, 1, 2];
var variance = Jackknife.Estimate(sample, x => x.PopulationVariance());
// Estimate 5. The bias-corrected estimate is 40 / 7.
var omitted = Jackknife.Replicates(sample, x => x.PopulationVariance());
```

For a sample of size `n >= 2`, replicate `i` omits observation `i` and preserves the order of
the others. The bias is `(n - 1) * (mean of replicates - estimate)`. Subtract it from the original
estimate to get `BiasCorrectedEstimate`. The standard error is the population standard deviation
of the replicates times `sqrt(n - 1)`. These estimates are most useful for smooth statistics.
Deleting one observation can give a misleadingly small change for statistics such as a median.

## Permutation tests

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Numerics.RandomNumbers;

double[] x = [4, 9, 1, 5];
double[] y = [2, 2, 1, 3];
static double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b) =>
    Stats.Mean(a) - Stats.Mean(b);

var rng = new Philox(292);
var independent = PermutationTest.TwoSample(x, y, Difference, iterations: 49, rng: rng);
var paired = PermutationTest.Paired(x, y, Difference, iterations: 16, rng: rng,
    alternative: AlternativeHypothesis.Greater);
var association = PermutationTest.PearsonPairings(x, y, iterations: 24, rng: rng);
```

Choose the test according to the study design.

- For independent observations, `TwoSample` exchanges labels across the combined sample while
  preserving group sizes. Use a statistic invariant to the order within each group. There are
  `choose(n + m, n)` assignments. Both groups must be nonempty.
- For paired measurements, `Paired` exchanges labels only within each pair. The two samples
  must have the same positive length. There are `2^n` assignments.
- For an association, `PearsonPairings` and `Pairings` hold the first sample fixed and permute the second sample
  across its positions. Use [`PearsonPairings`](#test-pearson-correlation) for Pearson correlation with at least two
  pairs. For other statistics, pass a callback to `Pairings`. The samples must have the same positive length.
  All `n!` pairings count, even when different assignments give the same values. This matches passing
  just the second sample to SciPy with `permutation_type="pairings"` and closing over the first.

The iteration count is a positive budget. If every assignment fits, the test enumerates all of them and uses no random
draws. Otherwise it draws assignments independently with replacement. In the example the independent test makes 49 draws
from 70 possible assignments. The paired test evaluates all 16, and the association test evaluates all 24. The result
reports `IsExact`, `Permutations`, the observed `Statistic`, the `Alternative` and the `PValue`.

Each one-sided p-value counts statistics at least as extreme in that direction. Ties count in
both tails. The randomized test adds one to both the count and the denominator to include the observed
assignment. The default two-sided p-value is twice the smaller tail probability, capped at one.

### Test Pearson correlation

To switch from `PermutationTest.Pairings(x, y, Stats.PearsonCorrelation, ...)`, call
`PermutationTest.PearsonPairings(x, y, ...)` with the same budget, generator or seed, and alternative.
The result still reports the observed Pearson coefficient in `Statistic`. The p-value can change when distinct
correlations round to the same number or rounding hides a tie.

```csharp
using Axiotypic.Statistics;

double[] x = [0, 1, 2, 3, 4, 1_000_000];
double[] y = [.. x];
var test = PermutationTest.PearsonPairings(
    x, y, iterations: 720, seed: 42UL, maxDegreeOfParallelism: 1,
    alternative: AlternativeHypothesis.Greater);
// Statistic = 1, PValue = 1/720, Permutations = 720, IsExact = true.
```

```fsharp
open System
open Axiotypic.Statistics

let x = [| 0.; 1.; 2.; 3.; 4.; 1e6 |]
let y = Array.copy x
let test =
    PermutationTest.PearsonPairings(
        ReadOnlySpan x, ReadOnlySpan y, iterations = 720,
        seed = 42UL, maxDegreeOfParallelism = 1,
        alternative = AlternativeHypothesis.Greater)
```

Only the original order gives a correlation of one. With the callback, `Pairings` counts all 120 orders that keep
the two largest observations together as ties. `PearsonPairings` compares the sums of products before rounding.
Rearranging one sample leaves both means and both sums of squared deviations unchanged. For finite, nonconstant
samples, the larger sum of products therefore gives the larger correlation.

`IsExact` tells you whether the test visited every order. With a budget of 719 the test samples orders and
`IsExact` is false. Both methods of choosing orders compare the supplied numbers exactly. A constant sample
or a nonfinite value makes both `Statistic` and `PValue` NaN. The test still completes the scheduled draws.

### Compare Pearson correlations without rounding the scores

Both samples must have the same element type. Use `int`, `long` (F# `int64`), `decimal` or `double` (F# `float`).
For other types, `PearsonPairings` throws `NotSupportedException` before starting progress or making any draws.
The test expresses integer and decimal observations in whole units before it multiplies them. The samples can use
different units because multiplying every sum of products by the same positive factor preserves the order and ties.

Suppose the readings at positions 0, 1 and 2 were 0.1, 0.3 and 0.2. You can supply them as whole tenths or as
decimals. Both give an upper p-value of 3/6. The extra zero in 0.30 leaves the value unchanged.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

var rng = new Philox(42);
var upper = AlternativeHypothesis.Greater;
int[] x = [0, 1, 2];
int[] tenths = [1, 3, 2];
var whole = PermutationTest.PearsonPairings(x, tenths, 6, rng, upper);
decimal[] positions = [0m, 1m, 2m];
decimal[] readings = [0.1m, 0.30m, 0.2m];
var measured = PermutationTest.PearsonPairings(positions, readings, 6, rng, upper);
long[] counts = [9007199254740992L, 9007199254740993L, 9007199254740994L];
var large = PermutationTest.PearsonPairings(counts, counts, 6, rng, upper);
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics

let rng = Philox 42
let upper = AlternativeHypothesis.Greater
let x = [| 0; 1; 2 |]
let tenths = [| 1; 3; 2 |]
let whole = PermutationTest.PearsonPairings(ReadOnlySpan x, ReadOnlySpan tenths, 6, rng, upper)
let positions = [| 0M; 1M; 2M |]
let readings = [| 0.1M; 0.30M; 0.2M |]
let measured = PermutationTest.PearsonPairings(ReadOnlySpan positions, ReadOnlySpan readings, 6, rng, upper)
let counts = [| 9007199254740992L; 9007199254740993L; 9007199254740994L |]
let large = PermutationTest.PearsonPairings(ReadOnlySpan counts, ReadOnlySpan counts, 6, rng, upper)
```

The nearest binary `double` values to 0.1, 0.2 and 0.3 have slightly unequal gaps. With those values the upper
p-value is 2/6. The test cannot infer which decimal places the instrument recorded. Guessing them could turn
distinct readings into ties.

The three `long` counts are consecutive integers starting at 2⁵³. Only the original order gives a correlation of
one, so `large.PValue` is 1/6. Converting the counts to `double` first merges the first two values and gives 2/6.

### Count a score in place of the statistic

`TwoSampleBy`, `PairedBy` and `PairingsBy` rearrange the samples as `TwoSample`, `Paired` and `Pairings` do, but they
count one value and show another. Pass a `score` after the `statistic`. The score decides which assignments are more
extreme, and `Statistic` in the result holds the estimate. Use a score for a value that a `double` cannot hold, such as
a large whole number or a decimal.

In this example both samples have the same mean. The groups have the same sizes in every assignment, so the difference
of the sums puts the assignments in the same order as the difference of the means. Decimals add up exactly here.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

decimal[] before = [10.1m, 10.4m, 10.2m];
decimal[] after = [10.3m, 10.1m, 10.3m];
static double MeanDifference(ReadOnlySpan<decimal> a, ReadOnlySpan<decimal> b) =>
    Stats.Mean<decimal, double>(a) - Stats.Mean<decimal, double>(b);
static decimal SumDifference(ReadOnlySpan<decimal> a, ReadOnlySpan<decimal> b)
{
    var difference = 0m;
    foreach (var value in a)
    {
        difference += value;
    }

    foreach (var value in b)
    {
        difference -= value;
    }

    return difference;
}

var rng = new Philox(42);
var upper = AlternativeHypothesis.Greater;
var groups = PermutationTest.TwoSampleBy(before, after, MeanDifference, SumDifference, 20, rng, upper);
// Statistic = 0, PValue = 12/20.
var pairs = PermutationTest.PairedBy(before, after, MeanDifference, SumDifference, 8, rng, upper);
// Statistic = 0, PValue = 5/8.
```

```fsharp
open System
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics

let before = [| 10.1M; 10.4M; 10.2M |]
let after = [| 10.3M; 10.1M; 10.3M |]
let meanDifference (a: ReadOnlySpan<decimal>) (b: ReadOnlySpan<decimal>) =
    Stats.Mean<decimal, float> a - Stats.Mean<decimal, float> b
let sumDifference (a: ReadOnlySpan<decimal>) (b: ReadOnlySpan<decimal>) =
    let mutable difference = 0M
    for value in a do
        difference <- difference + value
    for value in b do
        difference <- difference - value
    difference

let rng = Philox 42
let upper = AlternativeHypothesis.Greater
let groups =
    PermutationTest.TwoSampleBy(
        ReadOnlySpan before, ReadOnlySpan after, meanDifference, sumDifference, 20, rng, upper)
let pairs =
    PermutationTest.PairedBy(
        ReadOnlySpan before, ReadOnlySpan after, meanDifference, sumDifference, 8, rng, upper)
```

Of the 20 ways to form the groups, 8 have a larger difference than the original and 4 tie with it. With the same
numbers as `double` values, two of the ties round in opposite directions. The upper tail of `TwoSample` with the mean
callback then includes 9 larger differences and 2 ties, which gives 11/20.

For an association, an integer sum of products gives the same p-value as `PearsonPairings`.

```csharp
using System.Numerics;
using Axiotypic.Statistics;

long[] x = [0, 1, 2, 3, 4, 1_000_000];
static BigInteger Products(ReadOnlySpan<long> a, ReadOnlySpan<long> b)
{
    BigInteger sum = 0;
    for (var i = 0; i < a.Length; i++)
    {
        sum += (BigInteger)a[i] * b[i];
    }

    return sum;
}

var test = PermutationTest.PairingsBy(x, x,
    (a, b) => Stats.PearsonCorrelation<long, long, double>(a, b), Products,
    iterations: 720, seed: 42, maxDegreeOfParallelism: 2,
    alternative: AlternativeHypothesis.Greater);
// Statistic = 1, PValue = 1/720.
```

```fsharp
open System
open Axiotypic.Statistics

let x = [| 0L; 1L; 2L; 3L; 4L; 1_000_000L |]
let correlation (a: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) =
    Stats.PearsonCorrelation<int64, int64, float>(a, b)
let products (a: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) =
    let mutable sum = 0I
    for i in 0 .. a.Length - 1 do
        sum <- sum + bigint a[i] * bigint b[i]
    sum

let test =
    PermutationTest.PairingsBy(
        ReadOnlySpan x, ReadOnlySpan x, correlation, products,
        iterations = 720, seed = 42UL, maxDegreeOfParallelism = 2,
        alternative = AlternativeHypothesis.Greater)
```

In F#, define functions such as `sumDifference` and `products` at the top level of a module or script, because a nested
function cannot take spans. An inline score may need the types of its parameters, as in
`fun (a: ReadOnlySpan<int64>) (b: ReadOnlySpan<int64>) -> b[0]`.

- **Groups.** A score for `TwoSampleBy` must not depend on the order within each group, because exact enumeration visits
  each grouping once.
- **Order.** The test uses the order that the type of the score defines. To use another, pass an `IComparer<TScore>` as
  `comparer`. A type with no order of its own needs one, or the test throws `ArgumentException`. The default order of
  strings depends on the culture of the computer. For the same result everywhere, pass `StringComparer.Ordinal`.
- **Ties.** Two scores tie only if they compare as equal. There is no tolerance, so a `double` score with rounding error
  can lose ties. Prefer whole numbers or decimals.
- **Tails.** The two-sided p-value doubles the smaller tail, as in every other permutation test. If only a large score is
  evidence, as with a distance, use `AlternativeHypothesis.Greater`.
- **Undefined scores.** If any score is undefined, the p-value is NaN. The test still makes all its draws. A score is
  undefined if it is null (`None` in F#), a missing value such as `NaInt<int>.Na`, or a NaN or infinite floating-point or
  complex number. For `NaFloat<T>` and `Complex<T>`, the check for nonfinite numbers covers `double`, `float` and `Half`.
  The test does not look inside a tuple or a type of your own. For those, use a nullable score and return null. In F#,
  return an `option`, because `ValueNone` counts as an ordinary score. The estimate can be infinite without affecting
  the p-value.
- **Contradictions.** The test compares each score with the original one in both directions. If swapping them does not
  reverse the order, it throws `InvalidOperationException`. It cannot detect an order that is consistent and wrong.
- **Several workers.** The score and the comparer run on several threads at the same time, so they must not change
  anything that the calls share. The test keeps the original score, so do not return an array that a later call reuses.

### Ties with a callback

Two assignments can have the same statistic on paper, and slightly different ones after rounding, because a `double`
cannot hold a value such as 1000.2 exactly. As in SciPy, a difference of up to about 2e-14 times the absolute observed
statistic always counts as a tie. Unless both statistics are whole numbers, the test also counts differences up to 1e-10
times the smaller of that absolute value and the range of all the statistics, including the observed one. The range
matters for a statistic that is large itself, such as a sum of products.

For decimals, SciPy can miss ties and give a smaller p-value. The wider allowance suits values up to about
100,000 times their smallest step, such as 10,000.1. Four cases need care:

- For larger values, the test can miss ties, and the p-value is then too small.
- The same can happen if the observed statistic is zero on paper.
- It can also happen for a difference of very large numbers, such as 6.022e23. A `double` above about 4.5e15 is always a
  whole number, even after rounding. The wider allowance does not apply between two whole numbers.
- If both samples of an association have an outlier more than about 10,000 times the smallest step, most pairings differ
  only slightly. The test can count different statistics as ties, and the p-value is then too large, as in the
  [Pearson example](#test-pearson-correlation).

To avoid the first two, test integers. For values recorded to one decimal place, test tenths. You can also keep the
decimals and [count a `decimal` score](#count-a-score-in-place-of-the-statistic). For the third, use a larger unit, so
that the numbers are smaller.

```csharp
int[] first = [10002, 10005, 10007, 10004, 10003, 10005]; // Tenths: 1000.2, 1000.5, ...
int[] second = [10003, 10004, 10005, 10005, 10004, 10007];
var tenths = PermutationTest.TwoSample(first, second,
    (a, b) => Stats.Mean<int, double>(a) - Stats.Mean<int, double>(b),
    iterations: 924, rng: rng, alternative: AlternativeHypothesis.Greater);
// The p-value is 0.7132. The same decimals as doubles also give 0.7132 here, and 0.5866 in SciPy.
```

## Use several processor cores

To share the work among threads, pass a seed and a number of workers in place of a generator. This suits a statistic
that takes a while to compute, or a large sample.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

double[] sample = [3, 1, -5, 3, 12, 2, 9, 17, 39];
var interval = Bootstrap.ConfidenceInterval(
    sample, x => x.Median(), iterations: 1_999, seed: 811, maxDegreeOfParallelism: -1);
// Estimate 3, standard error about 4.1588, limits 1 and 17.

double[] x = [4, 9, 1, 5];
double[] y = [2, 2, 1, 3];
static double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b) =>
    Stats.Mean(a) - Stats.Mean(b);
var test = PermutationTest.TwoSample(
    x, y, Difference, iterations: 49, seed: 292, maxDegreeOfParallelism: -1);
// The p-value is 0.44, from 49 draws.
```

In F#, give the element type of the statistic.

```fsharp
open System
open Axiotypic.Statistics

let sample = [| 3.0; 1.0; -5.0; 3.0; 12.0; 2.0; 9.0; 17.0; 39.0 |]

let interval =
    Bootstrap.ConfidenceInterval(
        ReadOnlySpan sample,
        (fun x -> Stats.Median<float> x),
        iterations = 1_999,
        seed = 811UL,
        maxDegreeOfParallelism = -1
    )
```

All permutation tests accept a seed and a worker count. So do the `Bootstrap` methods `Mean`, `Replicates`,
`ConfidenceInterval`, `BlockReplicates` and `BlockConfidenceInterval`.

An F# function that passes on both a generator and a level must state the type of one of them, for example
`(rng: IRandomSource)`, or name the argument, as in `level = level`. Otherwise F# cannot choose between the two forms of
`ConfidenceInterval`, and reports error FS0041.

- **Workers.** `maxDegreeOfParallelism` is the most workers at once, or −1 for no limit. One worker stays on the calling
  thread. The number of workers never changes a result, so choose it for speed.
- **The statistic must be safe to call from several threads at the same time.** It must not change anything that the
  calls share, such as a counter or a buffer outside the function.
- **The draws differ from those of a generator with the same seed**, because each replicate has a stream of its own.
  Replicate `i` draws from `PhiloxStreams.Create(seed, RandomStreamOperation.NumericsBootstrap, job: i)`, and
  permutation `i` from the same call with `NumericsPermutation`. Use that generator to replay one replicate.
- **An exact permutation test makes no draws**, so it gives the result of the form that takes a generator. The workers
  share its assignments too, and the delete-one estimates of BCa.
- **Exceptions.** If the statistic throws, you get the exception from the lowest-numbered replicate that failed.
  Other workers may already have started later replicates. Cancellation gives an `OperationCanceledException`
  unless a call to the statistic throws.

For a cheap statistic of a small sample, a generator can be faster than one worker, because each replicate has to set up
its stream. The [measurements](benchmarks/Statistical-resampling-performance.md#several-workers) show where workers help.

### Track progress and cancel

Pass a fresh `ResamplingProgress` to a seeded call, except for the block methods. A display timer can call `Read()`
while the worker runs. It gets the latest counts across all workers, even if it misses earlier updates. The monitor
keeps no samples or history. Here `sample` is the array above and `token` is the caller's cancellation token.

```csharp
var progress = new ResamplingProgress();
var work = Task.Run(() => Bootstrap.ConfidenceInterval(
    sample, x => x.Median(), iterations: 1_999, seed: 811, maxDegreeOfParallelism: 2,
    progress: progress, cancellationToken: token), token);
var snapshot = progress.Read();
var result = await work;
```

```fsharp
open System.Threading.Tasks

let progress = ResamplingProgress()

let compute () =
    Bootstrap.ConfidenceInterval(
        ReadOnlySpan sample,
        (fun x -> Stats.Median<float> x),
        iterations = 1_999,
        seed = 811UL,
        maxDegreeOfParallelism = 2,
        progress = progress,
        cancellationToken = token
    )

let work = Task.Run(compute, token)
let snapshot = progress.Read()
// In a task expression, use let! result = work.
```

Use the same argument with `Bootstrap.Mean`, `Bootstrap.Replicates` and all seeded permutation tests.
The examples above still work without the monitor.

- `TotalReplicates` is null until the call validates its inputs. It then gives the number of draws or exact
  assignments. For two groups of two observations, `TwoSample` visits six assignments even with a budget of 100.
- `CompletedReplicates` counts each replicate that returns a value, including a nonfinite value. A statistic that
  throws does not count. The original estimate and the delete-one estimates for BCa do not count either.
- `IntervalStarted` becomes true when the bootstrap starts calculating the interval. It stays true through any BCa
  work and after the call ends. Even with every replicate counted, the call can still fail or be canceled.

Cancel the source of `token` to stop the calculation. Each worker checks the token between replicates. A long
statistic can capture the same token and call `token.ThrowIfCancellationRequested()` inside its own loop.
Otherwise the worker must wait for that statistic to return. The final interval calculation can also delay
cancellation. A worker failure takes precedence over a worker observing cancellation.

Keep the arrays unchanged until you await the original task. The synchronous call waits for all its workers
before it returns or throws. Only a successful return gives a result. After a failure or cancellation you can
still read the last counts. Reusing the monitor for another call throws `InvalidOperationException`.

## Inputs and reproducibility

Methods that take observations accept a span, a rank-one tensor (including strided views) or a series.
`ConfidenceIntervalFromReplicates` and the methods for blocks take spans. A statistic takes one or two read-only spans
of the original element type and returns a `double`. Choose a floating-point result for integer means, for example
`Stats.Mean<int, double>`. Supply a deterministic callback that leaves the observations unchanged. Temporary
buffers are reused between calls to the statistic. Individual replicates retain nonfinite results.

The callback decides how to handle missing observations. If the original statistic or a replicate is nonfinite,
bootstrap limits and standard error, jackknife bias and standard error, or the permutation p-value are NaN as
applicable. Randomized calls still consume the full set of draws. Exceptions thrown by the callback propagate.

Reuse an `IRandomSource` to continue a stream. Recreate it with the same algorithm, seed and stream and repeat the calls
to replay a run. Each method of `Bootstrap.ConfidenceInterval` draws the same indices as `Bootstrap.Mean` for the same
stream and sample length. Block methods draw one starting index per block. A randomized independent test shuffles a
fresh copy of the pooled data per assignment. A randomized paired test uses one 32-bit word per pair, swapping on a
zero low bit. A randomized association test shuffles a fresh copy of the second sample. Jackknife estimates are
deterministic. Use a separate child stream per independent run for parallel simulations, for example
`new Philox(seed: 292, stream: 37)`. A child index of zero differs from the root stream. The
[forms that take a seed](#use-several-processor-cores) do this for each replicate.

## Choosing a budget

For `B` bootstrap replicates of `n` observations, an interval stores `B` results in total and one sample of size `n`
per worker. It takes `B` evaluations of the statistic in addition to the original estimate, then finds the values on
either side of each quantile. BCa adds up to `n` jackknife evaluations. A statistic that scans the whole sample makes the
delete-one jackknife quadratic in `n`. With a generator, each subsequent omission changes one element of the scratch
sample. With a seed, workers copy the retained observations for each omission.

Permutation tests keep running tail counts and sample buffers per worker. Tests with a callback also store one
difference per possible tie that depends on the final range, up to one per assignment. Exact enumeration can be
expensive even for small samples. Two groups of 15 have 155,117,520 possible assignments. A randomized test with
9,999 draws limits the work and has a minimum one-sided p-value of 0.0001.

The interval calculation reorders its own buffer. It sorts fewer than 64 replicates and otherwise selects the neighbors
of each limit. It measures each quantile from the nearer end of the distribution to preserve small tail probabilities.
If interpolation or reflection nearly cancels, the calculation uses integer arithmetic before rounding the result to a
double. Jackknife bias also uses integer storage for subnormal sums or when the running sum and its correction cannot
retain every term. These cases can allocate.

## Verification

The .NET tests read [checked-in reference values](test/Axiotypic.Numerics.Tests/ReferenceValues/statistical_resampling.json)
and require no Python installation. The generator uses SciPy for bootstrap intervals and
permutation tests and NumPy for delete-one estimates. It cross-checks the full bootstrap
and permutation distributions with separate NumPy draws or exhaustive enumeration.
The .NET tests compare 108 confidence intervals, 84 permutation tests, six jackknife
datasets and 12 sets of bootstrap replicates, including the next 32-bit word after each
randomized call. The fixtures cover PCG64-DXSM and Philox root and child streams. For the forms that
take a seed, NumPy draws two bootstraps and three permutation tests with a child stream per replicate.
To regenerate the values, run from `numerics/test/Axiotypic.Numerics.Tests/ReferenceValues`.

```shell
uv run --locked statistical_resampling.py
```

See the [timing and allocation results](benchmarks/Statistical-resampling-performance.md).
Run the benchmarks from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*StatisticalResampling*"
```
