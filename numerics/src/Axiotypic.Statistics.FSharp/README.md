# Axiotypic.Statistics.FSharp

Use `Measured` to summarize measurements, compare pairs of observations and calculate rates. F# checks the units of
the results. For example, if you measure waiting times in seconds, the standard deviation is in seconds and the
variance is in seconds squared.

Reference the `Axiotypic.Statistics.FSharp` package in an F# project. In each example, the first `open` makes the
SI symbols `s` for seconds and `m` for meters available. The second brings `Measured` into scope.

## Mean and median

Suppose four customers waited 11, 2, 4 and 3 seconds. How long was a typical wait?

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let waits = [| 11.0<s>; 2.0<s>; 4.0<s>; 3.0<s> |]
let average: float<s> = Measured.mean waits  // 5.0<s>
let middle: float<s> = Measured.median waits // 3.5<s>
```

The brackets `[| ... |]` enclose an array. Each element has type `float<s>`, a floating-point number in seconds.
F# checks that the units match. It does not convert between units automatically.

The mean shares the total wait of 20 seconds equally among four customers. The median is the middle value in sorted
order. With four waits, it is halfway between the two middle values, 3 and 4. If the longest wait rose to 31 seconds,
the mean would double to 10 seconds and the median would stay at 3.5 seconds.

For decimal measurements, use `Measured.meanDecimal`. The `M` suffix makes a literal a decimal. The unit follows it.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let readings = [| 1M<s>; 1.0000000000000001M<s> |]
let precise: decimal<s> = Measured.meanDecimal readings // 1.00000000000000005M<s>
```

Written as `float<s>` literals, both readings would round to `1.0<s>`. Here the sum and division use decimal
arithmetic. The quotient can still round, and a running sum outside the decimal range raises `OverflowException`.

## Sample variance and standard deviation

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let times = [| 2.0<s>; 4.0<s>; 6.0<s> |]
let variance: float<s^2> = Measured.variance times        // 4.0<s^2>
let spread: float<s> = Measured.standardDeviation times   // 2.0<s>
```

The mean is 4 seconds. Subtract it from each time to get deviations of −2, 0 and 2 seconds. Squaring them gives
4, 0 and 4 seconds squared. The sample variance is their sum divided by one less than the sample size, so
`(4 + 0 + 4) / (3 - 1) = 4`. Taking the square root gives a standard deviation of 2 seconds.

Why divide by `n - 1` for a sample of size `n`? The deviations from the sample mean sum to zero. Once you know the
first `n - 1` deviations, the last is fixed. For independent observations from the same population with finite
variance, this divisor gives the population variance on average. If your data cover the entire population, its
variance uses the divisor `n`. Both functions above use the sample formula.

## Correlation between two measurements

Pearson's correlation measures how closely pairs of measurements follow a straight line. The function pairs the
arrays by position. Here we record how far a walker is from a marker at each of five times.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let elapsed = [| 0.0<s>; 1.0<s>; 2.0<s>; 3.0<s>; 4.0<s> |]
let distance = [| 4.0<m>; 2.0<m>; 0.0<m>; 2.0<m>; 4.0<m> |]
let r: float = Measured.correlation elapsed distance // 0.0
```

To work out the correlation by hand, subtract each array's mean from its values and divide the differences by that
array's sample standard deviation. This cancels the units. Multiply the two results in each pair, add the products
and divide by one less than the number of pairs. If either array is constant, its standard deviation is zero and
the correlation is undefined.

A rising straight line gives 1 and a falling one gives −1. Here the distance falls as the walker approaches the
marker and rises after passing it. The two trends cancel, so the correlation is zero even though the distance
follows a clear pattern.

## Rates and units

`Measured.rate` divides an amount by its exposure, the quantity over which you measured it. For a speed, divide
distance by time. The compiler infers meters per second from the units of the two arguments.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let distances = [| 100.0<m>; 100.0<m> |]
let durations = [| 10.0<s>; 20.0<s> |]
let speeds = Array.map2 Measured.rate distances durations // 10 and 5 meters per second
let meanSpeed = Measured.mean speeds                      // 7.5<m / s>
let tripSpeed: float<m / s> = Measured.rate (Array.sum distances) (Array.sum durations)
```

`Array.map2` pairs each distance with its duration to calculate a speed for each leg. The mean gives the two legs
equal weight, even though the slower leg took twice as long. Dividing the total distance of 200 meters by the total
time of 30 seconds gives a trip speed of about 6.67 meters per second.

## Input requirements and special values

The functions do not skip NaN (short for “not a number”). A NaN can represent a missing measurement.

| Functions | Required input | Result for nonfinite values |
| --- | --- | --- |
| `mean` | At least one value | NaN for any NaN or infinities of both signs. Otherwise an infinity keeps its sign. |
| `meanDecimal` | At least one value | Decimal has no NaN or infinity. |
| `median` | At least one value | NaN for any NaN or if the middle pair is negative and positive infinity. |
| `variance`, `standardDeviation` | At least two values | NaN for any NaN or infinity. |
| `correlation` | Equal lengths and at least two pairs | NaN for any NaN or infinity. A constant array also gives NaN. |
| `rate` | Nonzero exposure | NaN for any NaN or infinity divided by infinity. A finite amount divided by infinity gives zero. |

A null array raises `ArgumentNullException`. An empty array for either mean or the median raises
`Axiotypic.Numerics.EmptySequenceException`. Invalid sample sizes for variance, standard deviation or correlation,
including unequal lengths for correlation, raise `Axiotypic.Numerics.NumericsArgumentException`. A zero exposure
of either sign raises `ArgumentException`. Negative exposures are allowed.

The functions leave arrays unchanged. They pass a read-only view to `Axiotypic.Statistics` without copying the
elements. The median calculation reorders a temporary copy. F# checks units at compile time. If you store the
measurements in an `Axiotypic.DataFrames` series, its JSON contains the numbers without their F# unit. Record the
units separately when sharing data.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.
