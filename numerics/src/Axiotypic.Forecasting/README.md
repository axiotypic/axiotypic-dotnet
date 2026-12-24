# Axiotypic.Forecasting

Forecast the next months of a series, with a range for each month and for the year.

This library is in development and has no package yet. It holds two simple forecasts. The
[plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/forecasting-plan.md) describes what comes next.

| Method | What it says about next June |
| --- | --- |
| `Forecasters.LastValue()` | The same as the last month you have |
| `Forecasters.LastSeason(season: 12)` | The same as last June |

They need no skill to use and are often hard to beat. A better method has to earn its place.

## Forecast a year

`income` holds five years of monthly income, one row for each month, starting in January.

```csharp
using Axiotypic.Forecasting;
using Axiotypic.Numerics;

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
var total = forecast.Total();                                 // total.Point is 5029
var (low, high) = total.GetInterval(level: 0.90);             // 4939 to 5119
```

```fsharp
open Axiotypic.Forecasting

let method = Forecasters.LastSeason(season = 12)
let forecast = method.Fit(income).Forecast(horizon = 12)
let january = forecast.Periods[0].Point
let struct (low, high) = forecast.Total().GetInterval(level = 0.90)
```

`Periods[0]` is one month ahead, and `Periods[11]` is 12 months ahead.

## What a range means

A forecast of 5029 will be wrong. The range says by how much it is likely to be wrong. If a method makes many forecasts
with 90% ranges, about 90 of every 100 outcomes should fall inside. About 10 should fall outside, so a miss now and then
is no fault.

- **The range of the year is not the sum of the monthly ranges.** Adding up the 12 low ends and the 12 high ends gives
  4718 to 5340 here, which is more than three times too wide for this method. Some months come in high and others low,
  and part of that cancels. Ask for `Total()` instead.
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
simulated series with 60 months of history. A [test](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Forecasting.Tests/RangeSimulationTests.cs)
repeats every figure.

| Method | The series | 1 month ahead | 12 months ahead | Total of 12 |
| --- | --- | ---: | ---: | ---: |
| Either | The assumption is true | 90% | 90% | 90% |
| `LastValue` | Months vary around a fixed level | 90% | 100% | 100% |
| `LastValue` | A trend: each step is up by half its usual size | 90% | 55% | 63% |
| `LastValue` | A rise tends to follow a rise (a correlation of 0.5) | 90% | 69% | 70% |
| `LastSeason` | The whole series drifts up or down, so all months move together | 88% | 86% | 42% |

The last row is common in real data. When one month is above last year, its neighbors tend to be above it too, so less
cancels in the total than `LastSeason` assumes. Treat its range for a year as too narrow.

## Prepare the data

- **Give every month a row.** The library counts rows and cannot see dates. Twelve rows back from next June is
  last June. If a month within the last year has no row, it is last May.
  [`Resampler`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics/README.md)
  leaves empty months out by default. Set `EmptyPeriods` in its options to `Missing` or `Zero`.
- **Mark a missing month** with NaN, or NA in a type such as `NaInt<int>`. `LastValue` then uses the month before, and
  `LastSeason` the same month a year earlier: if last June is missing, next June gets the June before it. The range is
  wider.
- **Leave out a half-finished month.** It looks like a fall.
- **Other periods work too.** Use a season of 4 for quarters and 7 for days with a weekly pattern. For yearly data, use
  1, which is the same as `LastValue`.
- **Money in `decimal` is accepted.** Results are `double`, because a forecast is an estimate. Round it for display.
- **Have enough history.** `LastValue` needs two known values. `LastSeason` needs a season and one more month.

An infinite value is refused. If a series never changes, its range has no width.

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
- **Missing months.** A change over a gap of g months counts as its square divided by g. If the last known value is g
  months old, every month ahead has g more changes in its error, and all of them are shared across the total.

The [reference tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Forecasting.Tests/ReferenceValues/README.md)
compare the ranges with statsmodels and StatsForecast.
