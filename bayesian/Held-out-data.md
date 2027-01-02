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

### Average over a level and a slope

In a growth model each person usually has a level and a slope, which is the change over time. A new person brings a new
value of both, so name both effects. Here twelve children take a reading test at the start of each of four terms. The
scores are invented.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

double[] scores =
[
    19, 21, 23, 28, 11, 12, 13, 14, 13, 18, 21, 23, 13, 18, 22, 26, 13, 14, 17, 19, 20, 20, 25, 27,
    16, 17, 21, 24, 17, 21, 22, 27, 15, 17, 21, 24, 21, 25, 26, 31, 15, 20, 21, 21, 19, 17, 17, 15,
];
int[] rows = [.. Enumerable.Range(0, scores.Length)];
var score = Series.Create(scores, name: "score");
var child = Series.Create([.. rows.Select(row => row / 4)], name: "child",
    categories: new CategorySet<int>([.. Enumerable.Range(0, 12)]));
var term = Series.Create([.. rows.Select(row => row % 4 - 1.5)], name: "term");
var line = Intercept + term;
var spec = Gaussian(score).On(line + (line | child));

var growth = new Model();
var beta = growth.Coefficients("beta", spec.Design.Schema, new Normal(0, 20));
var prior = GaussianGroupPrior.Correlated([new HalfNormal(5), new HalfNormal(2)], CorrelationPrior.Lkj(2));
var children = growth.GroupEffects("child", spec.Varying[0], prior);
var noise = growth.Parameter("noise", new HalfNormal(2));
growth.Observe("score", spec, beta, standardDeviation: noise, varying: [children]);
var growthFit = growth.Sample(new NutsOptions(1598));
string[] effects = ["child.intercept.effect", "child.slope.effect"];
var newChildren = growth.LogLikelihood(growthFit, "score", averageOver: effects, workers: 4).Loo();
Console.WriteLine($"{newChildren.Elpd:F1}, {newChildren.WarningCount} warnings");
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let scores =
    [| 19.; 21.; 23.; 28.; 11.; 12.; 13.; 14.; 13.; 18.; 21.; 23.; 13.; 18.; 22.; 26.
       13.; 14.; 17.; 19.; 20.; 20.; 25.; 27.; 16.; 17.; 21.; 24.; 17.; 21.; 22.; 27.
       15.; 17.; 21.; 24.; 21.; 25.; 26.; 31.; 15.; 20.; 21.; 21.; 19.; 17.; 17.; 15. |]
let score = Series.Create(scores, name = "score")
let ids = CategorySet<int>(Array.init 12 id)
let child = Series.Create(Array.init scores.Length (fun row -> row / 4), name = "child", categories = ids)
let term = Series.Create(Array.init scores.Length (fun row -> float (row % 4) - 1.5), name = "term")
let line = Intercept + Effect term
let spec = Gaussian(score).On(line + Varying(line, child))

let growth = Model()
let beta = growth.Coefficients("beta", spec.Design.Schema, Normal(0., 20.))
let prior = GaussianGroupPrior.Correlated([| HalfNormal 5.; HalfNormal 2. |], CorrelationPrior.Lkj 2.)
let children = growth.GroupEffects("child", spec.Varying[0], prior)
let noise = growth.Parameter("noise", HalfNormal 2.)
growth.Observe("score", spec, beta, standardDeviation = noise, varying = [| children |])
let growthFit = growth.Sample(NutsOptions 1598UL)
let effects = [| "child.intercept.effect"; "child.slope.effect" |]
let newChildren = growth.LogLikelihood(growthFit, "score", averageOver = effects, workers = 4).Loo()
printfn "%.1f, %d warnings" newChildren.Elpd newChildren.WarningCount
```

At each draw, the call averages over all pairs of a level and a slope that a new child could have. The joint normal prior
at that draw gives the weight of each pair, so the average includes the correlation of the two effects. The order of the
names does not matter. `workers` is the most threads that the call can use. It changes the time but not the result. To
use several threads for one effect, pass a list with one name.

The score is about −110. `Loo` warns about the last child, whose scores fell. With some seeds it also warns about one
other child. To check the score, we fitted the model twelve times, each time without one child. Those fits gave −110.5.
`ByGroup` with the original draws gives about −87, with a warning for nearly every child. It uses the level and slope
that were fitted to the same scores, so it makes the model look better than it is.

### Check what the average accepts

- **Which effects it accepts.** Name one or two effects. Each has a normal prior and one value for each group, and each
  row uses one of those values. Name the parameter, or a named calculation that multiplies it by a standard deviation.
  `GroupEffects("child", ...)` names its effects `child.intercept.effect` and `child.slope.effect`. If you declare the
  effects yourself, the prior of one can depend on the value of the other for the same group. That is another way to
  give the two a correlation.
- **What it refuses.** A new group must need nothing else. So the call throws an exception in these cases:
  - The rows of a group share an effect that you did not name, or more than two effects.
  - The two effects have different groups, such as children and classes.
  - The prior of an effect depends on a value that belongs to another group, or on another effect that you did not name.
  - Another response, prior or factor uses the same effect.
- **Effects of the same groups.** Give them the same `GroupIndex`, or dimensions with the same name and length. The call
  can then tell whether a group uses its own value of an effect that you did not name, or its own proportions from
  `ProportionsBy`. Without that, it can miss such an effect if only one group has rows, or if each group also uses the
  values of the others, such as their mean.
- **Effects that add up to zero.** A new group has no effect of that kind, so the call refuses
  [`ZeroSumEffects`](Groups.md#make-the-effects-add-up-to-zero) for the groups that you average over. They can describe
  something else, such as the questions that each person answers.
- **How it numbers the groups.** `Unit` is the position of a group in the effect that the model declares first. The order
  of the names does not matter.
- **Three or more effects.** The number of points grows quickly with each effect, so the call takes at most two.
- **Accuracy.** The call adds up points at equal distances around the peak of each group. It puts more points between
  them until that changes the logarithm by no more than 1e-6. If it cannot reach that, it throws an exception that names
  the draw and the group.
- **More checks.** A shifted set of points must give the same result, and what lies beyond the last point must be too
  small to matter. So a likelihood with a jump throws an exception. So does one with a very narrow peak on top of a wide
  one, unless the call averages over two effects and can add up the two peaks separately.
- **Mixtures.** A mixture of precise and coarse measurements can have a narrow peak on the side of a wide one. The call
  checks each part of a mixture that you add up with `Functions.LogAddExp` or `Functions.LogSumExp`, so it does not miss
  such a peak.
  - With one effect, the steps must fit the narrow peak. That takes about 2,300 points for a peak 70 times as narrow as
    the wide one, and 21,000 for one 700 times as narrow. Beyond about 1,000 times, the call throws an exception, unless
    the narrow part holds too little of the average to matter. It counts the narrow parts of several rows together where
    they overlap. A part with long tails, such as a Student t distribution, needs a search of its own for each row that
    is far from the rest, so a mixture with such outliers takes more points.
  - With two effects, a narrow part can have points of its own, so its width matters little. One measurement took 3,000
    to 4,000 points for a normal part 100 or 1,000,000 times as narrow as the other. Each further measurement of the
    same group can double the number of narrow peaks or more, and the call throws an exception if they need more than
    262,144 points. A narrow part with long tails also needs more. For a Student t part 1,000 times as narrow as the
    other, one measurement took about 15,000 points with 5 degrees of freedom. With 3, the call threw an exception for
    half of 400 simulated averages, and with 2 for all of them.
  - With two effects, the parts of a mixture can have mixtures in them. An example is a hidden Markov model, which adds
    up every path from state to state. If there are more than 256 paths, a narrow part cannot have points of its own.
    The call still looks for it, and then needs steps that fit it everywhere. In a test with 9 to 11 steps, all of 80
    averages were right with one state 10 times as precise as the other. With 30 times, the call threw an exception for
    63 of 80, and with 100,000 times for all of them.
- **Its limits.** The call gives no error in these cases:
  - It looks for one peak, and can miss another that is far away, with almost nothing between them. For two effects and
    a mixture, it also looks for peaks that need another part for one measurement of the group, or for two if at least
    one of the parts is narrow or far away. It can miss a peak that needs other parts for three or more. In a test with
    very uneven mixtures, 14 of 4,800 averages for 3 or 5 measurements were wrong, by up to 0.05. In groups with very
    many measurements, the call checks only some of the pairs.
  - It can miss a narrow peak on the side of a wide one if you calculate the mixture in another way, such as
    `Log(Exp(x) + Exp(y))`.
  - It can miss a very narrow part of a mixture whose density is exactly zero at every point that the call tries. Uniform
    noise is an example. No value then shows that the part is there.
  - With two effects, a likelihood with many small ripples can agree by chance in every check. The error is then usually
    small. In 45,450 simulated averages, the largest was 6.8e-6 in the logarithm.
- **Corners.** Some likelihoods have corners, such as that of Laplace noise. They need many more points. With two
  effects, a group then needs more than the limit of 65,536 points, and the call throws an exception. This happened for
  all of 900 simulated averages. Noise with very long tails can do the same if a group has few rows. For Student t noise
  with 2 degrees of freedom and 3 rows, it happened for 185 of 300.

The next table gives the time in seconds for 500 people with 20 answers each and 1,000 draws. We ran each case once, on
a cloud machine with four cores at 2.1 GHz.

| Answers | Effects | 1 thread | 2 threads | 4 threads |
| --- | ---: | ---: | ---: | ---: |
| Yes or no | 1 | 7.1 | 3.9 | 1.9 |
| Yes or no | 2 | 149 | 73 | 31 |
| Normal | 1 | 2.9 | 1.1 | 0.5 |
| Normal | 2 | 61 | 26 | 14 |

With two effects the points cover a plane instead of a line, so on one thread the call took about 20 times as long.
We timed both before the call also checked a shifted set of points. With one effect, that check adds about half as much
work for yes or no answers, and none for normal ones. With two effects, the checks made the call take about 1.4 times as
long for normal answers, 1.5 times for counts and 1.6 times for yes or no answers. A mixture with outliers took 2.5 to
4 times as long.
Beta-binomial answers take longer again. We timed 50 people and 50 draws. In proportion, the case in the table would
take about 6 minutes for two effects on four threads. The call checks the cancellation token at least once per draw.

For any other effect, calculate the averages yourself and pass them to `PointwiseLogLikelihood.FromValues`. It copies
finite log likelihoods in **[chain, draw, unit]** order, including all constants. Supply the original responses in row
order and, for binomial data, the original `trials`. Use `LikelihoodKind.Probability` for log probabilities. Omit
`groups` for one term per row. Otherwise supply one key per row and one term per distinct key in first-appearance order.
The same comparison checks apply even if every group has just one row.

### Check the score

Check the Pareto diagnostics again. If you calculated the averages yourself, also check their error, for example with
more points. If a unit still has a warning, fit without it. Supply the log of the mean held-out likelihood under that
fit. For example, we can refit the model of the visits without participant 0 analytically. Each remaining pair has mean
with variance `tau² + 1/2` about the population mean. Updating its standard normal prior gives the following predictive
score for the omitted pair.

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
on the score and `HasExactRefits` on a comparison. If the score is from [an analysis
plan](Analysis-plans.md#compare-two-models-of-one-study), no comparison accepts the new score, because nothing shows which
rows your values are for. `RefitFlagged` in the next section has no such limit.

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
`CheckSampling` and gave a finite log predictive density. A fit with [one chain](Convergence.md#explore-with-one-chain)
cannot pass, so set `Chains` to at least two in the options of every refit. Nor can one with
[fewer than 20 warm-up steps](Convergence.md#give-warm-up-enough-steps), unless `AdaptMass` is false. For a group the
calculation sums log likelihoods within each draw, then takes the log of the mean joint likelihood across draws. A
replacement still has Monte Carlo error. It supplies neither a predictive percentile nor an estimate of a posterior
quantity.

Inspect `attempt.Check.Findings` and `attempt.Check.Unavailable` when a check ran, and `attempt.Failure` if
building, fitting or scoring stopped. Cancellation returns completed work. `Canceled` and `NotStarted` identify
unfinished units. Their warnings remain. There are no retries or partial draws. Check `report.IsComplete`
before relying on the revised total.

Each fit runs its chains on one worker. Its seed is the base seed plus the original zero-based score position,
including positions without warnings. The library rejects overflow and overlap with the original fit. Reserve
the range across separate calls yourself. Completion order does not change the order or streams in `Attempts`. To see
each refit start and finish, [pass a progress callback](#follow-the-refits).

Use `model.LeaveOut(loo, unit)` to build a training model for a selected unit, even one without a warning.
Pass the original `Unit` key, which can differ from the row index. Automatic deletion requires fixed priors and
inputs independent of the withheld data. It refuses `AddLogDensity`, multiple observation factors, joint Gaussian
process observations and scores supplied with `FromValues`. It also refuses custom likelihoods, custom functions and any
input with one value per row, such as a predictor, unless you [keep the inputs](#keep-the-inputs-of-a-regression).

For learned transformations, use `loo.RefitFlagged(options, rebuild)` or call `rebuild(loo.LeaveOut(unit))`
for one unit. The [C# and F# examples](samples/Refits)
fit a center on `split.Training(x)` and apply it to `split.HeldOut(x)`. Supply columns in original row order.

Build a fresh model with any other training factors and call `split.Prepare(model, trainingLaw, heldOutLaw)`.
It supplies the responses and any corresponding trial counts or reporting ranges. Both laws use the same
parameters. Keep withheld information out of other responses, priors and derived inputs. The library cannot
check how you calculated a scalar constant or aligned an external column. Make parallel builders thread-safe.

## Follow the refits

`RefitFlagged`, `Influence`, `CrossValidate`, `ValidateForecasts` and `ValidateForecastsAt` take an optional `progress`
callback. It gets a `RefitProgress` with the key of the unit, its seed, its status and the number of finished attempts.

```csharp
var followed = model.RefitFlagged(loo, new NutsOptions(7150), workers: 2,
    progress: item => Console.WriteLine($"{item.Unit}: {item.Status}, {item.Completed} of {item.Scheduled} finished"));
if (followed.ProgressFailure is { } error)
{
    Console.WriteLine($"The display stopped early: {error.Message}");
}
```

```fsharp
let show (item: RefitProgress) =
    printfn $"{item.Unit}: {item.Status}, {item.Completed} of {item.Scheduled} finished"
let followed = model.RefitFlagged(loo, NutsOptions(7150UL), workers = 2, progress = show)
match followed.ProgressFailure with
| null -> ()
| error -> printfn $"The display stopped early: {error.Message}"
```

- **When it runs.** Each attempt reports `Running` before it builds its model. If the sampling checks pass, it reports
  `Scoring`, or `Estimating` for `Influence`. It then reports its outcome. An attempt that never starts reports nothing.
- **Where it runs.** The callback runs on the thread that runs the attempt, and the attempt waits for it to return. That
  can be the thread that made the call, even with several workers. Forecasts always run there, one at a time. Do not wait
  in the callback for that thread, for example to update a user interface. It can be blocked until the refits end, and
  the program would then hang. Calls never overlap, so a slow callback holds up the other workers.
- **How many fits run at once.** `workers` sets the limit. Each fit runs its chains on one worker, so the refits ignore
  `MaxDegreeOfParallelism` in the options. Forecasts have no `workers` argument.
- **If it throws.** The report keeps the first exception in `ProgressFailure`, and the callback gets no more reports. The
  refits continue, and their results, statuses and counts do not change. An exception from your model goes to `Failure`
  on its attempt instead. An `OutOfMemoryException` still ends the whole call.
- **How to stop the work.** Cancel the token that you pass as `cancellationToken`. The call returns a partial report with
  the finished attempts, and the others are `Canceled` or `NotStarted`. The sampling check of a refit
  [can stop early too](Convergence.md#cancel-a-check), and its attempt then has no `Check`. `Influence` always finishes
  the check of the full fit, because its report needs it. The callback can cancel the token or check it. Once the token
  is canceled, an `OperationCanceledException` with that same token is not a failure. One with another token is, for
  example if the display has its own.

## Keep the inputs of a regression

A regression has a predictor with one value per row. Without a builder, `CrossValidate`, `LeaveOut` and `RefitFlagged`
refuse such a model by default. They cannot see how you calculated the predictor, and it may hold information about the
responses that you want to predict.

If you did not calculate any prior or input from the responses, tell the refits to keep them. Here nine pupils in three
classes took a test before and after a course. `hours` is the time that each pupil studied, less a planned time, and
`gain` is the change in the test score.

```csharp
double[] hours = [-1.5, 0.5, 1, -1, 0, 1.5, -0.5, 0.5, -0.5];
double[] gain = [-0.4, 1.6, 0.9, -1.4, 0.5, 1.2, 0.1, -0.9, -1.3];
int[] pupils = [0, 1, 2, 3, 4, 5, 6, 7, 8];
var lessons = new Model();
var a = lessons.Parameter("a", new Normal(0, 2));
var b = lessons.Parameter("b", new Normal(0, 2));
lessons.Observe("gain", new Normal(a + b * hours, 1), gain);
var report = lessons.CrossValidate("gain", pupils, new NutsOptions(72300), HeldOutInputHandling.KeepAsFitted);
Console.WriteLine(report);
```

```fsharp
let hours = [| -1.5; 0.5; 1.; -1.; 0.; 1.5; -0.5; 0.5; -0.5 |]
let gain = [| -0.4; 1.6; 0.9; -1.4; 0.5; 1.2; 0.1; -0.9; -1.3 |]
let pupils = [| 0..8 |]
let lessons = Model()
let a = lessons.Parameter("a", Normal(0., 2.))
let b = lessons.Parameter("b", Normal(0., 2.))
let mean = a + b * Expr.Constant(System.ReadOnlySpan hours)
lessons.Observe("gain", Normal(mean, 1.), System.ReadOnlySpan<float> gain)
let report =
    lessons.CrossValidate("gain", System.ReadOnlySpan pupils, NutsOptions 72300UL, HeldOutInputHandling.KeepAsFitted)
printf "%O" report
```

Each fit has the priors and inputs of the model that you declared. It leaves out only the likelihood of the held-out
rows. The score of a row is the log of its average likelihood over the draws of that fit. The report says that the fits
kept the inputs, so a reader can tell how you made the score. `LeaveOut` and `RefitFlagged` take the same choice.

### Which inputs can you keep?

You can keep a predictor that someone measured or fixed without using the responses. Examples are an age, a dose, a date
and the hours above. These inputs leak, because each can carry a held-out response into the training fit:

- an average of the responses, for example of each class
- the previous response in a series
- a missing predictor that you filled in from the responses
- a prior that you set from the responses

The last one also matters without this choice. The refits keep the priors of the model unless a builder sets new ones.

The [KeptInputs programs][kept-inputs] replace the hours with the average gain of each class. Every average includes the
gain of the pupil that a fit leaves out. If each fit keeps the averages, the exact total score is −13.48. If a builder
calculates them again from the training pupils, it is −15.32. A model with only the intercept scores −14.21. So the leak
makes the class averages look useful when they make the predictions worse. The library cannot detect this.

It is also possible to center a predictor on the mean of all rows and keep the result. The center uses no responses.
But it depends on the predictors of the held-out rows, so the prior of the intercept refers to a slightly different
point than it would with a center from the training rows. If this matters, calculate the center in a builder.

### Groups and parameters without a prior

If a fold holds every row of a group, that fit has no data about the effect of the group. Its draws come from the prior
of the effect, given the draws of the other parameters. The score then averages over the effects that a new group could
have. With `units`, the rows of the group share one effect at each draw.

If only the held-out rows use a [parameter without a prior][free-parameter], nothing limits its value in that fit. The
fit stops with an error that names the parameter, such as `a[2]`. Give the parameter a prior. A row that multiplies the
parameter by zero, or that has no trials, does not count as a use.

The choice also accepts a `CustomDistribution`, a `CustomCountDistribution` and terms from `ObserveLogLikelihoods`. The
term of each row must use the response of that row only. Otherwise the terms of the training rows can still hold a
held-out response.

It also accepts a [custom function][custom-function]. The library cannot see the data in your code, so check that the
function uses no response. Each fit still calculates every value of the function. If the value for a held-out row is not
finite, the fit rejects the position, so that row still limits the parameters.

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

If an input has one value per row, `model.LeaveOut` alone refuses the model. If it is fair to
[keep the inputs](#keep-the-inputs-of-a-regression), pass `split => model.LeaveOut(split, HeldOutInputHandling.KeepAsFitted)`.

The [batch examples](samples/Workflow) use an explicit builder for row-dependent inputs. They pass `requiredPopulations`
to `InfluenceTarget` because both processes must remain represented. A deletion that removes the last member of a
required population fails with an explanation. Group labels used for display have no effect on deletion.

The full fit must pass `CheckSampling`. Results follow request order, and seeds follow original row positions.
As with `RefitFlagged`, reserve a fresh seed range for each run. A failed, canceled or unstarted row has no
omitted estimate or change. Read `row.Attempt.Original` for the original score and Pareto warning and
`row.Attempt.Check` and `row.Attempt.Failure` for diagnostics. Influence never supplies a replacement score.

A mean can stay the same while the rest of the posterior changes. The [LaunchRisk sample](samples/LaunchRisk/README.md)
refits without each row and measures the change in the whole posterior and in the predictions.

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

Without a builder, `CrossValidate` has the same restrictions as `LeaveOut`. For a regression, you can
[keep the inputs](#keep-the-inputs-of-a-regression) instead. In a builder, use `split.Prepare` for training and held-out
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
through the last forecast window, here batch 10. To compare two reports, every cutoff must agree. A change in
reporting ranges or entry limits after that window has no effect on the comparison.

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

`LooPit` also returns a value for a row without trials, and `HasNoTrials` marks it. Supply a uniform for that row too. The
value is that uniform, so `CheckCalibration` [leaves it out](Predictions.md#read-the-calibration-report).

[group-folds]: samples/GroupFolds
[kept-inputs]: samples/KeptInputs
[free-parameter]: Groups.md#compose-a-varying-intercept
[custom-function]: Custom-models.md#call-a-function-that-supplies-its-own-derivative
[visit-trends]: samples/VisitTrends
[batch-forecasts]: samples/BatchForecasts
[forecast-backtest]: ../numerics/src/Axiotypic.Statistics.Forecasting/README.md#test-a-method-on-past-data
[arviz-pit]: https://github.com/arviz-devs/arviz-stats/blob/v1.4.0/src/arviz_stats/base/diagnostics.py#L508-L553
