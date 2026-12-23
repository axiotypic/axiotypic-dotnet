# A plan for forecasting and financial planning

**Proposal.** Nothing here is agreed or scheduled yet. It adds what someone needs to forecast income, spending or demand,
put a tested range on a yearly total, and turn the result into a budget. The [workplan](workplan.md) keeps its order:
this work follows the releases that are already in hand.

Pricing of options, portfolio choice and market risk are [out of scope](#later-or-elsewhere).

## Questions to answer

| Question | What answers it | Today |
| --- | --- | --- |
| What will each month of next year look like? | A forecast with a level, a trend and a season | Nothing. `MovingAverage.Exponential` smooths past values but gives no forecast range |
| What is a likely range for the whole year? | Many simulated years, each added up | Nothing |
| Which method would have worked best last year? | A test that fits on the past and scores the months after it | K-fold only, which [misleads here](#results-of-a-trial) |
| Did a price rise or a campaign change demand? | Regression with errors that allow for dependence between months | Regression, but its errors assume independent rows |
| What if demand falls by 10%? | The same calculation run with other inputs | Works now, in ordinary C# or F# |
| How do we spread a budget over 12 months? | A split that adds up to the exact total | `Money` divides, but the rounded parts can miss the total |

## Results of a trial

Throwaway programs tested the design against the source in this repository, with fixed seeds. They are not part of the
test suite. The first step of each part below is to reproduce its results from committed code.

| Check | Result |
| --- | --- |
| Values in January, February and April, resampled by month | `Resampler` returns three rows and no March. A lag of one row then pairs April with February |
| A straight line fitted to 60 months of a random walk, for 2,000 series | Shuffled 5-fold validation reports a typical error of 2.06. The error over the next 12 months is 3.96. K-fold reports about half the real error. Repeating the last value gives 2.59, so the line is also the worse forecast |
| Simple exponential smoothing by hand, as a Kalman filter and in statsmodels | The same levels from all three |
| [ExcelFinancialFunctions](https://github.com/fsprojects/ExcelFinancialFunctions) 3.2.0 | Agrees with Microsoft's `XIRR` example. It takes `double` only. For flows with two valid rates of return it reports one, chosen by the starting guess, with no warning |
| 100.00 split in three and rounded | Three parts of 33.33, which add up to 99.99 |

### Ranges for a yearly total

A **90% range** should contain the true value in 90 of 100 cases. The trial simulated monthly series whose level moves
by 0.3 of each month's surprise, fitted simple exponential smoothing and forecast the total of the next 12 months.

| Months of history | Months treated as independent | Standard method | Averaged over the settings |
| ---: | ---: | ---: | ---: |
| 24 | 44% | 62% | 92% |
| 36 | 46% | 71% | 91% |
| 60 | 49% | 81% | 90% |
| 120 | 51% | 86% | 90% |

- **Months treated as independent.** This adds up the variances of the 12 monthly forecasts. The monthly errors move
  together, because a wrong level today is wrong in every later month.
- **Standard method.** This allows for that, but treats the estimated settings as if they were known. A few years of
  months cannot pin them down.
- **Averaged over the settings.** This starts with equal weight on every smoothing setting from 0 to 1, then weights
  each by how well it explains the data. It also allows for an unknown starting level and variance. Other starting
  weights would give other figures, most of all with short histories.

With settings of 0.1 and 0.6 as well, the third method held the total in 88% to 98% of cases and the second in 62% to 88%.
The first two columns use 20,000 series for each row and the last uses 5,000, so chance moves each figure by about
one point at most. The data came from the model that was fitted. Real data will not, so expect less coverage in use.

## Design choices

1. **Use one engine, a Kalman filter.** It tracks a level, a trend and a season that change over time, and updates them
   with each new value. For a single level, the share of each surprise that it keeps soon settles, and it is then the
   same calculation as exponential smoothing. With a trend or a season the two families overlap but are not identical.
   The filter also copes with missing months and with known drivers, such as working days. The basic smoothing formulas
   do not.
2. **Average over the settings by default.** The table above is the reason. Report the best single setting too, because
   people will compare it with other software.
3. **Return whole simulated futures.** A forecast holds many paths, each with one value for every future month. A yearly
   total, a running balance or the chance of falling below zero is then a sum or a count over paths. Never offer a way to
   add monthly limits, which is wrong in the other direction. In the example above it makes the range 48% too wide.
4. **Always compare with two simple forecasts.** These are the last value, and the value of the same month last year.
   Every test reports both beside the chosen method. Say so plainly when the method does not beat them.
5. **Keep the calendar complete.** A month with no observations is a missing value, or zero if the caller says so.
   It never disappears.
6. **Do not build a scenario framework.** A scenario is a function of its inputs, and C# and F# already have those.
   Supply distributions for uncertain inputs, and an example that varies one input at a time.
7. **Do not rebuild the rate functions.** Point readers to ExcelFinancialFunctions for present value, rates of return and
   depreciation, and warn about the two valid rates. Add our own only if a user needs `decimal` or a different answer.

The first worked example is small enough to check by hand. Start the level at 10, use a smoothing setting of 0.5 and
observe 10, 12, 11, 13.

| Quantity | Expected result |
| --- | --- |
| Level after each month | 10, 11, 11, 12 |
| Sum of squared one-step errors | 8 |
| Error variance 1, 2 and 3 months ahead, relative to one step | 1, 1.25, 1.5 |
| Error variance of the three-month total, on the same scale | 7.25. Independent months would give 3.75 |
| Filter with noise variance 1, level variance 0.5, start 10 and starting variance 1 | A gain of 0.5 at every step, and the same levels |

### What a caller might write

These calls show the intended shape. None of them exists.

```csharp
var method = Forecasters.Structural(Trend.Damped, season: 12);
var report = Backtest.Run(method, income, horizon: 12, origins: 24);
var forecast = method.Fit(income).Forecast(horizon: 12, paths: 10_000, seed: 42);
var (low, high) = forecast.Total().GetInterval(level: 0.90);
```

```fsharp
let method = Forecasters.Structural(Trend.Damped, season = 12)
let report = Backtest.Run(method, income, horizon = 12, origins = 24)
let forecast = method.Fit(income).Forecast(horizon = 12, paths = 10_000, seed = 42UL)
let struct (low, high) = forecast.Total().GetInterval(level = 0.90)
```

## Where each part goes

| Part | Project | Depends on |
| --- | --- | --- |
| Periods, lags, changes and rolling statistics | `Axiotypic.Numerics` | Nothing new |
| Simple forecasts, tests on past data and the filter | A new `numerics/src/Axiotypic.Forecasting` | Numerics |
| Errors that allow for dependence | `Axiotypic.Numerics.Regression` | Modeling, Numerics |
| Exact splits of an amount | `Axiotypic.Globalization`, beside `Money` | Nothing new |

- Keep the tests on past data in Forecasting. A row can be forecast from several starting points, so the result does not
  fit `CrossValidationResult`, which holds one prediction for each row. Forward splits for Learning's own estimators stay
  in the [machine learning plan](machine-learning-plan.md#feature-priorities).
- Simulated paths need their own operation number in
  [PhiloxStreams](../numerics/src/Axiotypic.Numerics/PhiloxStreams.cs), which
  [several streams share](workplan.md#files-that-several-streams-change).

## Work in priority order

**S** is one pull request and **M** is two to four, as in the tracking issue. Parts 1 and 5 depend on nothing else here.

### 1. Periods and changes (M)

- Add quarters, and a first month for the financial year, to `Resampler`. Offer a complete calendar that marks empty
  periods as missing. Keep the current result as the default, because callers may rely on it.
- Say when the last period is incomplete. A half-finished month looks like a fall in income.
- Add lags, differences and percentage changes that keep the length of the series and mark the undefined first values as
  missing. Add rolling variance and correlation.

**Done when** the January, February and April example gives four rows with March missing, a year that starts in April
puts March in the year before, and pandas agrees on the lags, changes and rolling statistics.

### 2. Simple forecasts and tests on past data (M)

- Add the last-value and same-month-last-year forecasts, with ranges.
- Add a test that moves the starting point forward through the past. At each one it fits on earlier months only.
- Report the error for each number of months ahead, the error of the total, and how often the range held the outcome.
- Report the [mean absolute scaled error](https://doi.org/10.1016/j.ijforecast.2006.03.001), which divides the error by
  that of a simple forecast. Do not lead with percentage errors, which fail when a month is near zero.

**Done when** changing a later value cannot change an earlier forecast, and the test ranks the last value above the
straight line on the random walk in the trial.

### 3. The forecasting model (M)

- Add a level, then an optional trend, damped trend and season, then known drivers. Require future values of each
  driver, because a forecast that uses demand needs a forecast of demand.
- Treat starting values and driver effects as unknown. Skip missing months without filling them in.
- Offer a log scale for series that grow in proportion. Report the mean as well as the median after converting back. They
  differ by 4.6% when the log errors have a standard deviation of 0.3.
- Refuse a season with too little history to estimate it, and say how much is needed.

**Done when** the worked example matches exactly, the Nile fit matches [the reference](#reference-values), and a
committed simulation reproduces the last column of the yearly total table within bounds set in advance.

### 4. Regression errors for data in time (M)

- Add standard errors that allow for unequal variance, for dependence within groups of rows and for dependence between
  nearby months. Start from the
  [published recommendations](https://scholar.harvard.edu/sites/scholar.harvard.edu/files/stock/files/lazarus_lewis_stock_watson_har_inference_recommendations_for_practice_jbes_2018.pdf)
  for the last of these.
- Add a bootstrap that draws blocks of neighboring rows.
- Make the caller choose. Keep the current errors as the default, and name the method in the result.

In a trial with 120 months and a correlation of 0.8 between neighboring months, the current 95% interval for a slope held
the true value in 65% of cases. The recommended method held it in 90%, so it helps but does not cure short histories.

**Done when** R's `sandwich` package agrees on the errors for unequal variance and for groups, a
separate script agrees on the recommended method, and a simulation reproduces both figures.

### 5. Exact splits of an amount (S)

- Split a `Money` amount into equal or weighted parts that add up to the total. Round to the minor unit of the currency,
  and give the leftover units to parts by a stated rule.

**Done when** 100.00 in three parts gives 33.34, 33.33 and 33.33, and generated cases with weights, negative amounts and
currencies with zero or three decimals always add up to the total.

### 6. Distributions for uncertain inputs (S)

- Add triangular and log-normal distributions to Numerics, for a low, likely and high estimate and for amounts that
  cannot be negative.
- Write a guide that combines them with a forecast to give a range for a yearly surplus, in C# and F#.

**Done when** SciPy agrees on the density, probabilities and quantiles, and the guide's code runs in CI.

## Reference values

| Reference | Use |
| --- | --- |
| Annual flow of the Nile, 100 values, which statsmodels describes as public domain | With a changing level, the published variances are 15,099 and 1,469.1. The log likelihood there is −633.4646 in statsmodels 0.14.6 with an exact diffuse start |
| [Exact error variances](https://ideas.repec.org/a/jof/jforec/v24y2005i1p17-37.html) for exponential smoothing | Check the monthly ranges at known settings |
| statsmodels, and `KFAS` in R | Two separate engines for models with a trend, a season and missing months |
| Simulated series with known settings | Check how often the ranges hold the outcome, for months and for totals |

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). A monthly series with a season
is still needed. Choose one under the [open decision on datasets](https://github.com/axiotypic/axiotypic-dotnet/issues/54).

## Later or elsewhere

| Feature | Why not now |
| --- | --- |
| ARIMA models | Add them if tests on real series show that the filter falls short |
| Forecasts for departments that must add up to a total | Adding up the lowest level works from the start. Better methods need the joint errors between series |
| Holiday calendars | Accept a count of working days from the caller as a driver |
| Loan schedules | Small, but wait for a user. The last payment must absorb the rounding |
| Many short series at once | Pooling them is a good use of [hierarchical models](hierarchical-formulas.md) in Bayesian. Design it after part 3 |
| Option pricing, yield curves, volatility and portfolio choice | A different audience. [QLNet](https://www.nuget.org/packages/QLNet), a port of QuantLib, covers pricing and yield curves |

## Decisions needed

1. Is this in scope for the repository, and does it wait for the current releases? This plan recommends yes to both.
   Parts 1 and 5 are small enough to go earlier if someone is free.
2. Is one filter the right engine, rather than exponential smoothing first and a filter later? One engine means less code
   and fewer disagreements between methods. Smoothing alone would be quicker to build.
3. How should the model average over several settings? A grid is enough for one or two. A trend and a season need three
   or four. The choices are the NUTS sampler in Bayesian, which adds a dependency, or weighted draws within Forecasting.
   Decide after measuring how well each holds the yearly total.
4. Should Forecasting be its own library in the `numerics` family, as proposed?

After the plan is accepted, open a stream and its tasks from the [tracking
issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32), and keep status there.
