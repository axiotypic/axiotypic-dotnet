# Score held-out data

[Leave-one-out scores](Model-comparison.md#compare-predictive-accuracy) estimate how a model predicts one row that it has
not seen. Use this guide when a row is not the right unit, when a score has a warning, or when time decides what the model
may know. It also checks whether the predictions are calibrated.

## Score an entire new group

Leaving out one visit predicts another visit for a participant whose other visits are known. Leaving out the whole
participant predicts a new participant. `ByGroup` sums the row terms at each draw, so it still uses the effect fitted
to that participant. If the visits say a lot about the effect, the importance weights can be unreliable.

Instead, average over the effect that a new participant could have. Here each participant has two visits, a shared
normal effect with standard deviation 0.6 and independent noise with standard deviation 1. Name the effect in
`averageOver`:

```csharp
using Axiotypic.Statistics.Bayesian;

double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
int[] ids = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
const int groups = 6;
const double tau = 0.6;
var visits = new Model();
var mu = visits.Parameter("mu", new Normal(0, 1));
var z = visits.Parameter("z", new Normal(0, 1), new Dimension("group", groups));
visits.Observe("y", new Normal(mu + tau * z[ids], 1), y);
var fit = visits.Sample(new NutsOptions(3513));
var averaged = visits.LogLikelihood(fit, "y", averageOver: "z");
var loo = averaged.Loo();
var waic = averaged.Waic();
```

```fsharp
open System
open Axiotypic.Statistics.Bayesian

let y = [| -0.8; -0.4; 0.1; 0.5; -0.6; 0.2; 0.9; 0.3; -0.1; 0.3; 0.5; -0.3 |]
let ids = [| 0; 0; 1; 1; 2; 2; 3; 3; 4; 4; 5; 5 |]
let visits = Model()
let mu = visits.Parameter("mu", Normal(0., 1.))
let z = visits.Parameter("z", Normal(0., 1.), Dimension("group", 6))
let center = mu + 0.6 * z[ReadOnlySpan ids]
visits.Observe("y", Normal(center, 1.), ReadOnlySpan y)
let fit = visits.Sample(NutsOptions 3513UL)
let averaged = visits.LogLikelihood(fit, "y", averageOver = "z")
let loo = averaged.Loo()
let waic = averaged.Waic()
```

At each draw of the other parameters, the call multiplies the likelihoods of both visits at one value of the effect. It
then averages those products over the normal prior of the effect. Averaging each visit separately would give the visits
independent effects.

- **Which effects it accepts.** The effect has a normal prior and one value for each group, and each row uses one of
  those values. Name the parameter, or a named calculation that multiplies it by a standard deviation. For
  `GroupEffects("child", ...)` with only an intercept, the name is `child.intercept.effect`.
- **What it refuses.** A new group must need nothing else. So the call throws an exception if the rows of a group share
  a second effect, such as a slope, or if another response, prior or factor uses the same effect.
- **Accuracy.** The call adds up points at equal steps around the peak of each group. It halves the steps until that
  changes the logarithm by no more than 1e-6 and a shifted set of points agrees. If it cannot reach that, it throws an
  exception. A likelihood with a jump does this, and so does one with a very narrow peak on top of a wide one.
- **Mixtures.** A mixture of precise and coarse measurements can have a narrow peak on the side of a wide one. The call
  checks each part of a mixture that you add up with `Functions.LogAddExp` or `Functions.LogSumExp`, so it does not miss
  such a peak. The steps must then fit the narrow peak. That takes about 2,300 points for a peak 70 times as narrow as
  the wide one, and 21,000 for one 700 times as narrow. Beyond about 1,000 times, the call throws an exception.
- **Its limit.** It looks for one peak, and gives no error if it misses another that is far away, with almost nothing
  between them. It can also miss a narrow peak on the side of a wide one if you calculate the likelihood in another way,
  such as `Log(Exp(x) + Exp(y))`.
- **Time.** It runs on one thread. In a trial with 500 people, 20 yes or no answers each and 1,000 draws, it took about
  8 seconds. A likelihood with corners, such as Laplace noise, needs many more points and takes longer. The call checks
  the cancellation token at each draw.

For any other effect, calculate the averages yourself and pass them to `PointwiseLogLikelihood.FromValues`. It copies
finite log likelihoods in **[chain, draw, unit]** order, including all constants. Supply the original responses in row
order and, for binomial data, the original `trials`. Use `LikelihoodKind.Probability` for log probabilities. Omit
`groups` for one term per row. Otherwise supply one key per row and one term per distinct key in first-appearance order.
The same comparison checks apply even if every group has just one row.

Check the Pareto diagnostics again. If you calculated the averages yourself, also check their error, for example with
more points. If a unit still has a warning, fit without it. Supply the log of the mean held-out likelihood under that
fit. For example, we can refit without participant 0 analytically. Each remaining pair has mean with variance
`tau² + 1/2` about the population mean. Updating its standard normal prior gives the following predictive score for the
omitted pair.

```csharp
var variance = tau * tau + 0.5;
var posteriorVariance = 1 / (1 + (groups - 1) / variance);
var centerWithoutFirst = posteriorVariance * y.Skip(2).Sum() / (2 * variance);
var sum = y[0] + y[1] - 2 * centerWithoutFirst;
var difference = y[0] - y[1];
var v = 1 + 2 * (tau * tau + posteriorVariance);
var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - (difference * difference + sum * sum / v) / 4;
var revised = loo.WithExactRefits(new Dictionary<int, double> { [0] = exact });
```

Use the reported `Unit` as the key. `WithExactRefits` returns a new score, recalculates totals and standard errors,
and marks each replaced unit with `IsExactRefit`. It clears that unit's warning and Pareto k. Check `ExactRefitCount`
on the score and `HasExactRefits` on a comparison.

## Refit warned LOO units

For one independent scalar response with common distribution inputs, let the model remove each warned row
or group in turn. Start from a checked full fit. Reserve a range of seeds separate from the original fit.

```csharp
var report = model.RefitFlagged(loo, new NutsOptions(7150), workers: 2);
Console.WriteLine(report);
```

```fsharp
let report = model.RefitFlagged(loo, NutsOptions(7150UL), workers = 2)
printf "%O" report
```

`Original` keeps every score and Pareto warning. `Score` replaces only units whose training fit passed
`CheckSampling` and gave a finite log predictive density. For a group the calculation sums log likelihoods
within each draw, then takes the log of the mean joint likelihood across draws. A replacement still has Monte
Carlo error. It supplies neither a predictive percentile nor an estimate of a posterior quantity.

Inspect `attempt.Check.Findings` and `attempt.Check.Unavailable` when a check ran, and `attempt.Failure` if
building, fitting or scoring stopped. Cancellation returns completed work. `Canceled` and `NotStarted` identify
unfinished units. Their warnings remain. There are no retries or partial draws. Check `report.IsComplete`
before relying on the revised total.

Each fit runs its chains on one worker. Its seed is the base seed plus the original zero-based score position,
including positions without warnings. The library rejects overflow and overlap with the original fit. Reserve
the range across separate calls yourself. The optional `progress` callback runs synchronously on worker threads,
one call at a time. Completion order does not change the order or streams in `Attempts`.

Use `model.LeaveOut(loo, unit)` to build a training model for a selected unit, even one without a warning.
Pass the original `Unit` key, which can differ from the row index. Automatic deletion requires fixed priors and
inputs independent of the withheld data. It refuses row-dependent inputs, custom likelihoods, `AddLogDensity`,
multiple observation factors, joint Gaussian process observations and scores supplied with `FromValues`.

For learned transformations, use `loo.RefitFlagged(options, rebuild)` or call `rebuild(loo.LeaveOut(unit))`
for one unit. The [C# and F# examples](samples/Refits)
fit a center on `split.Training(x)` and apply it to `split.HeldOut(x)`. Supply columns in original row order.

Build a fresh model with any other training factors and call `split.Prepare(model, trainingLaw, heldOutLaw)`.
It supplies the responses and any corresponding trial counts or reporting ranges. Both laws use the same
parameters. Keep withheld information out of other responses, priors and derived inputs. The library cannot
check how you calculated a scalar constant or aligned an external column. Make parallel builders thread-safe.

## How much does a row change a posterior mean?

A reliable predictive score can accompany an influential observation. Choose the rows by key, including
ones without a warning. Start from the original row-wise LOO score and the posterior that supplied it.
For a common normal mean named `mu`, use the observation target supplied to `model.IdentifyObservations`.

```csharp
var quantity = new InfluenceTarget(observations, "mu", "mean length in cm");
var report = loo.Influence(fit, quantity, ["a", "b"], new NutsOptions(7150), model.LeaveOut);
Console.WriteLine(report);
```

```fsharp
let quantity = InfluenceTarget(observations, "mu", "mean length in cm")
let keys = [| "a"; "b" |]
let report =
    loo.Influence(fit, quantity, System.ReadOnlySpan keys, NutsOptions 7150UL, fun split -> model.LeaveOut split)
printf "%O" report
```

`Change` is the omitted mean minus the full mean. Both summaries include Monte Carlo standard errors.
Use the same scalar and scale in both fits. When you center a predictor separately in each fit, the intercepts
refer to different predictor values. Compare predictions at a fixed value instead. The library checks the scalar
name, shape and role. You are responsible for the calculation and its units.

The [batch examples](samples/Workflow) use an explicit builder for row-dependent inputs. They pass `requiredPopulations`
to `InfluenceTarget` because both processes must remain represented. A deletion that removes the last member of a
required population fails with an explanation. Group labels used for display have no effect on deletion.

The full fit must pass `CheckSampling`. Results follow request order, and seeds follow original row positions.
As with `RefitFlagged`, reserve a fresh seed range for each run. A failed, canceled or unstarted row has no
omitted estimate or change. Read `row.Attempt.Original` for the original score and Pareto warning and
`row.Attempt.Check` and `row.Attempt.Failure` for diagnostics. Influence never supplies a replacement score.

## Predict new participants with grouped cross-validation

Cross-validation and forecast validation require one scalar response per row. A row of category counts is a joint
response, even with just two categories. For two categories, model the first count out of the row total with
[`BetaBinomial`](Likelihoods.md#divide-a-total-among-categories).

Give `CrossValidate` one fold key per row in the original order. It fits once per distinct key, leaving out every
row in that fold. By default it scores each row separately. Supply `units` to score several rows jointly. A unit
must lie entirely within one fold. Display groups have no effect on either choice.

For the six participants above, hold out two participants at a time. Rebuild the participant indices using only
the four training participants. The [C# and F# programs][group-folds] define the visit model and its builder.

```csharp
int[] folds = [10, 10, 10, 10, 20, 20, 20, 20, 30, 30, 30, 30];
var report = visits.CrossValidate("y", folds, new NutsOptions(72100), units: ids, rebuild: Rebuild);
Console.WriteLine(report);
```

```fsharp
let folds = [| 10; 10; 10; 10; 20; 20; 20; 20; 30; 30; 30; 30 |]
let report =
    visits.CrossValidate("y", System.ReadOnlySpan folds, NutsOptions 72100UL, units = ids, rebuild = rebuild)
printf "%O" report
```

Each fold's score sums the joint scores of its participants. Read `report.Pointwise` for the fold, unit key and
score of each participant, as in the [grouped examples][group-folds].

Automatic deletion has the same restrictions as `LeaveOut`. Use `split.Prepare` for training and held-out
laws that factor by row given the training draw. The score sums the log likelihoods within each unit before
averaging likelihoods over draws. Learn transformations on `split.Training(column)` and reuse them for prediction.

For a new participant, use `split.PrepareJoint` with a continuous training law. Its callback returns one joint
log density per unit and population draw. Here `unit.NormalLogDensity(draw["mu"], 1, 0.6)` integrates one fresh
normal intercept shared by all visits. It requires neither a fitted participant effect nor another random stream.

When visit times differ, the [VisitTrends example][visit-trends] fits a level and a slope. Use the training
center again for prediction. The two means follow `unit.Rows`, which gives original row indices even when visits
from several participants are interleaved. The new participant still gets one shared effect.

```csharp
var level = draw["level"];
var slope = draw["slope"];
double Expected(int row) => level + slope * (day[row] - center);
return unit.NormalLogDensity([Expected(unit.Rows[0]), Expected(unit.Rows[1])], 1, 0.6);
```

```fsharp
let expected row = draw["level"] + draw["slope"] * (day[row] - center)
let means = [| expected unit.Rows[0]; expected unit.Rows[1] |]
unit.NormalLogDensity(System.ReadOnlySpan means, 1., 0.6)
```

Inspect `report.Attempts` for the fold keys, streams, sampling checks and failures. The first fold seen uses
the supplied seed and each subsequent fold adds one, regardless of labels or worker order. Reserve a fresh range
for each run. A failed or interrupted fold contributes no scores. Other successful units remain available, and
`report.Elpd` is available only when every fold succeeds.

## Validate a forecast against later observations

Put one observation per period in time order. Use `IdentifyObservations` to declare unique keys, the response scale and
what will be known at each origin. The following model has a common mean and known noise. It can use the automatic
builder. For a regression with a learned center, see the [C# and F# forecast examples](samples/ForecastOrigins).

```csharp
double[] readings = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, 3.4, 1.8, 2.1];
var keys = Enumerable.Range(1, readings.Length).Select(i => $"week{i}").ToArray();
var model = new Model();
var mu = model.Parameter("mu", new Normal(0, 1));
model.Observe("y", new Normal(mu, 1), readings);
model.IdentifyObservations(new ObservationTarget("y", keys, "reading", "past weeks", "two weeks"));
var report = model.ValidateForecasts("y", horizon: 2, origins: 4, new NutsOptions(72200));
Console.WriteLine(report);
```

```fsharp
let readings = [| -0.3; 0.4; 1.2; 0.2; 0.7; 1.2; 1.2; 1.5; 3.4; 1.8; 2.1 |]
let keys = Array.init readings.Length (fun i -> $"week{i + 1}")
let model = Model()
let mu = model.Parameter("mu", Normal(0., 1.))
model.Observe("y", Normal(mu, 1.), System.ReadOnlySpan readings)
model.IdentifyObservations(ObservationTarget("y", System.ReadOnlySpan keys, "reading", "past weeks", "two weeks"))
let report = model.ValidateForecasts("y", 2, 4, NutsOptions 72200UL)
printf "%O" report
```

The schedule follows [Forecasting][forecast-backtest]. The first origin is week 6. Its exclusive
`TrainingCutoff` is 6, so the fit uses rows 0 through 5 and predicts rows 6 and 7. Each origin adds one
training row. `Keys` identifies the next two weeks, `Predictions` gives their means when available and `Elpd`
scores the two responses jointly. Later observations never enter an earlier fit.

For changing inputs, pass a builder to `ValidateForecasts`. Use `split.Prepare` and fit each transformation on
`split.Training(column)`. Keep rows in time order and limit predictors to information available at the origin.
Future calendar dates can be known then. Later outcomes cannot.

The first origin uses a full fit. Later origins reweight the last checked fit by the ratio of the two
training densities at each draw. This accounts for changes to earlier factors when a transform changes.
Check `Weights` for the Pareto tail diagnostic and effective sample size. A failed tail check, too little
effective sample size, incompatible coordinates or a non-finite ratio triggers a full refit. Inspect
`RefitReason`, `Check` and `IsReplacement` together. Use `refitEveryOrigin` to check against full fits.

A failed or canceled origin keeps its key and stream reservation. The total requires every window to
succeed. `ElpdDifference` checks the observations, cutoffs, horizons and conditioning rules before subtracting
two totals. Only two of these four windows can be chosen without sharing an outcome. Even those windows share
training history, so `StandardError` is unavailable.

## Replay forecasts at specified cutoffs

Use [BatchForecasts][batch-forecasts] to replay decisions at selected times. Each cutoff counts the
rows available for training. The next two rows form the forecast window. For example, cutoff 5 uses
rows 0 through 4 and scores rows 5 and 6. The schedule below stays fixed when later rows arrive.

```csharp
var replay = model.ValidateForecastsAt("passes", 2, [4, 5, 8], new NutsOptions(72220));
```

```fsharp
let cutoffs = [| 4; 5; 8 |]
let replay = model.ValidateForecastsAt("passes", 2, System.ReadOnlySpan cutoffs, NutsOptions 72220UL)
```

Supply strictly increasing positive cutoffs. Every window must fit in the series. A gap skips forecast
origins only. All earlier observations still enter the next training fit. The report keeps the target
through the last forecast window, here batch 10. To compare two reports, every cutoff must agree.

## Check calibration with LOO

The leave-one-out probability integral transform (LOO-PIT) estimates where each observed value falls among predictions
made without that observation. It requires one scalar per row, with no missing measurements. Simulate a response at
every posterior draw. Use the row likelihoods and keep the predictions in the same order.

```csharp
var rows = visits.LogLikelihood(fit, "y");
var predictions = new TensorSpan<double>(new double[fit.Chains * fit.Draws * y.Length],
    [fit.Chains, fit.Draws, y.Length]);
visits.Simulate(fit, seed: 37)["y"].CopyDrawsTo(predictions);
var pit = rows.LooPit(predictions);
foreach (var row in pit)
    Console.WriteLine($"Row {row.Unit}, PIT {row.Value:F3}, Pareto k {row.ParetoK:F3}, warning {row.HasWarning}");
```

For continuous data the value is the weighted fraction of predictions at or below the observation. For counts, pass
one independent uniform draw per row as the second argument. The result is the weighted fraction strictly below the
observation plus that draw times the fraction tied. For a reported count range, the tied fraction includes both
endpoints and every count between them. This [randomization](https://doi.org/10.1080/10618600.1996.10474708) fills
each step of the distribution. [ArviZ Stats 1.4.0][arviz-pit] also randomizes ties for continuous predictions,
so its result can differ when a prediction equals the observation.

Well-calibrated values should look roughly uniform. Many values near 0 and 1 can indicate predictions that are too
narrow. Inspect `HasWarning` before interpreting a value. LOO-PIT uses the same Pareto fit as `Loo`. Draws with equal
likelihood share their combined weight equally, even if their predictions differ. LOO-PIT needs the observed values.
A refitted log score alone cannot correct a percentile.

To check the PIT values together, pass the total number of simulated responses **per observation**. For continuous
data, give a fresh seed for the [finite simulation correction](Predictions.md#read-the-calibration-report).

```csharp
var report = pit.CheckCalibration(fit.Chains * fit.Draws, seed: 38);
Console.WriteLine(report);
```

```fsharp
let report = pit.CheckCalibration(fit.Chains * fit.Draws, 38UL)
printfn "%O" report
```

For counts, call `pit.CheckCalibration(fit.Chains * fit.Draws, uniforms)` with the same uniforms you passed to
`LooPit`. The report preserves every row with a Pareto k warning in `ParetoWarnings`, including rows outside the
leading three. Check these warnings even when the test does not reject. To repair a suspect percentile, use actual
predictions for the omitted observation from the refitted model.

[group-folds]: samples/GroupFolds
[visit-trends]: samples/VisitTrends
[batch-forecasts]: samples/BatchForecasts
[forecast-backtest]: ../numerics/src/Axiotypic.Statistics.Forecasting/README.md#test-a-method-on-past-data
[arviz-pit]: https://github.com/arviz-devs/arviz-stats/blob/v1.4.0/src/arviz_stats/base/diagnostics.py#L508-L553
