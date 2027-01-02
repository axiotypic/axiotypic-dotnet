# Update a posterior with new evidence

An update gives each draw of a fit a weight from the new data, so you need not fit again. It works when the new data
agree with enough of the draws. Start from the `design` of the
[Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression) and the `fit` from
[Predict means and simulate outcomes](Predictions.md#predict-means-and-simulate-outcomes). Suppose another observation
arrives at x = 2 with a known zero offset and the same observation standard deviation. Encode it with the training
schema.

```csharp
var batch = new Axiotypic.DataFrames.DataFrame();
batch.Add(Axiotypic.DataFrames.Series.Create([2d], name: "x"));
var extraRows = design.Schema.Transform(batch);
var extra = new RegressionSpec(extraRows, Response.Gaussian([5d]), Link.Identity, Offset.Fixed([0d]));
var next = fit.BeginUpdate();
next.RetainAll();
next.Observe("extra", extra, next.FittedCoefficients("beta"), standardDeviation: 1);
var updated = next.Update();
var slope = updated["beta"].Summary(1);
var diagnostics = updated.UpdateDiagnostics;
if (diagnostics.RefitRecommended)
    Console.WriteLine($"Refit with all observations. Pareto k = {diagnostics.WeightCheck.ParetoK:F2}");
```

Supply only the new evidence. Each call to `next.Update()` starts from `fit`.
Use `updated.BeginUpdate()` for the following batch. The original draws and estimates remain
unchanged. You can also start with `SamplePrior` for importance sampling from the prior.

- `Fitted(name)` reads a scalar or vector on its declared scale. `Retain(name)` also keeps it in
  the result, including any dimension and coefficient labels. `RetainAll()` carries all variables forward.
  `FittedCoefficients` checks the design schema when used in a regression. Only expressions from
  the new graph can be combined. Declare a fresh name for each new variable.
- `Observe` accepts count ranges, category totals and several measurements per row. The update has no overload for
  [ordered answers](Likelihoods.md#fit-ordered-answers). Use `AddLogLikelihood` for a custom scalar increment. New
  parameters and deterministic expressions appear in the result automatically. Keep at least one variable.
- `UpdatedPosterior` supports `Keep`, summaries, joint events, prediction and further updates. For prediction on the
  original graph, retain all its parameters. `OriginalFit` holds the original NUTS fit when available, and `Sampler` its
  settings and transitions. Pointwise LOO and WAIC still require the original NUTS fit.

## Predict before and after an update

On an `UpdateModel`, `PredictExpectedResponse` and `Simulate` use the rows and weights you supply. They never apply
evidence themselves. After each `Observe` or `AddLogLikelihood`, even a zero increment, call `Update()` on that
batch. It applies all the batch's evidence once, starting from the draws you passed to `BeginUpdate`.

A prediction throws `ArgumentException` for `source` if you pass the parent draws, a result from another batch or a
result from before you added evidence. It does so even if two batches have identical data or give the same weights. To
predict before applying the evidence, declare an `Outcome` in a separate batch. Here `fit` holds draws of a mean named
`mu`.

```csharp
var scenario = fit.BeginUpdate();
scenario.Outcome("future", new Normal(scenario.Fitted("mu"), 1), 1);
var before = scenario.PredictExpectedResponse(fit);

var batch = fit.BeginUpdate();
var law = new Normal(batch.Retain("mu"), 1);
batch.Observe("reading", law, [1d]);
batch.Outcome("future", law, 1);
var updated = batch.Update();
var after = batch.PredictExpectedResponse(updated);
```

```fsharp
let scenario = fit.BeginUpdate()
scenario.Outcome("future", Normal(scenario.Fitted("mu"), Expr.FromDouble 1.), 1)
let before = scenario.PredictExpectedResponse(fit)

let batch = fit.BeginUpdate()
let law = Normal(batch.Retain("mu"), Expr.FromDouble 1.)
batch.Observe("reading", law, [| 1. |])
batch.Outcome("future", law, 1)
let updated = batch.Update()
let after = batch.PredictExpectedResponse(updated)
```

You can use any run of the unchanged batch. Adding an `Outcome` or a `Deterministic` calculation leaves those draws
usable if you kept the inputs it needs. A batch without evidence can use any compatible draws. If it declares a
new parameter, call `Update()` to draw that parameter first.

`Keep`, `Reweight`, `Resample`, `ResampleAndMove` and later updates preserve the history of applied batches in memory.
For example, after updating A and then B, both batches can predict from B's result. Adding evidence to A invalidates
that result for A alone. A later `Reweight` can even cancel A's contribution. The check establishes that A ran,
and you remain responsible for what the new weights represent.

## Add a new group

For a fitted population mean and scale, draw a new group effect conditionally on each paired
population draw. Reweight the population parameters and the new effect together.

```csharp
var population = new Model();
var center = population.Parameter("center", new Normal(0, 2));
var spread = population.Parameter("spread", new HalfNormal(1));
population.Observe("previous", new Normal(center, spread), [0.1, -0.4, 0.8, 0.2]);
var original = population.Sample(new NutsOptions(91));

var group = original.BeginUpdate();
var effect = group.Parameter("effect", new Normal(group.Retain("center"), group.Retain("spread")));
group.Observe("visits", new Normal(effect, 1), [0.6, 0.8]);
group.Outcome("nextVisit", new Normal(effect, 1), count: 1);
var expanded = group.Update(drawsEach: 8, seed: 129);

var expected = group.PredictExpectedResponse(expanded)["nextVisit"].Summary();
var future = group.Simulate(expanded, seed: 130)["nextVisit"].Summary();
```

Each new parameter is drawn from its conditional prior in declaration order.
The proposal density cancels the new prior in the importance ratio. Each parent gets `drawsEach` consecutive proposals
within its chain. Without new parameters each parent appears once. The update stream uses the seed (the original seed
by default), cumulative update number and chain. More proposals improve coverage of new parameters only. They cannot
recover regions of the original posterior absent from the source draws.

Use the graph that declared the outcome. `group.PredictExpectedResponse` evaluates the batch's named calculations
and conditional means. `group.Simulate` draws fresh observations for both `visits` and `nextVisit`, including observation
noise. Both preserve joint row order and weights. `Simulate` leaves NaN in rows with zero normalized weight, including
weights that underflowed. `PredictExpectedResponse` still evaluates rows with finite log weights. Both keep the raw
log weights, so a later update can restore mass to these rows. `Outcome` adds no evidence and can also be called after
the update. Retain each fitted input needed in a prediction. A parent used only to generate a new effect can be omitted
when the effect alone determines the outcome. Use `population.Simulate` for the original model.

For regression, supply the training specification, new rows, matching coefficients and any required offset, trial counts
or Gaussian scale. Pass `additionalPredictor: effect` to `group.Observe` and `group.Outcome` for a common group effect,
or supply one deviation per row. Group effects enter before the inverse link. Binomial predictions give expected success
counts for the new trial counts. Poisson predictions include the new exposure. An update has no `varying` argument, for
the reason in [Choose the inputs of a regression](Likelihoods.md#choose-the-inputs-of-a-regression).

## Resample and move

Inspect `expanded.UpdateDiagnostics` first. If the new effect has poor coverage, the same batch can resample and run
conditional MCMC. This call makes 10 recorded sweeps for every selected particle, and tunes its own step size first. A
trajectory has at most 8 doublings unless you pass `maxDepth`.

```csharp
var moved = group.ResampleAndMove(expanded, moves: 10, seed: 131);
var selection = moved.ResamplingDiagnostics;
var transitions = moved.MoveDiagnostics!;
var tuning = transitions.Tuning!;
Console.WriteLine($"Step {transitions.StepSize}, acceptance {transitions.MeanAcceptance}. {tuning.Warning}");
foreach (var scale in tuning.Scales)
{
    Console.WriteLine($"{scale.Parameter}[{scale.Element}]: {scale.Value}");
}

var afterMoves = group.Simulate(moved, seed: 132)["nextVisit"].Summary();
var followingBatch = moved.BeginUpdate();
```

```fsharp
let moved = group.ResampleAndMove(expanded, moves = 10, seed = 131UL)
let tuning = nonNull (nonNull moved.MoveDiagnostics).Tuning

for scale in tuning.Scales do
    printfn "%s[%d]: %g" scale.Parameter scale.Element scale.Value
```

To fix the step size, pass it: `group.ResampleAndMove(expanded, moves: 10, stepSize: 0.1)`. Every new
parameter then moves on the same scale, and `Tuning` is null.

For selection alone call `expanded.Resample(seed: 131)`. This also works after `Reweight`, `ReweightLogRatios` or a
batch without new parameters. Both paths use a [systematic resample](https://arxiv.org/abs/cs/0507025) of the **raw**
cumulative weights. `Resample` makes one for all chains, and `ResampleAndMove` makes one for each chain. Each output
row starts from a complete joint draw. `Ancestors` gives the pre-move indices in the weighted sample, flattened in
chain-major order. The result has the original number of draws per chain, even after proposal expansion. All particles
have equal mass. The next update begins with log weights of zero and increments the existing update number.

The [resample-and-move algorithm](https://doi.org/10.1093/biomet/89.3.539) targets a discrete
fitted row together with continuous new parameters. Use the batch that produced the weighted
draws, keep every new parameter and leave its priors and evidence unchanged.

Before selecting rows for moves, the batch checks the conditional density and gradient at each finite-weight proposal.
A finite likelihood can hide overflow in an intermediate calculation. Such proposals receive zero selection mass for
moves alone. Check `MoveDiagnostics.RejectedStarts` and `RejectedMass` (the fraction of raw mass removed, averaged over
the chains). If mass was lost, the target has been restricted numerically. Stabilize the expression, for example with
`Functions.Logistic`, and rerun the update. If a chain has no valid start, the exception names the chain and gives
the first rejected draw or says all its weights are zero. `Resample` and the original weighted draws are unchanged.

Each sweep

1. holds the fitted row fixed and runs one NUTS transition on the new parameters,
   including their priors, transformation Jacobians and new evidence, then
2. proposes a fitted row from the source's raw mass. This proposal cancels the source mass
   in the Metropolis ratio. The conditional priors and new likelihood still enter the ratio.

The final fitted row and new parameters determine all retained values and derived outputs.
No original observations or gradients are needed. The fitted row can only come from the
source. When those draws miss a population region, refit jointly with all the data.

- `Sampler` retains the original sampler diagnostics. `UpdateDiagnostics` keeps the
  pre-resampling weight check, including any refit warning.
- `ResamplingDiagnostics` reports how many distinct proposals survived. `MoveDiagnostics`
  reports the distinct final fitted rows, acceptance for each kernel, divergences and depth
  limits. Copies of the same row count once, even across successive resampling steps.
  Move diagnostics are null after selection alone. `MoveCount` accumulates sweeps per particle.
- Check divergences and compare results across seeds and sweep counts. A high parent acceptance rate can include
  rediscovering the same row. Resampling alone can duplicate a single row many times.
- Storage order does not define a Markov chain, so chain ESS and Monte Carlo standard error are NaN
  for these rows, their predictions and later reweightings. The weight ESS measures concentration
  of mass only. R-hat is also NaN, unless the [chains are separate](#compare-chains-after-moves).

**How the call tunes itself.** Unless you pass `stepSize`, eight separate runs choose one step size, and one scale for
each element of each new parameter. The recorded sweeps start again from the selected rows, and no draw of a tuning run
is in the result. The settings never change during the recorded sweeps, because settings that follow the draws they move
could bias them.

- Each run starts from one of the selected draws, spaced evenly over the chains, and keeps its fitted row. The step
  size follows the [warm-up](Sampling.md#adapt-the-step-size-during-warm-up), with a target acceptance of 0.8.
- The scales start from the spread of the new parameters in `expanded`. Each run takes 100 transitions. Two windows, 16
  to 35 and 36 to 75, replace the scales with the standard deviation inside the runs.
- A scale is on the unconstrained scale: the logarithm of a positive value, or the log odds of a value between 0 and 1.
  The step size is a multiple of it.
- One scale for each element cannot follow a strong correlation. The step size then shrinks. Raise `maxDepth` if
  `MaximumDepthHits` is high.
- Tuning normally takes 800 transitions. It can stop early or retry with fewer runs, always using fewer than 1,600. A
  sweep takes one for each draw. In an example with 4,000 draws and one new effect, tuning added 7 to 24 ms. With 1,000
  draws and 50 new effects it added about 50 ms. Neither was longer than three recorded sweeps, so tuning matters only
  for a call with few draws and few sweeps.

**When tuning fails.** The call still returns. `Tuning.Succeeded` is false, `Tuning.Warning` describes the problem, and
the next update preserves any earlier weight failure. Check for these causes.

- The search finds no usable step size or a window gives a zero or nonfinite variance.
- More than a fifth of the runs stayed in place, in any element of a new parameter, during their last 25 transitions.
  The recorded sweeps then use the settings of the other runs, if there are any.
- The recorded sweeps left more than a quarter of the draws of any chain where they started. The selected draws can lie
  far out in a steep tail, where the density needs much smaller steps than near the posterior. The summaries are then
  wrong. One such chain is enough, because every chain has equal mass.

Refit the model with the new parameters and all the data. More sweeps rarely help. In one example, a new group had no
events in 10,000 units of exposure. After 50 sweeps, 3,999 of 4,000 draws had not moved, and the mean of its log rate was
-4.7 instead of -7.9.

A smaller share in place gives no warning, and the mean can still be wrong. In a trial with one chain, 13% of the draws
stayed in place and the mean was off by one standard deviation. With several chains, also check
[R-hat](#compare-chains-after-moves).

Tuning can also succeed when the sweeps are too few. If `ResamplingDiagnostics.DistinctAncestors` is low, run the call
again with more sweeps and compare the results. `Tuning.DistinctStarts` counts the different draws that the runs started
from.

### Compare chains after moves

R-hat compares chains, so it means something only if the chains share no draws. With one selection for all chains, a
heavy draw can fill several of them. They then agree because they hold copies, even if the moves did nothing. A swap of
the fitted row would also mix the chains, and hide that the original chains disagreed.

`ResampleAndMove` therefore gives each chain its own selection. A chain selects from its own weighted draws, and takes
fitted rows only from its own source draws. `HasSeparateChains` is then true, and `Summary` gives R-hat. This does not
depend on whether you pass `stepSize`. If a chain has no valid draw to start from, the call throws an
`InvalidOperationException` that names the chain.

R-hat is still NaN in these cases, and `RHatUnavailableReason` says which one applies:

- The draws have one chain, as prior draws do.
- The draws, or their source, went through `Resample`. That method selects across all chains.
- A chain has fewer than four draws.

```csharp
Console.WriteLine(moved.RHatUnavailableReason ?? $"R-hat {moved["effect"].Summary().RankNormalizedRHat}");
```

```fsharp
match moved.RHatUnavailableReason with
| null -> printfn "R-hat %f" (moved["effect"].Summary().RankNormalizedRHat)
| reason -> printfn "%s" reason
```

Read R-hat with care:

- **Check every parameter, also the fitted ones.** A new parameter can look settled while a fitted one does not.
- **It cannot show a fault that all chains share.** If every chain of the original fit missed a region, so do the moved
  draws, and R-hat can be near 1.
- **Every chain has equal mass,** as in an ordinary fit. A chain that is stuck in a poor place keeps its full share of
  the draws, even if the new evidence speaks against it. A high R-hat warns of this.
- **It does not replace the other checks.** Look at the divergences and at `DistinctParents` too.
- **A high value can come from too few sweeps.** Run the call again with more, and compare.
- **The draws of a chain are not in time order,** so ESS stays NaN.

## Supply log importance ratios directly

```csharp
var alternative = fit.Reweight(draw =>
{
    var error = 5 - (draw["beta", 0] + 2 * draw["beta", 1]);
    return -0.5 * error * error;
});
```

This gives the same normalized weights as the extra Gaussian observation above, up to rounding. A constant shared by all
log ratios cancels.

If you already have the **incremental log ratios**, call `fit.ReweightLogRatios(logRatios)`. Supply a read-only tensor
in `[chain, draw]` order. Strided views work too.

Negative infinity permanently excludes a draw. Later batches skip its callback, tensor entry
and graph. Retained values keep their original indices. New parameters, outputs and predictions for these skipped rows
contain NaN with weight zero. Weighted summaries and event predicates skip zero-weight rows. An update that excludes
every draw throws `InvalidOperationException`. A NaN, positive infinity or overflow when adding finite log weights
on a live draw throws `ArithmeticException`.

`RawLogWeights()` exposes the accumulated unsmoothed log ratios as a read-only tensor. Subsequent updates add their
contribution to these values even when a normalized weight underflowed to zero. `Weights()` and `CopyWeightsTo` export
normalized weights for estimation across all chains. By default
[Pareto smoothing](https://jmlr.org/papers/v25/19-556.html) stabilizes the largest ratios when the tail can be fitted.
As in [leave-one-out scoring](Model-comparison.md#compare-predictive-accuracy), the fit rounds the tail length down.
With fewer than 25 distinct sources, the tail cannot supply the five ratios needed for smoothing. Use `smooth: false`
for ordinary self-normalized importance sampling. The tail diagnostic is still computed.

Inspect `UpdateDiagnostics.WeightCheck` after each batch. `OriginalDraws` counts the original draws per chain, even
after several expansions. For each original draw we average its descendants' accumulated importance ratios, fit the
Pareto tail across those averages and use the number of distinct fitted sources for the threshold. After resampling,
we restore each source's multiplicity before splitting its mass among descendants in proportion to their raw ratios.
Copying an unrelated proposal cannot improve the diagnostic. `MaximumWeight` is the largest total mass on one fitted
source. Weight ESS is the inverse sum of the squared source masses, before accounting for serial dependence.

A later batch retains the source identities through selection, moves and `Keep`. If a weight check fails and nothing
repairs the draws, `EarlierWeightFailure` keeps `RefitRecommended` true in later batches. Selection alone repairs
nothing, because equal weights on replicated rows cannot restore lost support. Moves repair nothing if they leave more
than a quarter of the draws of a chain in place. With your own `stepSize` that share is an estimate from the mean
acceptance over all chains, so check `Divergences` and `MeanAcceptance` too.

Constant ratios need no smoothing. With just one source left, the tail check still fails. When a nonconstant sample
has the same maximum through the nominal tail and its cutoff (at least five tail observations), `HasTiedMaximum` is
true. There are no excesses to fit. The check passes with `ParetoK` set to NaN. An unresolved or undersized tail uses
the original ratios and recommends a refit. Poor overlap calls for a joint refit with all observations. No automatic
resampling or MCMC moves are performed.

Weighted summaries use the normalized mean, population standard deviation and inverse empirical CDF. With just one
positive weight the standard deviation and Monte Carlo standard error are NaN. The ESS of each mean also accounts for
serial correlation. R-hat is unavailable (NaN). Predictions and simulations preserve the updated weights and row order.
Array exports of the draws alone omit those weights, so export the matching weights for external calculations.
