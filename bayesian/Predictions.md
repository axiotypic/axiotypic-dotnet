# Predict and check outcomes

Use the draws to predict an average, simulate new data or check whether the model could have given the data you saw.
The examples need `using Axiotypic.Statistics.Bayesian;` and `using Axiotypic.Statistics.Modeling;`.

## Predict means and simulate outcomes

Continue the [Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression), where
`target` is the compiled model. `Model` and its immutable `CompiledModel` snapshot both expose the following operations.
Use the compiled snapshot for repeated calls on a fixed graph.

```csharp
var prior = target.SamplePrior(draws: 1000, seed: 91);
var before = target.Simulate(prior, seed: 92);
var fit = target.Sample(new NutsOptions(93));
var means = target.PredictExpectedResponse(fit);
var after = target.Simulate(fit, seed: 94);
double predictedMean = means["y"].ChainValues(0)[20, 2];
double replicatedValue = after["y"].ChainValues(0)[20, 2];
```

- `SamplePrior` draws every parameter from its prior in declaration order, then evaluates the named calculations. A
  conditional prior sees the preceding draws, including shared scales and group effects. It ignores observations. A free
  parameter, a custom log factor or a custom prior without a draw function prevents this, because a density alone does
  not say how to draw a value.
- `PredictExpectedResponse` returns deterministic calculations and the conditional mean of each response on its
  observed scale. For binomial and beta-binomial data this is trials times mean probability. Use `spec.PredictMean(beta)`
  in a named deterministic calculation for the probability per trial. Another continuous response has the mean of
  [its distribution](Likelihoods.md#fit-continuous-data).
- `Simulate` draws each response once per joint draw. Gaussian process responses preserve the joint covariance.
  Other continuous outcomes are independent between rows, given the parameters. Binomial and beta-binomial outcomes
  use their own trial counts and Poisson outcomes use their exposure-adjusted means. Count generation uses Numerics'
  `NextBinomial` and `NextPoisson`. An invalid scale, non-finite predictor or unrepresentable count stops simulation.
  Observations and ordinary `Outcome` declarations share a stream per chain, so adding one can change later draws.
  `OutcomeWithNewGroups` uses a separate stream per joint draw, even when every key is fitted. Appending one preserves
  earlier simulations with the same source and seed.

`PriorDraws` has one chain of independent draws. `Predictions.Source` retains the original prior or posterior and the
outputs keep its weights and joint indices. Use `ChainValues` for [draw, observation] and `CopyDrawsTo` for [chain,
draw, observation]. Retain all parameter blocks when using `Keep`. Draws in memory work only with the model that made
them, even if another model has the same names. [Reloaded draws](Saved-draws.md) also work with a model that you
declare again in the same way. A prediction cannot be supplied as new parameter draws. Simulation never updates the fit.

## Predict at new rows

Declare `Outcome` on the same model to add future responses without dummy observations. This example uses `design`,
`counts`, `effects` and `logistic` from the [logistic regression](Likelihoods.md#compile-logistic-regression). Supply
the actual number of new trials.

```csharp
var fitted = logistic.Sample(new NutsOptions(123));
var frame = new Axiotypic.DataFrames.DataFrame();
frame.Add(Axiotypic.DataFrames.Series.Create([2d], name: "x"));
var rows = design.Schema.Transform(frame);
logistic.Outcome("future", counts, rows, effects, trials: [20]);
var futureMeans = logistic.PredictExpectedResponse(fitted)["future"];
var simulatedCounts = logistic.Simulate(fitted, seed: 124)["future"];
```

The new outcome appears alongside the training responses. Earlier compiled snapshots remain unchanged.
Supply fresh offsets or log exposures if training used them, and the standard deviation for Gaussian regression. As in
`Observe`, `varying` takes group effects and `additionalPredictor` takes deviations of your own. `PredictMean` takes both
too, for the mean or probability of the same rows. For any other mean, use `Outcome(name, new Normal(mean, sd), count)`.
`Outcome` takes any other continuous distribution in the same way. To use the same inputs for several predictions, see
[Choose the inputs of a regression](Likelihoods.md#choose-the-inputs-of-a-regression).

With a Beta(12, 12) posterior on a rate, the expected number in 20 trials has variance 4.
The simulated count has variance 8.8 because it also includes the conditional variance, averaging 4.8.

## Predict with an earlier fit

Adding `Deterministic`, `Outcome` or `OutcomeWithNewGroups` leaves the fitted density unchanged. Adding data with
`Observe` or a factor with `AddLogDensity` changes it. After such a change, `PredictExpectedResponse`,
`PredictExpectedResponseWithNewGroups` and `Simulate` reject the earlier in-memory `Posterior` with
`ArgumentException` for `source`. The same check rejects a newer fit on an older snapshot. `Keep` preserves this
check. To predict from the original fit, keep the compiled model that you fitted.

For example, with a standard normal prior on the mean and unit observation variance, observing 0 gives a posterior
mean of 0 and variance of 1/2. Observing 9 as well gives a posterior mean of 3 and variance of 1/3. Prediction alone
cannot make that change. Here we refit to include both observations.

```csharp
var experiment = new Model();
var mu = experiment.Parameter("mu", new Normal(0, 1));
var response = new Normal(mu, 1);
experiment.Observe("first", response, [0d]);
var original = experiment.Compile();
var earlier = original.Sample(new NutsOptions(12));
experiment.Observe("second", response, [9d]);
var firstOnly = original.PredictExpectedResponse(earlier);
var both = experiment.Sample(new NutsOptions(13));
var current = experiment.PredictExpectedResponse(both);
```

```fsharp
let experiment = Model()
let mu = experiment.Parameter("mu", Normal(0., 1.))
let response = Normal(mu, Expr.FromDouble 1.)
experiment.Observe("first", response, System.ReadOnlySpan<float>([| 0. |]))
let original = experiment.Compile()
let earlier = original.Sample(NutsOptions(12UL))
experiment.Observe("second", response, System.ReadOnlySpan<float>([| 9. |]))
let firstOnly = original.PredictExpectedResponse(earlier)
let both = experiment.Sample(NutsOptions(13UL))
let current = experiment.PredictExpectedResponse(both)
```

The same check applies to [updated draws](Updates.md) and resampled draws whenever
`OriginalFit` identifies a live fit. Predict on the original snapshot with the new weights or selected rows. Use the
update graph for outcomes declared there. Even adding the same observation separately to the base model and the update
changes the base density. The library cannot tell whether the two batches agree.

For [Gaussian process queries](Curves.md#integrate-out-a-gaussian-curve), keep the original `Model` with its fitted density.

Prior draws and updates that started from the prior have no fitted density to check. A
[saved file](Saved-draws.md) loses the density identity. After a reload the parameter and schema checks still
apply, including to later updates. Check the priors, formulas and training data yourself.

## Calculate another quantity

A new question can come up after the fit. `Calculate` works out an expression of the parameters at every draw you
already have. For example, this model has a mean and a standard deviation, and we want their ratio.

```csharp
double[] y = [1.2, 0.4, 2.2, 0.9, 1.7, 1.1];
var scores = new Model();
var mu = scores.Parameter("mu", new Normal(0, 5));
var sd = scores.Parameter("sd", new HalfNormal(2));
scores.Observe("y", new Normal(mu, sd), y);
var fit = scores.Sample(new NutsOptions(1));

var ratio = scores.Calculate(fit, "ratio", sd / mu);
Console.WriteLine($"{ratio.Quantile(0.5):F2}");
```

```fsharp
let y = [| 1.2; 0.4; 2.2; 0.9; 1.7; 1.1 |]
let scores = Model()
let mu = scores.Parameter("mu", Normal(0., 5.))
let sd = scores.Parameter("sd", HalfNormal 2.)
scores.Observe("y", Normal(mu, sd), System.ReadOnlySpan<float> y)
let fit = scores.Sample(NutsOptions 1UL)

let ratio = scores.Calculate(fit, "ratio", sd / mu)
printfn "%.2f" (ratio.Quantile 0.5)
```

Both print a median near 0.59. Do not report the mean of this ratio. `mu` can be close to zero, which makes the ratio
very large, and the exact mean does not exist. Over eight seeds, the average of the draws ranged from 0.41 to 1.24. The
median stayed between 0.58 and 0.60.

The result has the same form as `fit["sd"]`, so [read it in the same way](Posterior-draws.md). Each value uses the
parameters at one chain and draw. Weights carry over from an [update](Updates.md).

- **Draws.** Use draws from the prior, a fit, an update or a [saved file](Saved-draws.md). They must contain every
  parameter of the model. The [check for an earlier fit](#predict-with-an-earlier-fit) applies here too.
- **Model.** The call leaves the model unchanged, so the name is only a label. To include the quantity in every later
  fit and prediction, use `Deterministic`.
- **Responses.** The call calculates none of them. It works even when `PredictExpectedResponse` cannot, for example
  because a response has no mean.
- **Several quantities.** Join them with `Functions.Concat(sd / mu, mu - sd)` and name them with
  `new Dimension("quantity", ["ratio", "difference"])` as the last argument. One call then covers them all.
- **Values.** If a value is not finite, the error names the quantity, the chain and the draw.

## Check each observed response

Does the model predict a plausible range for each observation? Call `CheckPredictions` with prior draws before
fitting, or with posterior draws after checking the fit. For example, for a model with an observed response
named `y`, compare the first observation with its central 90% predictive interval.

```csharp
var prior = model.SamplePrior(1000, 91);
var check = model.CheckPredictions(prior, "y", 92);
var intervals = check.Intervals(0.90);
var pit = check.Pit(93);
var first = intervals[0];
Console.WriteLine($"{first.Kind} {first.Level:P0} predictive interval, {first.QuantileMethod}");
Console.WriteLine($"{check.Observed[0]} in [{first.Lower}, {first.Upper}]? PIT {pit[0]}");
```

```fsharp
let prior = model.SamplePrior(1000, 91UL)
let check = model.CheckPredictions(prior, "y", 92UL)
let intervals = check.Intervals(0.90)
let pit = check.Pit(93UL)
let first = intervals[0]
printfn "%O %O predictive interval, %O" first.Kind first.Level first.QuantileMethod
printfn "%g in [%g, %g]? PIT %g" check.Observed[0] first.Lower first.Upper pit[0]
```

Both methods reuse the same replications. Each result follows `check.Observed` in row order. For a multivariate
response or a table of category counts, each cell gets a marginal check. A 90% interval for each cell does
not give 90% simultaneous coverage. Use [a statistic](#check-a-statistic-within-and-across-groups) to check
relationships between cells. `Intervals` also gives bounds for missing measurements. `Pit` and `CheckCalibration`
require every measurement because a missing value has no percentile.

- `Intervals` takes the two equal-tail quantiles. At the default level of 0.9 these are the 5th and 95th
  percentiles. Ordinary continuous draws use linear interpolation. For counts and weighted draws each endpoint
  is the first simulated value whose cumulative probability reaches the requested percentile. `CoveredMass`
  gives the actual share between the endpoints, including ties. This can exceed 90% for counts. Each interval records
  its level, kind and [quantile method](Posterior-draws.md#compare-intervals-from-different-operations).
- The probability integral transform (PIT) places each observation in its predictive distribution. For a
  continuous outcome it gives the share of replications at or below the observation. For a count it picks a
  uniform point in the step between the shares strictly below and at or below the count. For example, if 20%
  fall below and 30% tie, the PIT lies between 0.2 and 0.5. The seed supplies one Philox uniform per count
  in row order. Repeating the seed reproduces those values. It has no effect on continuous outcomes.

Both methods use the simulation weights and ignore zero-weight draws. A posterior check uses the observations
twice, for fitting and for checking, so the model can look better calibrated than it is. Use
[`LooPit`](Held-out-data.md#check-calibration-with-loo) to check held-out predictions. A [saved file](Saved-draws.md)
omits the observations. Rebuild the model after a reload and verify the responses and row order yourself.

## Read the calibration report

Use `CheckCalibration` for a short report on the PIT values. Give it a seed independent of the simulations.

```csharp
var report = check.CheckCalibration(seed: 93);
Console.WriteLine(report);
foreach (var row in report.LeadingObservations)
{
    Console.WriteLine($"Position {row.Position}, PIT {row.Pit}, contribution {row.Contribution}");
}
```

```fsharp
let report = check.CheckCalibration(93UL)
printfn "%O" report
for row in report.LeadingObservations do
    printfn "Position %d, PIT %g, contribution %g" row.Position row.Pit row.Contribution
```

The [PIT test](../numerics/src/Axiotypic.Statistics/README.md#pit-values) asks whether the percentiles spread evenly.
`RejectsUniformity` means that `PValue` is below `Level`, by default 0.05. The approximate p-value cannot exceed 0.5. A
larger p-value does not prove calibration. The report lists up to three positive contributions to the test statistic,
largest first. Positions start at zero. Inspect these observations in context before drawing conclusions about them.

A count from a row [without trials](Likelihoods.md#fit-counts-with-any-probability) can only be 0, whatever the model is.
Its percentile is then the random number that `Pit` draws for the row. Many of these would spread evenly and hide a poor
fit, so the report leaves them out. `OmittedPositions` lists them, and the printed report says how many there are. `Pit`
still returns a value for each of them. If no row has trials, `CheckCalibration` throws an exception.

Each of these rows still uses one random number from the seed. If you put one before other rows, the later rows get
different random numbers, even with the same seed. That changes the p-value and can change the verdict, above all with few
observations. Rows at the end have no such effect.

When the test rejects, `Direction` describes a pattern only if both outer quarters of the PIT values support it.

| PIT values below 0.25 | PIT values above 0.75 | Predictions look |
| --- | --- | --- |
| Too few | Too few | Too wide |
| Too many | Too many | Too narrow |
| Too many | Too few | Too high |
| Too few | Too many | Too low |

For each count, the reference is a binomial distribution with one trial per observation and probability 0.25.
Each of the four one-sided comparisons uses a quarter of the chosen level. This is a guide to describing the pattern.
If either count is inconclusive or the test does not reject, the direction is `Unclear`. Strong positive dependence
between observations can cause false alarms.

With `S` simulations, a raw share `s` can be zero or one by chance. The report tests `(S × s + u) / (S + 1)`, with one
uniform draw `u` per observation. For counts the same draw also places the observation within the ties. The correction
is exact for independent draws from the right continuous distribution and approximate for weighted or dependent draws.
`Pit` still gives the original shares. With a posterior fit, use
[leave-one-out predictions](Held-out-data.md#check-calibration-with-loo) to avoid checking the fit on the data that
trained it.

## Check a statistic within and across groups

Can a model reproduce the overall spread and still miss a difference between processes? Give the observed rows
their keys before compiling the model. A label column can describe a predictor the model ignores. Its keys must
match the observation keys in order, even when two responses are equal. Group names may repeat. Keys and names
use ordinal equality. Both constructors copy their inputs.

For a response named `y`, start after `Observe`. Here each process has two rows. Use the same statistic on the
observations and on each whole simulated dataset.

```csharp
string[] keys = ["01", "02", "03", "04"];
model.IdentifyObservations(new ObservationTarget("y", keys, "successes", "known process"));
var groups = new PredictionGroups(keys, ["B", "A", "B", "A"]);
var compiled = model.Compile();
var prior = compiled.SamplePrior(1000, 91);
var check = compiled.CheckPredictions(prior, "y", 92, groups);
var direct = check.Statistic(x => (x[0] + x[2] - x[1] - x[3]) / 2);
var means = check.ByGroup(x => (x[0] + x[1]) / 2);
var gap = means.Contrast("B", "A", (b, a) => b - a);
Console.WriteLine($"{gap.Observed} {gap.AtLeastObserved} {gap.AtMostObserved}");
```

```fsharp
let keys = [| "01"; "02"; "03"; "04" |]
model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "successes", "known process"))
let groups = PredictionGroups(ReadOnlySpan keys, ReadOnlySpan [| "B"; "A"; "B"; "A" |])
let compiled = model.Compile()
let prior = compiled.SamplePrior(1000, 91UL)
let check = compiled.CheckPredictions(prior, "y", 92UL, groups)
let direct = check.Statistic(fun x -> (x[0] + x[2] - x[1] - x[3]) / 2.)
let means = check.ByGroup(fun x -> (x[0] + x[1]) / 2.)
let gap = means.Contrast("B", "A", fun b a -> b - a)
printfn "%g %g %g" gap.Observed gap.AtLeastObserved gap.AtMostObserved
```

`direct` and `gap` give the same signed difference. For unequal groups, sum the values in each slice and divide
by its length. `means.Names` follows first appearance. `means["A"]` gives the check for A alone. Each contrast pairs
the two group statistics from the same chain and draw. A statistic must be finite, including for a singleton group.

`gap.Replicated.ToChainArrays()` gives the replicated differences. Its summaries and probabilities use the weights in
`check.Simulations.Weights()`. The check skips zero-weight draws before reading a value. `AtLeastObserved` and
`AtMostObserved` each include ties. Use `AboveObserved` and `BelowObserved` to exclude them. With discrete outcomes,
subtracting one inclusive tail from one gives the opposite **strict** tail.

Repeat with a fit in place of the prior. The posterior check uses the observations twice, for fitting and for checking.
For calibration on held-out observations, see [LOO PIT](Held-out-data.md#check-calibration-with-loo). A saved file omits
the observed data. Rebuild the model with the verified responses and row keys before checking.

### Keep only the statistics

For a large data set, decide which statistics to check before simulating. With the same `compiled`, `prior`
and `groups` as above, keep the absolute difference between the first and last rows and the two group means.
The contrast can wait until later.

```csharp
var reduced = compiled.CheckStatistics(prior, "y", 92,
    x => Math.Abs(x[0] - x[3]), groups, x => (x[0] + x[1]) / 2);
var gap = reduced.Grouped.Contrast("B", "A", (b, a) => b - a);
Console.WriteLine($"{reduced.Pooled.AtLeastObserved} {gap.AtMostObserved}");
```

```fsharp
let reduced =
    compiled.CheckStatistics(prior, "y", 92UL,
        (fun x -> abs (x[0] - x[3])), groups, (fun x -> (x[0] + x[1]) / 2.))
let gap = reduced.Grouped.Contrast("B", "A", fun b a -> b - a)
printfn "%g %g" reduced.Pooled.AtLeastObserved gap.AtMostObserved
```

Supply `statistic` for the whole response, `groups` and `byGroup` for the groups, or both. Choose functions that
depend only on their inputs. They run on the observations first, then on each replicated dataset in joint draw
order, skipping zero weights. The model still simulates the other outcomes in declaration order. The same source
and seed reproduce the statistics from `CheckPredictions`, including ties and the effects shared by new groups.

For an update, call `IdentifyObservations` on the batch before `Update` to set the keys for grouped checks. Call
`CheckStatistics` on that batch with draws that include its evidence. For a prediction-only outcome, use
`model.CheckSuppliedStatistics(source, target, measured, simulationKeys, seed, statistic, groups, byGroup)`.
The measurements and keys follow the [same rules as supplied simulations](#what-was-simulated).

`reduced.Check` keeps the observations, design, source draws and seed. Each requested statistic retains one
value per draw. For 5,000 batches and 8,000 draws, retaining the counts alone would cost 320 million bytes.
See the [memory comparison][predictive-memory]. When `HasSimulations` is false, asking for the responses,
intervals, PIT or a new statistic throws. Rerun `CheckPredictions` or use `PredictiveCheck.FromSimulations`
if you need the individual responses.

### What was simulated?

`CheckPredictions` uses `Simulate` with the original trial counts, offsets and fitted group structure. Inspect
`Trials`, `Offset`, `Target` and `Simulations.Source` on the check. Slicing by a label never adds a group effect.
A pooled statistic sees every cell of a joint response in row order. Grouping requires one scalar per row.
For counts reported in ranges, the limits alone do not specify how to report each new count. Apply the reporting
rule to the simulations before comparing them with those data.

A prediction-only `Outcome` has no observations. If you have measured responses for its rows, declare their
`ObservationTarget` with the outcome name and use the keys from the simulation design separately. For example,
a caller with a custom likelihood can supply simulations from a separate model with an explicit draw function.

```csharp
var simulations = simulator.Simulate(source, 94);
var supplied = PredictiveCheck.FromSimulations(target, measured, simulations, simulationKeys, groups);
```

```fsharp
let simulations = simulator.Simulate(source, 94UL)
let supplied = PredictiveCheck.FromSimulations(target, ReadOnlySpan measured, simulations, ReadOnlySpan simulationKeys, groups)
```

The caller verifies that the simulation design and measurement rule match the observations. `IsSupplied` records
this pairing. For [new groups](Groups.md#predict-for-previously-unseen-groups), declare `OutcomeWithNewGroups` first.
`UsesNewGroups` records whether that outcome drew fresh effects. Rows for one new group share its effect within a
draw and receive separate observation noise. A seeded conditional mean still lacks that noise, so the check refuses it.

## Compare survival curves

`CheckPredictions` refuses a response with [censored values](Likelihoods.md#fit-censored-and-truncated-values), because
some rows have no measured value to compare. If the response is the time until an event, such as a relapse, use
`CheckSurvival`. It gives the [survival curve](../numerics/src/Axiotypic.Statistics/README.md#survival-curves) of the
observed data, and one for each simulated data set.

```csharp
var model = new Model();
var scale = model.Parameter("scale", new LogNormal(2, 1));
ValueRange[] weeks =
[
    ValueRange.Exactly(6), ValueRange.Exactly(7), ValueRange.Above(10),
    ValueRange.Exactly(13), ValueRange.Above(16), ValueRange.Above(22),
];
model.Observe("relapse", new Weibull(1.5, scale), weeks);
var fit = model.Sample(new NutsOptions(42));
var check = model.CheckSurvival(fit, "relapse", 43);

foreach (var week in new double[] { 6, 12, 18 })
{
    var simulated = new List<double>();
    for (var chain = 0; chain < fit.Chains; chain++)
    {
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            simulated.Add(check.GetSimulated(chain, draw).SurvivalProbability(week));
        }
    }

    simulated.Sort();
    var tail = simulated.Count / 20;
    Console.WriteLine($"{week}: observed {check.Observed.SurvivalProbability(week):F2}, " +
        $"middle 90% of simulations that follow everyone {simulated[tail]:F2} to {simulated[^(tail + 1)]:F2}");
}
```

```fsharp
let weeks =
    [| ValueRange.Exactly 6.; ValueRange.Exactly 7.; ValueRange.Above 10.
       ValueRange.Exactly 13.; ValueRange.Above 16.; ValueRange.Above 22. |]

let model =
    bayes {
        let! scale = parameter "scale" (LogNormal(2., 1.))
        do! observeValueRanges "relapse" (weibull 1.5 scale) weeks
    }
    |> build

let fit = model.Sample(NutsOptions 42UL)
let check = model.CheckSurvival(fit, "relapse", 43UL)

for week in [ 6.; 12.; 18. ] do
    let simulated =
        [| for chain in 0 .. fit.Chains - 1 do
               for draw in 0 .. fit.Draws - 1 -> check.GetSimulated(chain, draw).SurvivalProbability week |]
        |> Array.sort

    let tail = simulated.Length / 20
    let observed = check.Observed.SurvivalProbability week
    printfn "%g: observed %.2f, middle 90%% of simulations that follow everyone %.2f to %.2f" week observed simulated[tail] simulated[simulated.Length - 1 - tail]
```

- **What the range means.** It is the spread of curves from complete data, in which everyone is followed until the event.
  The observed curve rests on fewer people once some have left, so it varies more. People leaving early can alone put
  it outside the range although the model is right. To judge how unusual the observed curve is, a simulation must also
  follow the study's rule for how long it watched each person.
- **Which times to compare.** Stop at `check.Observed.LastTime`. Nobody was followed for longer, but the simulated curves
  go on until the last simulated event.
- **Simulated data.** Everyone has the event, because `Simulate` draws the underlying time. Draws with zero weight have
  no simulation. After `Reweight`, ask `HasSimulation` first and take the weights from `check.Simulations.Weights()`.
  The example treats every draw alike.
- **Groups that were followed for different lengths of time.** Suppose one arm of a trial has longer times and was also
  followed for longer. One curve for both arms can then miss the simulated curves although the model is right. Give each
  arm its own `Observe`, with the parameters that they share, and check each one.
- **What it refuses.** Each event needs its own time, so an event known only to lie between two visits throws
  `InvalidOperationException` and names the row. So do a negative time, observed or simulated, and truncation limits that
  differ between rows.

## Simulate a mediator and an outcome

If we increase A by one unit, how much does D change? A can affect D directly and through a mediator M. The
Mediation sample ([C#][mediation-csharp], [F#][mediation-fsharp]) fits two equations to synthetic data, with
independent, zero-mean Gaussian errors of known standard deviations 1 and 0.5.

```text
M = a + b A       + εM
D = c + d A + e M + εD
```

During fitting, the second equation uses the observed M in each row. Calling `Simulate` on that model would keep
those observations in the predictor for D. Registering M first does not pass its simulated value to D.
Instead, [read the coefficients together][mediation-scenario] with `GetDraw(chain, draw)`. For each draw, choose A,
compute M once and use that very value in D. To hold M fixed, substitute the caller's value for the first equation.

```csharp
var low = Scenario.Simulate(fit, 0, seed: 2);
var high = Scenario.Simulate(fit, 1, seed: 2);
var heldLow = Scenario.Simulate(fit, 0, seed: 2, fixedM: 1);
var heldHigh = Scenario.Simulate(fit, 1, seed: 2, fixedM: 1);
var total = Scenario.MeanD(high) - Scenario.MeanD(low);
var direct = Scenario.MeanD(heldHigh) - Scenario.MeanD(heldLow);
```

Each result keeps the original joint draw and its normalized weight. `MeanD` sums `Weight * D` over positive weights.
The two errors have separate random streams. Repeating the seed pairs the noise across scenarios, even for D when
we skip M. Use different seeds for independent noise. No scenario adds evidence or changes the fit.

- **Let M respond.** At fixed coefficients, increasing A by one changes M by b on average. The expected change in D is
  `d + e b`. In the sample the path through M more than offsets a negative direct effect.
- **Set M to 1 at both inputs.** The expected change is just `d`. With paired noise these differences hold in each
  draw. Average the differences with their weights, keeping each draw's b and e together.

At fixed A and coefficients, `Var(D) = e² σM² + σD²` and `Cov(M,D) = e σM²` when M responds. Drawing M again for D
would preserve the variance but lose the covariance. The [numerical checks][mediation-tests] cover both.

**When is the comparison causal?** Assume A precedes M and both precede D, with no unmeasured common causes of A and
either response or of M and D. The equations must describe how the responses are generated, and setting one variable
must leave the other mechanisms unchanged. Assume well-defined settings, no effects between units and data that
support the values compared. Otherwise the comparison depends on extrapolation or other unverified assumptions.

Observing M selects cases where M took that value and can inform the parameters through its likelihood. Setting M
replaces its equation and gives no such evidence. With these independent errors and known coefficients, the two can
give the same distribution of D at a given A and M. That agreement need not hold with a shared unobserved cause.

[predictive-memory]: benchmarks/PredictiveMemory/README.md
[mediation-csharp]: samples/Mediation/Mediation.cs
[mediation-fsharp]: samples/Mediation/Mediation.fsx
[mediation-scenario]: samples/Mediation/Scenario.cs
[mediation-tests]: test/Axiotypic.Statistics.Bayesian.Tests/MediationTests.cs
