# Forecast two weeks from each of four starting points

Run the [C# program](ForecastOrigins.cs) or the [F# script](ForecastOrigins.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/ForecastOrigins/ForecastOrigins.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/ForecastOrigins/ForecastOrigins.fsx
```

Each run has its own table. Each row gives the origin, number of training rows, time center, method and joint log
score. `Mean +1` and `Mean +2` predict the readings one and two weeks after the origin.
At the first origin the model uses weeks 1 through 6 to predict weeks 7 and 8. The [Forecasting schedule][backtest]
moves forward one week at a time, with four origins and a horizon of two periods.

## Learn the time center from the available history

Use calendar time 0 through 10. The mean response is an intercept plus 0.2 times centered time, with independent
normal noise of standard deviation 1. The intercept has a standard normal prior. At each origin the builder
calculates the center from `split.Training(time)` and applies it to both the training and forecast dates.
The calendar dates are known in advance.

The first run starts with a full fit. For each later origin, evaluate the current and previous training densities
at the draws from the last full fit. Use their ratio to update the weights. The change of center affects every
training likelihood, including those for weeks already seen. A ratio using just the new week would miss this.

Require the Pareto tail check to pass and the weights to have an effective sample size of at least 4,480 out of
8,000 retained draws. This threshold illustrates the choice to refit. It measures weight concentration before
accounting for serial dependence. On rejection, keep the weight diagnostics and fit the entire history at the
current origin. The second run requests full fits at every origin.

| Origin | Training rows | Forecast weeks | Method | Joint log score | Full fit | Analytic |
| --- | --- | --- | --- | ---: | ---: | ---: |
| Week 6 | 1–6 | 7–8 | fit | -1.970043 | -1.970043 | -1.969249 |
| Week 7 | 1–7 | 8–9 | weighted | -3.439986 | -3.438380 | -3.432449 |
| Week 8 | 1–8 | 9–10 | weighted | -3.450219 | -3.430735 | -3.444071 |
| Week 9 | 1–9 | 10–11 | refit | -1.942084 | -1.942084 | -1.939871 |

The programs reserve seeds 72200 through 72203, with four chains, 500 warm-up draws and 2,000 retained draws per
chain. All runs reuse that schedule for comparison. The last forecast uses the same refit seed in both methods.

## Change week 9

The third run changes the ninth reading from 3.4 to 4.0. The forecast at week 6 and its score stay fixed.
At weeks 7 and 8 the means stay fixed but the score changes because week 9 lies in each forecast window.
At week 9 the changed reading enters training for the first time. The next two predictions both change.

Only two windows can be chosen without sharing an outcome. Even these share training history. The report leaves
the standard error unavailable. Inspect each attempt's `Status`, `Weights`, `RefitReason`, `Check` and `Failure`
before using the total.

## Check the predictions analytically

For the first `n` weeks centered time sums to zero. The intercept posterior has variance `v = 1 / (n + 1)`
and mean `m = v × sum(training readings)`. Add 0.2 times each centered forecast date to `m` to get its
forecast mean. Let `x` and `w` be the two readings minus those means. The readings share the uncertain intercept.
With `q = 1 + 2v`, their joint log predictive density is

```text
−log(2π) − log(q)/2 − ((x − w)² + (x + w)²/q)/4
```

The sample test checks both programs against this calculation and compares the first two runs directly. The
prespecified absolute tolerances for Monte Carlo error are 0.05 for each mean and 0.10 for each joint log score.

[backtest]: ../../../numerics/src/Axiotypic.Statistics.Forecasting/README.md#test-a-method-on-past-data
