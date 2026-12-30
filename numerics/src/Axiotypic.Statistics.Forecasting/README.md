# Axiotypic.Statistics.Forecasting

Forecast the next months of a series, with a range for each month and for the year. Then test how well the method would
have worked in the past.

This library is in development and has no package yet. It offers two baselines, a changing level with an optional trend
and season, a filter for several quantities and backtests. The
[plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/forecasting-plan.md) describes what comes next.

| Method | What it says about next June |
| --- | --- |
| `Forecasters.LastValue()` | The same as the last month you have |
| `Forecasters.LastSeason(season: 12)` | The same as last June |
| `Forecasters.LocalLevel()` | The current level, after smoothing out the errors in single months |
| `Forecasters.Structural(Trend.Damped, season: 12)` | The current level, plus its growth until then, plus what June usually adds |

Every backtest reports the first two so you can compare them with your chosen method.

## Forecast a year

`LastSeason` repeats the previous year in the [SeasonalForecast sample](../../samples/SeasonalForecast/README.md).
Run it in C# or F# to see the forecast and prediction interval for each month and the year.

`income` holds five years of monthly income, one row for each month, starting in January.

```csharp
using Axiotypic.Statistics.Forecasting;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var income = Series.Create(
[
    344.0, 351, 403, 401, 425, 392, 341, 336, 403, 426, 452, 535,
    347, 371, 425, 390, 415, 387, 325, 338, 421, 423, 469, 530,
    326, 351, 408, 398, 421, 372, 332, 320, 417, 426, 460, 556,
    319, 353, 419, 403, 427, 403, 355, 350, 444, 439, 454, 564,
    363, 366, 431, 422, 425, 400, 355, 345, 437, 451, 472, 562,
]);

var method = Forecasters.LastSeason(season: 12);
var forecast = method.Fit(income).Forecast(horizon: 12);
var january = forecast.Periods[0].Point;                      // 363, one month ahead
var total = forecast.Total;                                   // total.Point is 5029
var hasRange = total.TryGetInterval(0.90, out var interval);  // true, 4939 to 5119
Console.WriteLine(forecast);
```

```fsharp
open Axiotypic.Statistics.Forecasting

let method = Forecasters.LastSeason(season = 12)
let forecast = method.Fit(income).Forecast(horizon = 12)
let january = forecast.Periods[0].Point
let total = forecast.Total
let hasRange, struct (low, high) = total.TryGetInterval(0.90)
printfn "%O" forecast
```

`Periods[0]` is one month ahead, and `Periods[11]` is 12 months ahead. `Total` holds the forecast for the whole year.

The table numbers the periods from 1 and shows 90% prediction intervals where available. It shows up to 20 periods
by default and always includes the total. To show every period, pass `ContentOptions` with `MaxRows` set to `null`
to a content writer. The sample adds calendar names and rounds the figures to whole units.

`TryGetInterval` returns `false` when a method gives only a point. It returns `true` even if the ends are equal or one
is infinite. When `hasRange` is true, read `interval.Lower` and `interval.Upper` in C#, or `low` and `high` in F#.
`GetInterval` gives the same ends, or NaN for both if there is no range. Both calls require a level greater than 0 and
less than 1.

## Simulate whole years

Use `LocalLevel` when a series wanders without a trend or a season, and single months are noisy. You do not have to say
how fast the level moves. The method tries hundreds of settings, gives each more weight the better it explains the
history, and simulates whole futures from all of them.

```csharp
var visits = Series.Create([52.0, 48, 55, 61, 57, double.NaN, 63, 60, 66, 58, 64, 69]);
var model = Forecasters.LocalLevel().Fit(visits);
var year = model.Forecast(horizon: 12, paths: 10_000, seed: 42);
var (low, high) = year.Total.GetInterval(level: 0.90); // 636 to 960
var fewer = year.PathTotals.Count(total => total < 700);
var chance = (double)fewer / year.PathCount;           // 15% of the paths total less than 700
var gain = model.Average.Gain;                         // 0.60
var bestGain = model.GetBestSetting().Gain;            // 0.59
```

```fsharp
let visits = Series.Create([| 52.0; 48.0; 55.0; 61.0; 57.0; nan; 63.0; 60.0; 66.0; 58.0; 64.0; 69.0 |])
let model = Forecasters.LocalLevel().Fit visits
let year = model.Forecast(horizon = 12, paths = 10_000, seed = 42UL)
let struct (low, high) = year.Total.GetInterval(level = 0.90)
let chance = year.PathTotals |> Seq.averageBy (fun total -> if total < 700.0 then 1.0 else 0.0)
let gain = model.Average.Gain
let bestGain = model.GetBestSetting().Gain
```

- **Each path is one possible year.** `year.GetPath(0)` holds its 12 months. To ask about a running balance or the worst
  month, work out the answer for each path, then count or average the answers. Do not add up the ranges of the months.
- **The gain** is the share of each surprise that the level keeps. At 0 the level never moves. At 1 the last month is the
  best guess for the next.
- **The best single setting is for comparison.** Other software often reports it. Its range is too narrow because it
  treats the setting as known, as the table below shows. `GetBestSetting().Model` gives its forecast.
- **An average can fail to settle.** The method doubles the number of settings up to 4,096. If the average still moves,
  `IsStable` is false and each forecast throws an exception. A backtest then ends too. `Rounds` holds the diagnostics.
  The method never uses the best single setting instead.
- **A seed repeats the paths.** The number of workers does not change them. Path i draws from
  `PhiloxStreams.Create(seed, RandomStreamOperation.NumericsForecast, run, i)`. Give each forecast in a study its own
  `run`. A backtest uses 10,000 paths and a seed of 0, as `Forecast(12)` does.
- **It needs four known values** that are not all the same.

This table shows how often the 90% range held the total of the next 12 months. Each row counts 5,000 simulated series
with a gain of 0.3. A good 90% range holds about 90% of the totals.

| Months of history | Average, whole paths | Best single setting | Last value | Last season |
| ---: | ---: | ---: | ---: | ---: |
| 24 | 91.7% | 75.8% | 100.0% | 58.4% |
| 36 | 90.4% | 79.9% | 99.9% | 59.1% |
| 60 | 89.7% | 84.1% | 99.9% | 58.7% |
| 120 | 89.7% | 87.3% | 100.0% | 57.7% |

Every average settled. The data came from the model that was fitted. Real data will not, so expect less coverage in use.
`AnnualCoverageTests` repeats the trial with a seed of 235. It runs only on request and takes about 100 minutes
on four cores.

## Supply the variances of a changing level

Run the [LocalLevel sample](../../samples/LocalLevel/README.md) in C# or F# to see how the range widens each month.

If you know how much the level moves, give `LocalLevel` the variance of a change per period and the variance of a
measurement error. Both are fixed. The method assumes independent normal changes and errors and accounts for the
changes shared by the periods in a total. It has a formula for each range, so it simulates no paths.

```csharp
var readings = Series.Create([10.0, 12, 11, 13]);
var level = Forecasters.LocalLevel(levelVariance: 0.5, measurementVariance: 1, initialLevel: 10, initialVariance: 1);
var next = level.Fit(readings).Forecast(3);
var threeMonths = next.Total.Point; // 36
```

```fsharp
let readings = Axiotypic.DataFrames.Series.Create([| 10.0; 12.0; 11.0; 13.0 |])
let level = Forecasters.LocalLevel(levelVariance = 0.5, measurementVariance = 1.0, initialLevel = 10.0, initialVariance = 1.0)
let next = level.Fit(readings).Forecast(3)
let threeMonths = next.Total.Point
```

The starting level and variance describe the first row before its reading. Omit both to start with an unknown level.
The first known reading then sets the estimate. Keep a row for every month, including missing ones. A gap after a
reading increases the variance by the number of missed changes times the variance of one change.

## Add a trend and a season

`Structural` adds a slope and a season to the level. Like `LocalLevel`, it averages over thousands of settings and
simulates whole futures from all of them.

```csharp
var seasonal = Forecasters.Structural(Trend.Damped, season: 12).Fit(income);
var next = seasonal.Forecast(horizon: 12, paths: 10_000, seed: 42);
var (lowest, highest) = next.Total.GetInterval(level: 0.90);  // 4844 to 5256
var trusted = next.Warnings == ForecastWarnings.None;        // true
var best = seasonal.GetBestSetting().Model.Forecast(12);     // its range is 4894 to 5187, which is too narrow
```

```fsharp
let seasonal = Forecasters.Structural(Trend.Damped, season = 12).Fit income
let next = seasonal.Forecast(horizon = 12, paths = 10_000, seed = 42UL)
let struct (lowest, highest) = next.Total.GetInterval(level = 0.90)
let trusted = next.Warnings = ForecastWarnings.None
let best = seasonal.GetBestSetting().Model.Forecast 12
```

**Check `Warnings` before you use a forecast.** A printed forecast starts with them, and a backtest report counts them
before its tables.

| Warning | What it means | What to do |
| --- | --- | --- |
| `AverageNotSettled` | More settings could still move the ends of the ranges. About 1 in 12 simulated series had this. In those, the ends for the year were within 0.32% of the width of a much longer calculation | Use the forecast with some care. More history can help |
| `SlopeNearLimit` | The slope may change faster than the method allows, so the ranges can be too narrow | Do not rely on the ranges. Test the method on past data |
| `SeasonNearLimit` | The same for the season | The same |

- **`LocalLevel` refuses where this method warns.** The level has one setting to average over, and in 20,000 simulated
  series every average settled, so one that does not is a sign of trouble. This method has up to four, and its rule for
  settling is strict. A failure is more common and says less.
- **The ranges are often wider than you need.** Before it sees the history, the method takes every setting to be equally
  likely, including fast changes. If your series hardly changes, a short history cannot rule them out.
- **A short history hides a fast change.** With two or three years of months, the method often cannot tell that the
  slope or the season changes faster than it allows. The last two warnings then stay away although the ranges are too
  narrow.
- **It needs three values more than the starting values.** That is 16 months for a trend and a season of 12.
- **It takes time.** In a Release build in a cloud container, a fit of 60 months took about half a second to two
  seconds, and one of 240 months 5 to 16 seconds. A backtest fits once for each starting point.

### Supply the variances

If you know how much each part changes, give the variances. The method then has a formula for each range, treats the
variances as known and gives no warnings. The values here are for illustration and were not fitted.

```csharp
var structural = Forecasters.Structural(Trend.Damped, season: 12, levelVariance: 20, measurementVariance: 80,
    trendVariance: 0.1, seasonVariance: 5, damping: 0.9);
var nextYear = structural.Fit(income).Forecast(horizon: 12);
var nextJanuary = nextYear.Periods[0].Point;                  // 355
var (least, most) = nextYear.Total.GetInterval(level: 0.90);  // 4798 to 5293
```

```fsharp
let structural =
    Forecasters.Structural(
        Trend.Damped,
        season = 12,
        levelVariance = 20.0,
        measurementVariance = 80.0,
        trendVariance = 0.1,
        seasonVariance = 5.0,
        damping = 0.9
    )

let nextYear = structural.Fit(income).Forecast(horizon = 12)
let nextJanuary = nextYear.Periods[0].Point
let struct (least, most) = nextYear.Total.GetInterval(level = 0.90)
```

- **The trend.** `Trend.Linear` keeps the last slope for good. `Trend.Damped` keeps the share `damping` of it after each
  month, so growth levels off. `Trend.None` has no slope.
- **The season.** Each month has its own effect. With a `seasonVariance` of 0, the effects never change. Use a season of
  1 for none.
- **The starting values are unknown.** The first readings settle them. A season of 12 needs a known value for each of its
  months, and a trend needs one value more, in a month that already has one. With less, `Fit` throws an exception that
  says how many it needs. That is the least that gives an answer, and a range from so little history is wide.
- **Missing months.** Mark them with NaN. Those before the first known value have no effect.
- **Time.** In a Release build in a cloud container, fitting these 60 months took about 0.03 seconds. A long season, such
  as 365 days, takes far longer.

## Track several quantities at once

Use `KalmanFilter` when several quantities change together and your readings show only part of them. The quantities
that you want to know form the **state**. The filter goes through the periods in order. It predicts the state for each
one, and then corrects the prediction with the readings of that period.

For example, someone walks along a path. Each hour you read their position, with an error of variance 1. Nobody
measures their speed, which changes from hour to hour. The filter estimates both. The third reading is missing.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.Forecasting.StateSpace;

// The state is a position and a speed. Before the first reading they are about 0 and 1, each with variance 1.
var start = FilterState.Create([0, 1], new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]));

// Each hour the position grows by the speed. The speed then changes by an unknown amount with variance 0.5.
var move = new StateTransition(new([1, 1, 0, 1], [2, 2]), offset: [0, 0], new([0, 0, 0, 0.5], [2, 2]));

// A reading is 1 times the position plus 0 times the speed, with an error of variance 1.
var sensor = new StateMeasurement(new([1, 0], [1, 2]), offset: [0], new([1], [1, 1]));

double[] positions = [0.5, 1, double.NaN, 4];
FilterPeriod[] periods = [.. positions.Select(x => new FilterPeriod(move, sensor, [x]))];
var last = KalmanFilter.Run(start, StartingTime.FirstPeriod, periods);
if (!last.Succeeded)
{
    throw new InvalidOperationException($"The filter stopped ({last.Status}).");
}

var position = last.Mean[0]; // 3.86
var speed = last.Mean[1]; // 1.32, although nobody measured it
var speedVariance = last.Covariance[1, 1]; // 0.91
```

```fsharp
open System
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Forecasting.StateSpace

let start =
    let covariance = NumericMatrix([| [| 1.0; 0.0 |]; [| 0.0; 1.0 |] |]).AsReadOnlyTensorSpan()
    FilterState.Create(ReadOnlySpan [| 0.0; 1.0 |], &covariance)

let move =
    let matrix = NumericMatrix([| [| 1.0; 1.0 |]; [| 0.0; 1.0 |] |]).AsReadOnlyTensorSpan()
    let changes = NumericMatrix([| [| 0.0; 0.0 |]; [| 0.0; 0.5 |] |]).AsReadOnlyTensorSpan()
    StateTransition(&matrix, ReadOnlySpan [| 0.0; 0.0 |], &changes)

let sensor =
    let design = NumericMatrix([| [| 1.0; 0.0 |] |]).AsReadOnlyTensorSpan()
    let error = NumericMatrix([| [| 1.0 |] |]).AsReadOnlyTensorSpan()
    StateMeasurement(&design, ReadOnlySpan [| 0.0 |], &error)

let positions = [| 0.5; 1.0; Double.NaN; 4.0 |]
let periods = [| for x in positions -> FilterPeriod(move, sensor, ReadOnlySpan [| x |]) |]
let last = KalmanFilter.Run(start, StartingTime.FirstPeriod, periods)

if not last.Succeeded then
    failwith $"The filter stopped ({last.Status})."

let position = last.Mean[0] // 3.86
let speed = last.Mean[1] // 1.32, although nobody measured it
let speedVariance = last.Covariance[ReadOnlySpan [| 1n; 1n |]] // 0.91
```

In F#, bind each matrix view to a local name and pass its address. An F# caller gives the indexes of a covariance in a
span.

You supply every setting. The filter does not estimate them from the data.

| Type | What it says | Formula |
| --- | --- | --- |
| `FilterState` | The mean m and covariance P of the state | |
| `StateTransition` | How the state moves to the next period | `Fm + a`, with covariance `FPFᵀ + Q` |
| `StateMeasurement` | How the readings follow from a state x, with an error e of covariance R | `y = Hx + b + e` |
| `FilterPeriod` | The transition into a period, its measurement and its readings | |

Each period can have its own transition, measurement and number of readings. The errors of readings in the same period
can be correlated. Otherwise the calculation assumes that changes and errors are normal, independent of each other,
independent between periods and independent of the start.

- **Say which period the start describes.** With `StartingTime.FirstPeriod` it describes the first period, before its
  readings, so the filter does not use the transition of that period. With `StartingTime.PeriodBefore` the state moves
  once before the first reading. A wrong choice gives different results that can still look reasonable.
- **Give every period an entry.** Mark each missing reading with NaN. The filter then uses only the other readings of
  that period and the covariance of their errors. If there are none, the prediction stands and the log likelihood stays
  the same. `new FilterPeriod(move)` is a period without a measurement. This assumes that no reading is missing
  because of its value, as when a sensor fails above some limit.
- **Keep the history if you need it.** `KalmanFilter.RunWithHistory` returns a `FilterUpdate` for each period. It holds
  the state before the readings (`Prediction`), each reading minus the value predicted for it (`Residual`) and the state
  after them. A later reading never changes an earlier entry.
- **Compare two sets of settings by `LogLikelihood`.** This is the natural log of the density that a model gave to all
  the readings so far, and it is higher for the model that predicted them better. `LogDensity` is the part from one
  period. Compare only models of the same readings in the same units.
- **Take one step at a time if a setting depends on a result.** `state.Predict(move)` and `state.Observe(sensor, [4])`
  are the two steps of the filter. Each returns a new state. To look further ahead, call `Predict` again.
- **Continue when more readings arrive.** Pass the last result as the start, with `StartingTime.PeriodBefore`.
- **Check whether it succeeded.** An input with the wrong shape throws. A failure that depends on the values is a
  `Status`, such as a second exact reading of something already known exactly. The filter stops there, and
  [the guide to Gaussian conditioning](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Gaussian-conditioning.md#handle-a-failure)
  explains each one.

The start needs finite variances. If you know nothing about a single level, use `Forecasters.LocalLevel` without a
starting level instead.

The calculation keeps its intermediate sums exact, so the time rises steeply with the size of the state and with the
number of readings used together. On one machine, a period with one reading took 0.07 ms for a state of 2 entries, 0.8 ms
for 10 and 94 ms for 49. If the errors in a period fall into independent groups, call `Observe` once for each group. The
result is the same apart from rounding.

## What a range means

A forecast of 5029 will be wrong. The range says by how much it is likely to be wrong. If a method makes many forecasts
with 90% ranges, about 90 of every 100 outcomes should fall inside. About 10 should fall outside, so a miss now and then
is no fault.

- **The range of the year is not the sum of the monthly ranges.** Adding up the 12 low ends and the 12 high ends gives
  4718 to 5340 here, which is more than three times too wide for this method. Some months come in high and others low,
  and part of that cancels. Read the range from `forecast.Total`.
- **Steady growth makes ranges miss.** Both methods assume that the changes average zero, so neither expects growth. If
  a series climbs by about the same amount each month, the outcomes come in high. With `LastValue`, they are further off
  each month ahead, and its ranges soon miss. With `LastSeason`, each month of the next year is off by about a year's
  growth. Its monthly ranges can be wide enough to hold that, but its range for the year is far too narrow.
- **A range rests on an assumption.** `LastValue` assumes that each month's change is a fresh surprise. It does not
  depend on earlier changes, and it follows a normal distribution, the bell-shaped curve, with a mean of zero and the
  same spread each month. `LastSeason` assumes the same of each month's change from a year before.
- **The shape matters too.** If every change is either up 1 or down 1, the changes are independent and have the same
  spread, but they are not normal. A 90% range then holds every outcome one month ahead, not 90% of them.

The table shows what happens when the assumption is false. Each row counts how often a 90% range held the outcome, in
simulated series with 60 months of history. A [test](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Forecasting.Tests/RangeSimulationTests.cs)
repeats every figure.

| Method | The series | 1 month ahead | 12 months ahead | Total of 12 |
| --- | --- | ---: | ---: | ---: |
| Either | The assumption is true | 90% | 90% | 90% |
| `LastValue` | Months vary around a fixed level | 90% | 100% | 100% |
| `LastValue` | A trend: each step is up by half its usual size | 90% | 55% | 63% |
| `LastValue` | A rise tends to follow a rise (a correlation of 0.5) | 90% | 69% | 70% |
| `LastSeason` | The whole series drifts up or down, so all months move together | 88% | 86% | 42% |

The last row is common in real data. When one month is above last year, its neighbors tend to be above it too, so less
cancels in the total than `LastSeason` assumes. Treat its range for a year as too narrow until a test shows otherwise.

## Test a method on past data

Go back to a starting point in the past. Give the method only what was known then, forecast the next 12 months, and
compare with what happened. Then move the starting point forward one month and repeat.

Shuffled K-fold validation hides months picked at random and fits on the rest. A hidden March can then sit between
a known February and a known April, so the method only fills a gap. A real forecast has
nothing after it. In a [trial](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/forecasting-plan.md#results-of-a-trial)
with a straight line on series that wander at random, shuffled validation reported an error of 2.06, and the next 12
months gave 3.96. Repeating the last value gave 2.59, so shuffled validation also made the worse method look better.

Both versions of the [Backtest sample](../../samples/Backtest/README.md) extend the straight line that fits the
history best. To write a method, derive from `Forecaster` and `ForecastModel`. This one gives a single number for
each month and no range.

```csharp
using Axiotypic.Statistics;

var report = Backtest.Run(new StraightLine(), income, horizon: 12, origins: 24, season: 12);
var totalError = report.LastSeason.Total.MeanAbsoluteError; // 116.7 for the yearly total
Console.WriteLine(report);

sealed class StraightLine() : Forecaster("Straight line")
{
    protected override ForecastModel FitCore(ReadOnlySpan<double> history)
    {
        double[] months = [.. Enumerable.Range(0, history.Length).Select(i => (double)i)];
        var line = LinearRegression.Fit<double, double>(months, history);

        return new Model(line.Intercept, line.Slope, history.Length);
    }

    private sealed class Model(double intercept, double slope, int length) : ForecastModel
    {
        protected override Forecast ForecastCore(int horizon)
        {
            double[] points = [.. Enumerable.Range(length, horizon).Select(i => intercept + (slope * i))];

            return new Forecast(points.Select(ForecastValue.FromPoint), ForecastValue.FromPoint(points.Sum()));
        }
    }
}
```

In F#, an object expression defines the fitted model.

```fsharp
open System
open Axiotypic.Statistics

type StraightLine() =
    inherit Forecaster("Straight line")

    override _.FitCore history =
        let length = history.Length
        let months = Array.init length float
        let line = LinearRegression.Fit<float, float>(ReadOnlySpan months, history)

        { new ForecastModel() with
            member _.ForecastCore horizon =
                let points = Array.init horizon (fun i -> line.Intercept + line.Slope * float (length + i))
                Forecast(Array.map ForecastValue.FromPoint points, ForecastValue.FromPoint(Array.sum points))
        }

let report = Backtest.Run(StraightLine(), income, horizon = 12, origins = 24, season = 12)
let totalError = report.LastSeason.Total.MeanAbsoluteError
printfn "%O" report
```

Both programs print these tables followed by the error for each number of months ahead.

```text
Test on past data: 24 starting points, 12 periods ahead, season of 12.

Single periods    Error  Scaled error  Held by 90% range
----------------  -----  ------------  -----------------
Straight line     46.34        0.9517                  -
Last value        65.79         1.352                98%
Last season (12)  13.66        0.2789                77%

Total of 12       Error  Scaled error  Held by 90% range
----------------  -----  ------------  -----------------
Straight line     138.4         2.857                  -
Last value        558.7         11.48               100%
Last season (12)  116.7         2.369                38%
```

It ends by comparing the errors in words, and then says what to be careful about. Here the straight line does not beat
repeating last year, for single months or for the total. `BeatsSimpleForecasts` and `BeatsSimpleForecastsOnTotal` give
the same answers to a program. Each is true only if the figure under **Error** is smaller for the method than for both
simple forecasts. If you test one of those two as the method, it ties with itself, so the answer is false.

- **Error** is how far the forecasts missed on average, in the unit of the series, counting misses up and down alike.
- **Scaled error** divides each miss by the usual change from one month to the next before that starting point. It has no
  unit, so you can compare a large department with a small one. Compare it between the rows, and not with 1, because
  forecasts further ahead miss by more. Percentage errors are left out: they fail when a month is near zero.
- **Held by 90% range** should be close to 90%. If a share uses only some known outcomes, the report says how many.
  Others can lack a range or be too large to compare. The ranges for the total of `Last season (12)` held it only 38%
  of the time, so do not use the range of 4939 to 5119 above for a budget. It is too narrow for this series.

**Do not read too much into one test.** The 24 starting points share most of their months. Only two of them forecast
separate years, and the report says so. A small difference between two methods can be chance, and the better one here
may not be better next year.

**Use a new instance of a method that remembers.** The test gives a method only the past, but it cannot erase what the
method saw before. If your own class keeps data from an earlier fit, and you fitted it to the whole series first, it
already knows the outcomes and its score means nothing. The two simple forecasts remember nothing.

**Change the culture, or add the report to a page.** The text above is the same on every machine. For the numbers of
your own culture, call `report.ToString(CultureInfo.CurrentCulture)`. A report also describes itself to the writers of
[`Axiotypic.Content`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md),
so it can be part of a longer page. Each caution is a callout there.

```csharp
using Axiotypic.Content;

using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Income");
page.Write(report);
```

```fsharp
open Axiotypic.Content

use page = new ConsoleContentWriter(Console.Out)
page.WriteHeading(1, "Income")
page.Write report
```

Each figure is also a property. `report.Method`, `report.LastValue` and `report.LastSeason` each have scores for
`Overall`, `Total` and each entry in `Periods`. Every score lists its `Predictions`.

## Prepare the data

- **Give every month a row.** The library counts rows and cannot see dates. Twelve rows back from next June is
  last June. If a month within the last year has no row, it is last May.
  [`Resampler`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md)
  leaves empty months out by default. Set `EmptyPeriods` in its options to `Missing` or `Zero`.
- **Mark a missing month** with NaN, or NA in a type such as `NaInt<int>`. `LastValue` then uses the month before, and
  `LastSeason` the same month a year earlier: if last June is missing, next June gets the June before it. The range is
  wider. A test does not score a missing outcome, or a total that includes one, and the report counts both.
- **Leave out a half-finished month.** It looks like a fall.
- **Other periods work too.** Use a season of 4 for quarters and 7 for days with a weekly pattern. For yearly data, use
  1, and the two simple forecasts are then the same.
- **Money in `decimal` is accepted.** Results are `double`, because a forecast is an estimate. Round it for display.
- **Have enough history.** `LastValue` needs two known values. `LastSeason` needs a known value for each part of the
  season and a second one for at least one part. A test needs these before the first starting point. With no missing
  months, add the season, the months ahead and the number of starting points to get the minimum of 48 in the example.
- **Allow space for the report.** Each method keeps one prediction per starting point and period ahead, plus one total
  per starting point. The number of single-period predictions per method must fit in one array.

An infinite value is refused. If a series never changes, its range has no width. The scaled error would then divide by
zero, so it leaves out those starting points, and the report says how many. It does the same if a history has no two
neighboring months that are both known.

## Formulas

Let s² be the mean of the squared past changes: from month to month for `LastValue`, and from year to year for
`LastSeason`. Let H be the number of months in the total and m the season.

| Variance of the error | `LastValue` | `LastSeason` |
| --- | --- | --- |
| h months ahead | h s² | k s², where k is h / m rounded up |
| Total of H months | s² H (H + 1) (2H + 1) / 6 | The sum, over the parts of the season, of s² n (n + 1) (2n + 1) / 6, where n is how many of the H months fall in that part |

- **Source.** The monthly variances are those of the naive and seasonal naive methods in
  [Forecasting: Principles and Practice, section 5.5](https://otexts.com/fpp3/prediction-intervals.html). The totals
  follow from the same assumption. The surprise of the first month ahead is in all H months, the next one in H − 1, and
  so on, so the variance is s² (H² + ... + 4 + 1).
- **Width.** The ends are the forecast plus and minus t times the square root of the variance. Here t comes from
  Student's t distribution with one degree of freedom for each past change, because s² is an estimate. If the changes
  are independent and normal, with a mean of zero and the same spread, this is exact for any length of history. The book
  and R's `forecast` package use the normal distribution, which gives ranges that are too narrow when the history is
  short.
- **Missing months.** Count gaps in months for `LastValue` and in seasons for `LastSeason`. A change over a gap of g
  steps counts as its square divided by g. If the latest g values in one part of the season are missing, all n
  forecasts for that part share g extra steps. This adds g s² to each variance and g n² s² to the variance of the total.
- **Scaled error.** This is the mean absolute scaled error of
  [Hyndman and Koehler (2006)](https://doi.org/10.1016/j.ijforecast.2006.03.001). Each starting point has its own
  divisor, from the months before it.

The [reference tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/README.md)
compare the ranges with statsmodels and StatsForecast.
