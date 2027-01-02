# Compare models

Two questions need different answers. [How well does each model predict data that it has not
seen?](#compare-predictive-accuracy) Compare leave-one-out (LOO) scores. [How probable is each model, given its
priors?](#compare-models-by-their-evidence) Compare the evidence. To score data that you hold out yourself, or a whole
new group, see [Score held-out data](Held-out-data.md).

## Compare predictive accuracy

Take the fitted [Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression) as a
reference and vary the coefficient prior. `target` is its compiled model, and `fit` comes from
[Predict means and simulate outcomes](Predictions.md#predict-means-and-simulate-outcomes).

```csharp
var observed = target.LogLikelihood(fit, "y");
double firstTerm = observed.AsTensorSpan()[0, 0, 0];
var reference = observed.Loo();

var other = new Model();
var otherBeta = other.Coefficients("beta", design.Schema, new Normal(0, 2));
other.Observe("y", spec, otherBeta, standardDeviation: 1);
var otherFit = other.Sample(new NutsOptions(95));
var candidate = other.LogLikelihood(otherFit, "y").Loo();
var comparison = ModelComparison.Compare(reference, candidate);
Console.WriteLine(comparison);
if (comparison.HasWarnings)
{
    Console.WriteLine(reference);
    Console.WriteLine(candidate);
}
```

In F#, print the comparison and the two scores in the same order. Each score lists the units with warnings.

```fsharp
let comparison = ModelComparison.Compare(reference, candidate)
printf "%O" comparison
if comparison.HasWarnings then
    printf "%O%O" reference candidate
```

`LogLikelihood` evaluates a single named `Observe` factor, including normalizing constants, at each retained NUTS draw.
Use the fitted density and keep every parameter block. You can add predictions after sampling. The tensor excludes
priors, Jacobians, custom log factors, other observations and prediction-only outcomes. Other factors remain in the
conditioning data when one unit of this response is held out. Check that they do not leak that unit's outcome.

`AsTensorSpan()` borrows the stored values in **[chain, draw, unit]** order. `CopyTo(destination)` accepts a writable
view of that shape, including strided storage. The tensor needs eight bytes per value. The posterior's equal weights
remain separate in `Source`. Each independent row is one unit, including all trials, categories or measurements on
that row. A Gaussian process integrated over the latent curve gives one joint term for the entire block.

To leave out a participant with several visits, score `observed.ByGroup(participantIds).Loo()`. This sums the log
likelihoods within each draw before scoring. Group keys follow first appearance.

- [PSIS-LOO](https://jmlr.org/papers/v25/19-556.html) estimates predictive density with one unit held out. It
  uses the [relative efficiency](https://mc-stan.org/loo/reference/psis.html) of each unit's likelihood and a
  [generalized Pareto fit](https://doi.org/10.1198/tech.2009.08017). Inspect `Pointwise[i].ParetoK` and `HasWarning`.
  A warning means k is at least min(0.7, 1 − 1/log10(S)) for S retained draws across chains. An unestimable tail gives
  positive infinity and an unsmoothed estimate. A constant likelihood gives negative infinity. Check sampler diagnostics
  and refit without influential units when estimates are unreliable.
  For S draws and relative efficiency R, the fit rounds the smaller of S/5 and 3√(S/R) down, as in
  [Appendix H](https://jmlr.org/papers/volume25/19-556/19-556.pdf#page=52). The
  [R package loo 2.10.1](https://github.com/stan-dev/loo/blob/v2.10.1/R/psis.R#L294) rounds up. A different cutoff
  can change the score, Pareto k and the warning. At least five ratios must exceed the cutoff, so fewer than
  25 draws always give a warning for a varying likelihood.
- [WAIC](https://mc-stan.org/loo/reference/waic.html) uses the log posterior mean likelihood minus the sample variance
  of the log likelihood for each unit. Call `observed.Waic()` on each model. Variances above 0.4 trigger a warning.
- Larger expected log predictive density (`Elpd`) is better. `InformationCriterion` is −2 × ELPD.
  A positive difference favors the candidate. The [paired standard error](https://mc-stan.org/loo/reference/loo_compare.html)
  is the sample standard deviation of the unit differences times the square root of `UnitCount`.
  It is undefined for one unit and can be imprecise in very small examples like this one.
- A row [without trials](Likelihoods.md#fit-counts-with-any-probability) has only one possible outcome, so its score is
  0 under every model. If no row of a unit has trials, the unit predicts nothing. `UnitCount`, the standard error of a
  score and that of a difference then leave it out, and the printed tables say how many they leave out. `Pointwise` and
  `PointwiseDifferences` still have an entry for it. Two scores need the same rows, and that includes the rows without
  trials. Such a unit never has a warning, because there is nothing to estimate. If no unit has trials, `ModelRanking`
  gives every model the same weight.
- The [R package loo 2.10.1](https://github.com/stan-dev/loo/blob/v2.10.1/R/helpers.R#L39) and ArviZ count every row,
  also one without trials. Their standard errors then differ from the ones here. To get the same ones, leave such rows
  out of the data that you give them.

Compare the same criterion, response name, observations, trial counts and grouping. The distributions can differ. For
example, you can compare a binomial and a beta-binomial model of the same counts. For each row, both models must give
probabilities or both must give densities, because a density depends on the unit of measurement. When `Kind` is
`Censored`, each exact row gives a density and each censored row gives a probability. The limits must match.
`Distribution` names the distribution for display.

For [ordered answers](Likelihoods.md#fit-ordered-answers), every model that supplies answer labels must list them in
the same order. For supplied likelihoods with only numeric positions, check the order against the data yourself.
Group keys can differ. For example, `[0, 0, 1, 1]` and `[5, 5, 7, 7]` group the same rows into the same two units.
Each model retains its own keys for display. Keep both data sets in identical unit order. Without observation keys,
the comparison cannot detect swapped units with identical responses and denominators.

## Explain a score difference by unit

Declare an `ObservationTarget` on each model after `Observe` and before fitting. Use one distinct nonblank key per
original row in observation order, even for several measurements on a row. Include the scale, what is known at
prediction time and, for a forecast, the horizon with units. Use the same descriptions on both sides. Comparisons
use ordinal equality. These declarations cannot prove that two fits came from the same study. For two models of a study
that was bound to an analysis plan, [`BayesianLogitResult.LogLikelihood`](Analysis-plans.md#compare-two-models-of-one-study)
takes the keys from the binding, and the comparison checks the study too.

In C#, for a response named `y` with three visits, declare the target before sampling either model.

```csharp
var target = new ObservationTarget("y", ["v1", "v2", "v3"], "height in cm", "new participant");
first.IdentifyObservations(target);
second.IdentifyObservations(target);
```

In F#, call the same method on the model returned by `build`.

```fsharp
let keys = [| "v1"; "v2"; "v3" |]
let target = ObservationTarget("y", ReadOnlySpan keys, "height in cm", "new participant")
first.IdentifyObservations target
second.IdentifyObservations target
```

For independent rows, compare the `Loo()` or `Waic()` scores directly. To hold out whole participants, group each
likelihood before scoring. Labels 7 and 34 both refer to visits v1 and v3. Use a model that scores the required
[joint prediction](Held-out-data.md#score-an-entire-new-group).

```csharp
var reference = first.LogLikelihood(firstFit, "y").ByGroup([7, 9, 7]).Loo();
var candidate = second.LogLikelihood(secondFit, "y").ByGroup([34, 22, 34]).Loo();
var comparison = ModelComparison.Compare(reference, candidate);
var ages = new Dictionary<string, double> { ["v3"] = 12, ["v1"] = 8, ["v2"] = 10 };
foreach (var (pair, age) in comparison.ByUnit(ages, values => values.Min()))
    Console.WriteLine($"{pair.Reference.Unit} {pair.Candidate.Unit} {age} {pair.ElpdDifference}");
```

```fsharp
let reference = first.LogLikelihood(firstFit, "y").ByGroup(ReadOnlySpan [| 7; 9; 7 |]).Loo()
let candidate = second.LogLikelihood(secondFit, "y").ByGroup(ReadOnlySpan [| 34; 22; 34 |]).Loo()
let comparison = ModelComparison.Compare(reference, candidate)
let ages = readOnlyDict [ "v3", 12.; "v1", 8.; "v2", 10. ]
for struct (pair, age) in comparison.ByUnit(ages, fun values -> Seq.min values) do
    printfn "%d %d %g %g" pair.Reference.Unit pair.Candidate.Unit age pair.ElpdDifference
```

`ByUnit()` gives each pair in first-appearance order with its member keys and both `PointwiseScore` values.
The difference is candidate minus reference. The original unit keys identify which score to refit on each side.
Check `IsExactRefit` and `HasWarning` separately. A WAIC warning concerns variance. Only a PSIS estimate has
Pareto k. A single unit has no paired standard error.

A predictor dictionary can be in any order and must contain exactly the observation keys. For several rows in a unit,
choose a summary explicitly. Here it is the earliest age. For one row the original value is used. Predictors can differ
between models. The [batch examples](samples/Workflow/README.md) explain a change in predictive accuracy with a
predictor one model ignores.

For terms computed outside the graph, use `PointwiseLogLikelihood.FromValues(fit, kind, target, values, observations)`.
For groups, append their labels. For successes out of known trials, use
`PointwiseLogLikelihood.FromValues(fit, target, values, counts, groups)` with a `BinomialResponse` and an empty
span for ungrouped rows. Bind the keys to the original rows when computing the terms. Both models must supply
keys or neither may. A reloaded file lacks the original observations. Verify the inputs and recompute before pairing.

## Rank several models

`ModelRanking` takes any number of scores and compares each model with the best one. Here three distributions describe
the same 20 waiting times.

```csharp
double[] minutes = [0.4, 0.9, 1.1, 1.3, 1.6, 1.8, 2.0, 2.3, 2.5, 2.9, 3.2, 3.6, 4.1, 4.8, 5.5, 6.3, 7.9, 9.6, 14.2, 21.5];
var scores = new Dictionary<string, PredictiveScore>();
var next = new Dictionary<string, Predictions>();
Fit("exponential", m => new Exponential(m.Parameter("rate", new HalfNormal(1))));
Fit("log-normal", m => new LogNormal(m.Parameter("center", new Normal(1, 1)), m.Parameter("spread", new HalfNormal(1))));
Fit("normal", m => new Normal(m.Parameter("mean", new Normal(5, 5)), m.Parameter("sd", new HalfNormal(5))));

var ranking = ModelRanking.Create(scores);
Console.WriteLine(ranking);

void Fit(string name, Func<Model, RealDistribution> declare)
{
    var model = new Model();
    model.Observe("wait", declare(model), minutes);
    var fit = model.Sample(new NutsOptions(1));
    scores[name] = model.LogLikelihood(fit, "wait").Loo();
    next[name] = model.Simulate(fit, seed: 2);
}
```

```text
Models ranked by PSIS-LOO on 20 units, best first.

Model          ELPD  Difference  Paired SE  Weight  Warnings
-----------  ------  ----------  ---------  ------  --------
log-normal   -52.17        0.00       0.00    0.93         0
exponential  -52.90       -0.73       1.27    0.07         0
normal       -64.30      -12.13       4.48    0.00         1

Warning: The score of 'normal' is unreliable. 1 of 20 units has a Pareto k at or above the limit. The largest is 1.01.

Note: Not clearly worse than 'log-normal': 'exponential'. Each difference is at most 4 or at most twice its standard error, so it can be due to chance.

Note: The best of several models tends to look better than it is, because luck helps to decide which one comes first.
```

`ToString()` uses the invariant culture. For the culture of the machine, call `ranking.ToString(CultureInfo.CurrentCulture)`.

- **Differences.** `Models` runs from best to worst. The `Comparison` of each model is the result of
  `ModelComparison.Compare` with the best model as the reference, and the same checks apply. If the data of two models
  differ, the exception names both.
- **Clearly worse.** `IsClearlyWorse` needs a difference above 4 and above two standard errors. When two models make
  similar predictions, their difference is small and its standard error is [unreliable](https://doi.org/10.1214/25-BA1569).
  This is a rule of thumb and not a test.
- **Luck.** Each score has some error. The more models you compare, the more likely it is that one of them comes first
  because its error is large. Its score is then [too high](https://doi.org/10.1007/s11222-024-10442-4). If no model is
  clearly best, use the mix below or choose for another reason, such as simplicity.
- **Weights.** [Stacking](https://doi.org/10.1214/17-BA1091) finds the mix of the models that predicts left-out data best.
  A weight is not the probability that a model is true. A close second can have a weight near zero, if the first model
  already predicts everything that it does. Two copies of a model share the weight of one.

To predict with every model at once, mix their predictions by the weights:

```csharp
var mix = ranking.MixPredictions(next, seed: 3);
Console.WriteLine($"Chance of a wait over 10 minutes: {mix["wait"].Probability(wait => wait > 10):P0}");
```

This gives 13%. Each draw of the mix comes whole from one model, and `mix.Models` names it. The mix has as many draws as
the model with the fewest, in random order, so its summaries have no R-hat or effective sample size. Check those for each
model. Predict the same rows in the same order with every model. The mix keeps the variables that all of them predict,
but no regression coefficients, because the models can have different predictors. It checks that labels agree across all
models that supply them. Check the order of unlabeled rows yourself.

## Compare models by their evidence

How probable is each model after seeing the data? Start with prior model probabilities. Within each model,
integrate the likelihood of the **whole dataset** over its proper joint prior. For a question about accuracy
on held-out observations, use [predictive scores](#compare-predictive-accuracy).

Suppose a measurement of 10 cm has a standard deviation of 3 cm. Two models give the true length different
normal priors. Use the same observation key, units, transformation and conditioning rule in both models.

```csharp
static ModelEvidence Measure(double mean, double deviation, ulong seed)
{
    var model = new Model();
    var length = model.Parameter("length", new Normal(mean, deviation));
    model.Observe("y", new Normal(length, 3), [10.0]);
    model.IdentifyObservations(new("y", ["reading"], "cm", "baseline"));
    return model.Compile().EstimateEvidence(65536, seed, "identity");
}

var first = Measure(8, 1, 82201);
var second = Measure(10, 4, 82202);
double? probability = first.ProbabilityAgainst(second, priorProbability: 0.5);
```

```fsharp
let measure (mean: float) (deviation: float) seed =
    let model = Model()
    let length = model.Parameter("length", Normal(mean, deviation))
    model.Observe("y", Normal(length, 3.), [| 10. |])
    model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan [| "reading" |], "cm", "baseline"))
    model.Compile().EstimateEvidence(65536, seed, "identity")

let first = measure 8. 1. 82201UL
let second = measure 10. 4. 82202UL
let probability = first.ProbabilityAgainst(second, 0.5)
```

The predictive variances are 10 and 25. At equal prior odds the exact probability for the first model is
0.5641803271417954. The programs estimate it using independent prior samples. Inspect `LogEvidence` and
`LogEvidenceStandardError` on each result. They use natural logarithms. For a small likelihood a log estimate
can remain finite even when the likelihood rounds to zero.

The evidence depends on the prior, so give each model priors that state the same belief. The library compares the
observations of two models and cannot compare their beliefs. For regressions with different links, the same prior for a
slope states different beliefs. Put the prior on [chances at a few profiles](Priors.md) instead. The
[LaunchRisk sample](samples/LaunchRisk/README.md) compares three links this way, and shows how one observation changes
the answer.

### Add a batch without counting earlier observations twice

Declare each batch with its own `Observe` call and identify its rows with keys unique across all batches.
The first entry in `Batches` integrates over the prior. Each later `LogIncrement` conditions on all earlier
batches in declaration order. These increments sum to `LogEvidence`. The calculation sums the log likelihoods
within each draw before combining draws with their normalized log weights. This keeps shared parameters fixed
across observations. With a single Beta(2, 3) rate, the ordered outcomes 1, 0, 1 have probability
`(1/5) × (3/7) = 3/35`. Averaging each trial separately would give 0.096.

The same prior draws contribute to successive estimates. Each `LogIncrementStandardError` accounts for this pairing.
Use the reported error for the full log evidence instead of adding the errors of the increments. These are first-order
Monte Carlo errors.

Inspect each batch's `Weights` for the effective sample size, maximum weight and Pareto tail diagnostic. If any batch
in either model fails the tail check or falls below the requested effective count (100 by default), the probability is
unavailable. The effective count is the reciprocal of the sum of squared normalized weights. For independent prior
draws, a count of at least 100 puts the estimated standard error of the cumulative log evidence at or below 0.1.
Choose `minimumEffectiveSampleSize` for the precision you need.

A narrow likelihood can concentrate almost all weight on one draw. Even a large effective count cannot reveal a
region missed by all draws. Repeat with independent seeds and check the sensitivity to the priors.

Compare the same named batches in the same order, including the data, trial counts, keys, scale, horizon and
conditioning history. The built-in observation laws distinguish densities from probability masses. The
transformation label records what the caller did. It applies no change of variables. To recover the original
log density after whitening with a Cholesky factor, subtract the sum of the logs of its diagonal entries.
Do that separately when reporting densities in the original units.

Use sampleable built-in priors and normalized built-in observation laws with finite log likelihoods on the
draws. The estimator rejects free parameters, custom factors, custom distributions and supplied log likelihoods.
It cannot compare diffuse initializations or use a posterior fitted to the same data as a prior.
