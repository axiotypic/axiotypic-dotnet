# A plan for forecasting and financial planning

**Accepted on 23 December 2026.** Add what someone needs to forecast income, spending or demand, put a tested range on a
yearly total, and turn the result into a budget. The
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) gives the order of work.

The [forecasting stream](https://github.com/axiotypic/axiotypic-dotnet/issues/232) holds the tasks and shows what is built.

Pricing of options, portfolio choice and market risk are [out of scope](#later-or-elsewhere).

## Questions to answer

| Question | What answers it |
| --- | --- |
| What will each month of next year look like? | A forecast with a level, a trend and a season |
| What is a likely range for the whole year? | Many simulated years, each added up |
| Which method would have worked best last year? | A test that fits on the past and scores the months after it. K-fold [misleads here](#results-of-a-trial) |
| Did a price rise or a campaign change demand? | Regression with errors that allow for dependence between months |
| What if demand falls by 10%? | The same calculation run with other inputs |
| How do we spread a budget over 12 months? | A split that adds up to the exact total |

## Results of a trial

Throwaway programs tested the design against the source in this repository, with fixed seeds. They are not part of the
test suite. The first step of each part below is to reproduce its results from committed code.

| Check | Result |
| --- | --- |
| Values in January, February and April, resampled by month | `Resampler` returns three rows and no March. A lag of one row then pairs April with February |
| A straight line fitted to 60 months of a random walk, for 2,000 series whose steps have a standard deviation of 1 | Shuffled 5-fold validation reports a typical error of 2.06. The error over the next 12 months is 3.96. K-fold reports about half the real error. Repeating the last value gives 2.59, so the line is also the worse forecast |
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
The first two methods used 20,000 series per row and the last used 5,000. Each percentage has a standard error below
one percentage point. The trial simulated data from the fitted model. On other data, coverage could be higher or lower.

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
5. **Keep the calendar complete.** Forecasts and tests on past data need a row for every month. A month with no
   observations is a missing value, or zero if the caller says so. `Resampler` drops that month unless the caller asks
   for the [complete calendar](#1-periods-and-changes-m), so a lag of one row is safe only with that calendar.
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

These examples show a proposed overload for a damped trend with estimated settings and simulated paths.
For code you can run with supplied variances, see
[Add a trend and a season](../numerics/src/Axiotypic.Statistics.Forecasting/README.md#add-a-trend-and-a-season).
`Backtest.Run` asks for the season because a default of 12 would be wrong for quarters.

```csharp
var method = Forecasters.Structural(Trend.Damped, season: 12);
var report = Backtest.Run(method, income, horizon: 12, origins: 24, season: 12);
var totalError = report.Method.Total.MeanAbsoluteError;
var forecast = method.Fit(income).Forecast(horizon: 12, paths: 10_000, seed: 42);
var (low, high) = forecast.Total.GetInterval(level: 0.90);
```

```fsharp
let method = Forecasters.Structural(Trend.Damped, season = 12)
let report = Backtest.Run(method, income, horizon = 12, origins = 24, season = 12)
let totalError = report.Method.Total.MeanAbsoluteError
let forecast = method.Fit(income).Forecast(horizon = 12, paths = 10_000, seed = 42UL)
let struct (low, high) = forecast.Total.GetInterval(level = 0.90)
```

## Where each part goes

| Part | Project | Depends on |
| --- | --- | --- |
| Periods, lags, changes and rolling statistics | `Axiotypic.DataFrames` and `Axiotypic.Statistics` | Nothing new |
| Simple forecasts, tests on past data and the filter | `numerics/src/Axiotypic.Statistics.Forecasting` | DataFrames, Numerics, Statistics |
| Errors that allow for dependence | `Axiotypic.Statistics.Regression` | Modeling, Statistics |
| Exact splits of an amount | `Axiotypic.Globalization`, beside `Money` | Nothing new |

- Keep the tests on past data in Forecasting. A row can be forecast from several starting points, so the result does not
  fit `CrossValidationResult`, which holds one prediction for each row. Forward splits for MachineLearning's own
  estimators stay in the [machine learning plan](machine-learning-plan.md#feature-priorities).
- Simulated paths need their own operation number in
  [RandomStreamOperation](../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomStreamOperation.cs), which
  [several streams share](workplan.md#files-that-several-streams-change).

## Work in priority order

**S** is one pull request and **M** is two to four, as in the tracking issue. Parts 1 and 5 depend on nothing else here.

### 1. Periods and changes (M)

- Add quarters, and a first month for the financial year, to `Resampler`. Offer a complete calendar that marks empty
  periods as missing, or as zero if the caller says so. Keep the current result as the default, because callers may rely
  on it. Warn in its documentation that a lag of one row can then skip a month.
- A series of `decimal` or plain integers cannot hold a missing value. If a result needs one, throw an error, as the
  methods in Statistics do, and suggest `double` or `NaInt<T>`. This applies to lags and changes too.
- Let the caller give the date that the data runs to, and say when the last period ends after it. A half-finished month
  looks like a fall in income. Without that date, do not guess. A last entry on 3 April can belong to a complete month.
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

The changing level follows a random walk. Write `Q` for the variance of a change and `R` for the variance of an
independent measurement error. Both have normal distributions with mean zero. With fixed variances,
`Forecasters.LocalLevel(Q, R, initialLevel, initialVariance)` treats the supplied state as the prediction for the first
row. Each subsequent row adds `Q` before the observation. A gap keeps that prediction and contributes zero to the log
likelihood. The [finite Gaussian update](bayesian-compendium-plan.md#condition-a-gaussian-vector) handles each known
value once the state has finite variance.

With `Forecasters.LocalLevel(Q, R)`, the initial level is unknown. Its diffuse rank stays at one through leading
gaps. The first known reading sets the level and leaves variance `R`. The exact diffuse log likelihood includes
`−log(2π)/2` for that reading, with unit loading and no burn-in. All later updates have finite starting variance.

Given terminal variance `P`, the error variance at period `h` is `P + hQ + R`. The variance of the total through
period `h` is `h²P + h(h + 1)(2h + 1)Q/6 + hR`. Each future change affects all remaining periods. These normal
ranges condition on fixed variances. They exclude uncertainty about the choice of settings.

For estimated settings, Frank Buckley chose **weighted draws** after the
[comparison of four settings](https://github.com/axiotypic/axiotypic-dotnet/issues/235#issuecomment-8044976338).
Average over the settings by default and report the best single setting alongside the average. Weight each draw by
its likelihood times its prior density divided by its proposal density, in the same coordinates. Report the effective
count `1 / sum(w²)` and the largest normalized weight.

- Add a level, then an optional trend, damped trend and season, then known drivers. Require future values of each
  driver, because a forecast that uses demand needs a forecast of demand.
- Treat starting values and driver effects as unknown. Skip missing months without filling them in.
- Offer a log scale for series that grow in proportion. Report the mean as well as the median after converting back. They
  differ by 4.6% when the log errors have a standard deviation of 0.3.
- Refuse a season with too little history to estimate it, and say how much is needed.

**Done when** the worked example matches exactly, the Nile fit matches [the reference](#reference-values), and a
committed simulation reproduces the last column of the yearly total table within bounds set in advance.

#### Add a trend and a season

`Forecasters.Structural` takes the variances as known. For a level `μ`, slope `ν`, damping `φ`, seasonal effect `γ` and
a season of `s` rows, each row has the reading `y = μ + γ + ε`. The next row has `μ + ν + η`, `φν + ζ` and minus the sum
of the latest `s − 1` effects plus `ω`. The errors are independent and normal. Without a slope and a season this is the
changing level above, and it uses the same code.

- **State.** Hold one effect for each part of the season and the last `ω`. The next effect is then the one from `s` rows
  ago, less the last `ω`, plus a new one. This equals the sum above. For a season that never changes, some error
  variances are exactly zero until each part has a reading, and rounding that sum can make them negative.
- **Unknown start.** The state is a finite part plus an unknown combination of the columns of a basis. The first reading
  of each part of the season, and with a slope the first that repeats a part, removes one column. The other readings use
  the [state-space filter](../numerics/src/Axiotypic.Statistics.Forecasting/README.md#track-several-quantities-at-once),
  which also carries the finite part from the start.
- **Likelihood.** A reading that removes a column adds `−(log(2π) + log F)/2`, where `F` is the squared length of its
  loading on the basis. The basis has a unit column for the level, the slope and each of the latest `s − 1` effects at
  the first known reading. Rows before that reading add nothing. A program that starts at the first row instead adds
  `−log φ` for each of them.
- **History.** Require a known value in each part of the season, and with a slope one more in a part that has one.

Check forecasts, totals and likelihoods within 1e−9, relative above one, against two separate calculations. Check a
season of three with gaps to 1e−12.

#### Average over the settings of a trend and a season

Keep the gain `a` and the scale `s` of the level, with level variance `s a²` and measurement variance `s(1 − a)`. Add
slope variance `s b²` and season variance `s c²`. Then `a`, `b` and `c` are each the standard deviation of a monthly
change as a share of `√s`. Every setting in the ranges below has the same starting weight, and `s` has density
proportional to `1/s`.

| Setting | Range | Why it ends there |
| --- | --- | --- |
| Slope, `b` | 0 to 0.2 | At 0.2 the changes of the slope alone add about 20 `√s` to the error of a yearly total |
| Season, `c` | 0 to 0.5 | At 0.5 the usual monthly change of the season is half of `√s` |
| Damping, `φ` | 0.80 to 0.98 | Below, the slope fades within months. Above, it is close to a trend that never fades |

Zero is a valid answer for `b` and `c`. If the best setting is at an upper end, or more than a quarter of the weight is
in the top tenth of a range, still give the forecast and say that its range can be too narrow. Never widen a range of
settings silently. With two years of months the weight often stays spread out, so the flag misses many such series.

These weights are cautious. In a trial with 36 months or fewer, the 90% range held 97% to 99% of the yearly totals when
the slope and the season did not change. More starting weight on small changes gave narrower ranges, but held as few as
86% when they did change.

- **One regression for each setting.** The starting values are coefficients, and every later change and error is part of
  one covariance matrix. Use differences between neighboring readings if `a² + 2b` is at least 0.05, and differences from
  the first reading otherwise. Each kind loses digits where the other is good. The log likelihood at the fitted scale must
  stay within 1e−8 of the exact filter, for 16 to 480 months and at every corner of the ranges.
- **Which settings.** A pilot of 1,024 settings places a proposal: 80% normal bumps around the good settings and 20%
  uniform. Take 512 more, up to eight times, until a tenth of them count. A very smooth history needs that. One bump in
  eight is three times as wide and one is nine times, because a ridge of good settings has thin tails that few bumps
  reach. Each round places the proposal again for the next. Divide each weight by the density of its own round.
- **How to draw them.** Use a scrambled Sobol sequence, with a new scramble for each round, because runs of one sequence
  almost repeat each other. Take each coordinate from its distribution given the ones before it. If a coordinate chose
  the bump instead, the average would lose most of the accuracy of evenly spread points.
- **When the average has settled.** Double from 256 to 4,096 settings, with new ones each time. Two doublings in a row
  must leave both ends of the 90% range for the year within 0.5% of its width. Keep the limits on the effective count
  and the largest weight from the level. Then average over the settings of all rounds, which must keep those limits
  together. If the rounds run out, there is no average.
- **Best single setting.** Search from the eight best pilot settings. If a hundredth of the range of the damping costs
  more than 10 in log likelihood, the peak is a thin bent ridge. Then search over the other settings, and fit the
  damping again at each one. Accept a setting only if a new search from it and moves along each axis find nothing
  better, and give the exact filter there. Otherwise report that the search did not settle.
- **Exact fits.** If the starting values alone explain the history at any damping in the range, no setting has a scale.
  Refuse the history.

Against a separate calculation with 65,536 settings, require both ends of the range within 0.5% of its width and the best
log likelihood within 1e−6.

#### Estimate the variances

The best single setting maximizes the exact diffuse likelihood. Let `a` be the steady-state gain and `s` the
steady-state one-step innovation variance. Then `Q = s a²` and `R = s(1 − a)`. The actual gain can vary at the
start and after a gap. Try both endpoints, including a constant level at zero and a noiseless random walk at one.
Require at least three observed readings. A constant history has no positive scale estimate.

Let `n` count observed readings and `m = n − 1` count finite innovations. At unit scale let `D` be the sum of
log innovation variances and `B` the sum of squared residuals divided by their innovation variances. The log
likelihood is `−(n log(2π) + D + m log s + B/s)/2`. At each gain the maximizing scale is `B/m`. Search the
profile on 65 points clustered at the endpoints and check against a doubled scan. Refine local optima and
check one-sided scores at both boundaries. Report unresolved ties or exhaustion of 1,024 distinct evaluations.

Keep the hand example exact and small batch comparisons within 1e−12 absolute. For the 100 Nile readings use
statsmodels with exact diffuse initialization and zero burn-in. The
[reference environment](../numerics/test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/LocalLevel/pyproject.toml)
pins the version. The two checks answer different questions.

| Check | Target | Limit |
| --- | --- | --- |
| Supplied R = 15,099 and Q = 1,469.1 | Log likelihood −633.4645636488787 and published −633.4646 | 1e−9 and 0.00005 absolute respectively |
| Estimated measurement and level variances | R = 15098.51832409628 and Q = 1469.176360309515 | 1e−8 plus 1e−7 times each reference magnitude |
| Maximum log likelihood | −633.464563636246 | 1e−9 absolute and more than 1e−8 above the fixed result |
| Derivatives with respect to log R and log Q | Both zero | 1e−5 absolute each |

#### Average over settings

Use a flat initial location, a uniform prior on gain from zero to one without endpoint masses and independent
scale density proportional to `1/s`. Require four observations for finite posterior variance means. After
integrating out scale, the target density is proportional to `p(a) exp(−D/2) B^(−m/2)`. For each path draw
one gain and one conditional scale `B/χ²(m)`. Compare Beta(2,2) and Beta(½,½) gain priors at 24 and 36 months.
Test concentration at 120 and 240 months.

Freeze a proposal mixing 80% normalized piecewise linear pilot density with 20% uniform density. Use stratified
midpoints of its cumulative distribution. Divide by the full proposal density, include any change of coordinates
once and normalize in log space. Double from 128 to 4,096 draws, using a fresh estimate at each size. Require
two consecutive doublings to pass all these checks.

- The effective count is at least `max(64, 0.1 N)` and the largest weight at most `min(0.02, 10/N)` for N draws.
- Mean gain changes by at most 1e−4. Neither variance mean changes by more than 1e−3 of their combined mean.
- For the first month and the next twelve months together, changes in the mean and both 90% endpoints are at
  most 1e−4 of the new interval width. Require equality for a zero width.

Report the diagnostics and an unstable fit if work runs out. Never silently switch to the best setting.
For fixed weights check total mass to 1e−14 and small examples of moments and probabilities to 1e−12 absolute.
Against independent integration require mean gain and endpoint probabilities within 2e−4, variance means within
0.2%, and the level and endpoints within 0.05% of the corresponding 90% width. Check separated mode masses
within 0.005 absolute. For simulated endpoints compare counts at eight mixture quantiles using 65,536 paths
and two-sided exact binomial limits with 1% family error.

#### Simulate joint paths

Path `i` of a run draws from its own stream, `PhiloxStreams.Create(seed, NumericsForecast, run, i)`. It takes one uniform
value for the setting and one for the scale, then a normal value for the level at the last row. Each month then takes
one normal value for the change and one for the reading. All months on a path share the setting and the scale. This order
is permanent, so a longer horizon or more paths keep the earlier values and the number of workers cannot matter.

Take the total of each path first, and then its mean and quantiles. An average that did not settle has no paths. A
backtest cannot pass a seed, so `Forecast(horizon)` draws 10,000 paths with a seed of zero.

#### Verify annual coverage

Start at zero, add an independent standard normal surprise to the previous level for each reading and move
the level by 0.3 times that surprise. Use 5,000 independent histories per row. Compare the next twelve months'
realized total with the central 90% range from whole paths. Record seeds and runs, include every series and
investigate any missing forecast. Report the integrated calculation, best setting and both simple forecasts too.

| History | Published coverage | Acceptable covered totals out of 5,000 |
| ---: | ---: | ---: |
| 24 months | 92% | 4,486–4,701 |
| 36 months | 91% | 4,432–4,656 |
| 60 months | 90% | 4,378–4,610 |
| 120 months | 90% | 4,378–4,610 |

Allow every historical count that rounds to the published percentage, including both ties. For each such count
and the new count, condition on their sum in 10,000 trials. The new count has a hypergeometric distribution
under equal coverage. Accept if twice the smaller inclusive tail probability is at least 0.01/4 for any
admissible historical count. This allows for both simulations and controls family error at 1% over four rows.

### 4. Regression errors for data in time (M)

- Add standard errors that allow for unequal variance, for dependence within groups of rows and for dependence between
  nearby months. Start from the
  [published recommendations](https://scholar.harvard.edu/sites/scholar.harvard.edu/files/stock/files/lazarus_lewis_stock_watson_har_inference_recommendations_for_practice_jbes_2018.pdf)
  for the last of these, and use their equal-weighted cosine method. It allows for slow drifts that neighboring months
  share. For n rows it takes 0.4 n^(2/3) cosine terms, rounded down, and a t distribution with that many degrees of
  freedom. That is 9 for 120 months.
- Add a bootstrap that draws blocks of neighboring rows.
- Ask for the period of each row when the caller picks the cosine method or the block bootstrap. Both depend on the order
  of the rows. Refuse rows that are out of order or skip a period. A fit needs complete rows, so a caller may have
  dropped an empty March, which makes February and April neighbors.
- Let the caller choose the method by name. Use the current errors when they choose none, and never switch without being
  asked. Name the method in the result.

The trial used 120 months and 10,000 series. The driver and the errors each had a correlation of 0.8 between neighboring
months. The current 95% interval for the slope held the true value in 65% of cases. The cosine method held it in 90%, so
it helps but does not cure short histories. With the same rows in a random order it held only 68%.

**Done when** R's `sandwich` package agrees on the errors for unequal variance and for groups, a
separate script agrees on the cosine method, and a simulation reproduces the 65% and the 90%.

### 5. Exact splits of an amount (S)

- Split a `Money` amount into equal or weighted parts that add up to the total. Round to the minor unit of the currency,
  and give the leftover units to parts by a stated rule.
- Refuse two cases unless the caller settles them. Whole cents cannot add up to an amount such as 100.005 dollars, which
  `Money` can hold, so the caller rounds it first. An amount with no currency has no minor unit, so the caller gives the
  number of decimals.

**Done when** 100.00 in three parts gives 33.34, 33.33 and 33.33, and the parts of generated amounts in whole minor units
always add up to the total. The generated cases include weights, negative amounts and currencies with zero or three
decimals.

### 6. Distributions for uncertain inputs (S)

- Add triangular and log-normal distributions to Statistics, for a low, likely and high estimate and for amounts that
  cannot be negative.
- Write a guide that combines them with a forecast to give a range for a yearly surplus, in C# and F#.

**Done when** SciPy agrees on the density, probabilities and quantiles, and the guide's code runs in CI.

## Reference values

| Reference | Use |
| --- | --- |
| [Annual flow of the Nile](../numerics/test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/README.md#check-the-nile-likelihood), 100 values | At the published variances of 15,099 and 1,469.1, statsmodels gives a log likelihood of −633.4646 with an exact diffuse start |
| [Exact error variances](https://ideas.repec.org/a/jof/jforec/v24y2005i1p17-37.html) for exponential smoothing | Check the monthly ranges at known settings |
| statsmodels and a 60-digit regression in mpmath | [Check trends, seasons and missing months](../numerics/test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/README.md#trend-and-season). A further check could use `KFAS` in R. |
| Simulated series with known settings | Check how often the ranges hold the outcome, for months and for totals |

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). A monthly series with a season
is still needed. Choose one by the rules in
[Where real data comes from](numerical-validation.md#where-real-data-comes-from).

## Later or elsewhere

| Feature | Why not now |
| --- | --- |
| ARIMA models | Add them if tests on real series show that the filter falls short |
| Forecasts for departments that must add up to a total | Adding up the lowest level works from the start. Better methods need the joint errors between series |
| Holiday calendars | Accept a count of working days from the caller as a driver |
| Loan schedules | Small, but wait for a user. The last payment must absorb the rounding |
| Many short series at once | Pooling them is a good use of [hierarchical models](hierarchical-formulas.md) in Bayesian. Design it after part 3 |
| Option pricing, yield curves, volatility and portfolio choice | A different audience. [QLNet](https://www.nuget.org/packages/QLNet), a port of QuantLib, covers pricing and yield curves |

## Decisions

Accepting the plan settled three choices:

1. Forecasting is in scope.
2. One filter is the engine. It means less code and fewer disagreements between methods. Exponential smoothing alone
   would be quicker to build.
3. Forecasting is its own library in the `numerics` family.

Part 5 settles its two small choices. For part 3, the comparison of weighted draws and NUTS found similar coverage
of the yearly total with four settings. Frank Buckley chose weighted draws. They keep fitting within Forecasting
and avoid a dependency on Bayesian. [The model design](#average-over-settings) specifies the priors,
refinement limits and response to unstable estimates.
