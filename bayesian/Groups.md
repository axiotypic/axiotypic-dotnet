# Model groups

In a hierarchical model each group has effects of its own, and the groups share a distribution that the fit estimates. A
small group then borrows information from the others. The first three sections continue the
[school model](src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models).

## Declare group effects

A term such as `(line | school)` declares one block of effects. The terms on its left, here an intercept and a slope,
are the local design, and set the order of the coefficients. Each block gets one scale prior per column. It can be any
continuous distribution that gives only positive values, such as `HalfNormal` or `LogNormal`. A single coefficient uses
`GaussianGroupPrior.Diagonal(new HalfNormal(1))`. For independent intercepts and slopes use
`Varying(line, school, Covariance.Diagonal)` and `GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5))`.
Give each crossed or nested block its own name and pass all effects to `Observe` in declaration order. Gaussian
observations also need `standardDeviation:`. The linear predictor includes the offset and all deviations once, before
the inverse link. To record the log odds of success, use `spec.LinearPredictor(beta, varying: [u])`. `PredictMean` gives
the probability per trial. `PredictExpectedResponse` gives the expected number of successes. If `Observe` takes
deviations of your own as `additionalPredictor`, pass them to `LinearPredictor` or `PredictMean` too, because adding
them after the inverse link gives another value.

By default, the non-centered deviations of each group are `diag(scale) L z`, where the entries of `z` have independent
standard normal priors. The graph gathers the relevant deviations by key and multiplies by the local columns.
`school.intercept.effect` and `school.slope.effect` each contain one value per declared group in fitted key order. A
summary shows the key, such as `school.slope.effect[C]`. With several slopes the names use `slope1`, `slope2` and so on
in local column order. Corresponding `.scale` and `.z` draws are available.

These groups count as a sample from a wider population, and their deviations do not add up to zero. If the data hold every
group that you want to describe, you can [make the effects add up to zero](#make-the-effects-add-up-to-zero) instead.

The [LKJ construction][lkj] uses one logit per partial correlation. `school.correlation.logits` stores these coordinates.
`school.correlation` stores ordinary correlations in strict lower-triangle row order. With three coefficients the pairs
are (1,0), (2,0), (2,1). The transformed density includes the Jacobian once. Both prior simulation and NUTS use this
parameterization.

## Choose what the sampler moves

The sampler can move either of two sets of values. Both describe the same model and have the same posterior. One can be
much easier to sample than the other.

- **Standard normal values** are the default. The model samples one for each group and column, and the scales turn them
  into deviations. Use them with few rows per group.
- **Group means** are the coefficients of each group. The model samples them from a normal distribution around the
  population coefficients. Use them with many rows per group.

To sample the group means, pass the population coefficients and the choice.

```csharp
var u = model.GroupEffects("school", spec.Varying[0], prior, beta, GroupCoordinates.GroupMeans);
```

```fsharp
let! u = groupEffectsWith "school" spec.Varying[0] prior beta GroupCoordinates.GroupMeans
```

`GroupCoordinates.StandardNormal` gives the default form, so you can compare the two by changing one word. In both forms
`u` holds the deviations from the population coefficients, and the rest of the model stays the same. A summary shows
`school.intercept.mean` and `school.slope.mean` in place of the `.z` values.

We fitted both forms to simulated data with 30 groups. The intercepts of the groups had a standard deviation of 1, the
slopes 0.5, and the rows within a group 1. Each cell counts the fits of 12 datasets that passed `CheckSampling` at the
default settings.

| Rows per group | Intercept varies, standard normal | Intercept varies, group means | Slope varies too, standard normal | Slope varies too, group means |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 12 | 6 | 9 | 0 |
| 4 | 12 | 12 | 12 | 3 |
| 16 | 2 | 12 | 6 | 12 |
| 64 | 0 | 12 | 0 | 12 |

- **What counts as many rows depends on the data.** Group means suit groups whose own rows fix their coefficients
  closely. If the rows are noisier, or the groups differ less, that takes more rows. In the table, 4 rows were enough when
  only the intercept varied, but not when the slope varied too.
- **One choice covers the whole block,** and its columns can need different ones. If a fit fails its checks, try the
  other form.
- **A saved posterior needs a model in the form of its fit.** Predictions from the other form throw an exception.
- **Columns match by name.** A varying column uses the population coefficient of the column with the same name. If there
  is none, its population value is zero. The posterior is correct in both cases.

The [C# tests][coordinate-tests] and [F# tests][fsharp-tests] compare the two forms.

### Make the same choice for any normal or Student t prior

`Parameter` and `ParameterBy` take the choice too, if the prior is `Normal` or `StudentT`. It matters if the model
estimates the mean or the scale of that prior. `Coefficients` takes it [for the slopes of a
regression](Priors.md#estimate-the-scale-of-several-slopes).

```csharp
var mean = model.Parameter("mean", new Normal(0, 5));
var spread = model.Parameter("spread", new HalfNormal(2));
var level = model.Parameter("level", new Normal(mean, spread), sites, ParameterCoordinates.Standardized);
```

```fsharp
let! mean = parameter "mean" (normal 0. 5.)
let! spread = parameter "spread" (halfNormal 2.)
let! level = parameterOnWith "level" sites (normal mean spread) ParameterCoordinates.Standardized
```

- **`ParameterCoordinates.Values`** samples each level itself. A call without this argument does the same.
- **`ParameterCoordinates.Standardized`** samples how far each level is from the mean, in units of the spread. The model
  then calculates `level`, so you use it in the same way. A summary also shows the sampled values, as `level.z`.

**Start with standardized values if the model estimates the spread, and let the warnings tell you when to change.** If
the rows of each group fix its level closely, start with the values themselves. We
[fitted both forms][rule-test] to 360 simulated datasets. The groups differed with a standard deviation or scale of 1. A
row was a reading with standard deviation 2, or one success or failure. Each cell counts the fits that passed
`CheckSampling` at the default settings, out of 24.

| Rows per group | 5 groups, standardized | 5 groups, values | 12 groups, standardized | 12 groups, values | 50 groups, standardized | 50 groups, values |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 24 | 0 | 24 | 3 | 23 | 1 |
| 4 | 21 | 2 | 23 | 6 | 23 | 14 |
| 16 | 16 | 9 | 22 | 17 | 23 | 24 |
| 64 | 17 | 19 | 12 | 24 | 6 | 24 |
| 256 | 3 | 23 | 1 | 24 | 0 | 24 |

- **Only R-hat or ESS warnings with standardized values:** sample the values themselves. That passed for 103 of 108 such
  fits.
- **Divergences with the values themselves:** standardize them. That passed for 99 of 113 such fits. Both counts include
  24 more datasets, whose groups had different numbers of rows.
- **With 5 groups, both forms can fail.** So few groups say little about the spread. See [what else to
  change](Convergence.md#choose-what-to-change-after-a-warning).

[`SampleWithRepairs`](Convergence.md#let-the-library-try-the-changes) tries the other form for you when a fit fails.

Some calls depend on the form:

- **Starting values** name the sampled values. In the standardized form, give one for `level.z` and not for `level`.
- **Prior sensitivity** scales the prior of the sampled values. If you scale every prior, the scores can differ a lot
  between the forms. Name the priors of the mean and the spread instead: `priorNames: ["mean", "spread"]`.
- **Predictions from a saved posterior** need a model in the form of the fit.
- **Other priors** have no standardized form here, and the call throws. A log-normal value is the exponential of a normal
  one, so you can standardize its logarithm.

## Predict for fitted groups

Transform both designs using their training schemas and map each new key through the fitted lookup. Rows for school C
use the same fitted school deviations within each draw. Simulation generates separate observation noise for each row.

```csharp
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0d, 1, -1], name: "age10")];
var rows = spec.Design.Schema.Transform(frame);
var local = u.Block.Design.Schema.Transform(frame);
var keys = (GroupIndex<string>)u.Block.Groups;
var future = u.ForRows(local, keys.Map(["C", "A", "C"]));
model.Outcome("next", spec, rows, beta, varying: [future], trials: [10, 12, 10]);
var means = model.PredictExpectedResponse(fit)["next"];
var simulated = model.Simulate(fit, seed: 456)["next"];
```

Call `ForRows` explicitly for a new population design even when an intercept-only block keeps its original local design
and membership. A predictor that doubles as a grouping must match the mapped keys on every row. The mapping rejects
missing or unseen keys. Adding observations for genuinely new groups requires [an explicit update model](Updates.md). A
plain prediction without the group terms is rejected. For reusable components, pass `model.Scope("school")` into an
ordinary method. Nested scopes qualify parameter and output names on the same model. [The F# example][design-graph]
checks a component against the diagonal formula, and [the C# tests][hierarchical-tests] compare a correlated component
with the formula and the independent two-slope fixture.

## Predict for previously unseen groups

Use `ForPrediction` to mix existing and new schools in the same outcome. Reuse the
transformed `rows` and `local` designs above. School A is fitted and school D is new.

```csharp
var schools = u.ForPrediction<string>(local, ["D", "A", "D"]);
model.OutcomeWithNewGroups("future", spec, rows, beta, [schools], trials: [10, 12, 10]);
var expected = model.PredictExpectedResponseWithNewGroups(fit, seed: 456)["future"];
var counts = model.Simulate(fit, seed: 456)["future"];
```

For each joint prior or posterior draw, school A uses its stored deviations. School D gets one fresh intercept and
slope using that draw's scales and correlation factor. The first and third rows share this pair even though their ages
differ. Other outcomes registered with the same `GroupEffect` reuse the pair for D. Separate blocks draw independently,
including crossed groupings. Supply one mapping per block in formula order.

`PredictExpectedResponseWithNewGroups` gives expected success counts conditional on the simulated deviations.
`Simulate` with the same seed reuses the deviations and adds independent observation noise. Average over draws
with their weights to estimate the mean across possible new groups. If any outcome needs a new deviation, seedless
`PredictExpectedResponse` rejects the request. A declared but unused level already has a fitted coordinate.
Missing keys remain invalid and the fitted comparer determines which keys are equivalent.

Prediction adds no parameters or evidence. To learn from observed counts at D, use [an update model](Updates.md) or
refit. The [F# test][fsharp-tests] registers the same kind of outcome in a named scope using `Step.ofFunc`.

## Which group does the rate describe?

In QuickStart, each draw gives a pair of population parameters, the average log odds `m` and the spread `s`. A group
with deviation `z` has success probability `p = logistic(m + s z)`. Compare these rows in the [C#][quickstart-csharp]
and [F#][quickstart-fsharp] output. The intervals describe rates before any observation noise.

| Row | What happens to z in each draw? | What does the 90% interval describe? |
| --- | --- | --- |
| `rate[0]` | Use the first group's fitted deviation, informed by 3 successes in 12 trials. | The rate in that same group. |
| `zeroRate` | Set z to zero. | The rate at the average log odds. |
| `newRate` | Draw one fresh standard normal z. | The rate in one new group, including variation between groups. |
| `populationRate` | Average p over the standard normal distribution of z. | The population mean rate, giving each group equal weight. |

Even if we knew that `m = 1` and `s = 1`, the central 90% of new group rates would range from about 0.344 to 0.934.
The population mean would be known exactly, about 0.697. The rate at zero deviation would be higher, about 0.731,
because the inverse link is nonlinear. At `s = 0` all groups have the same rate.

The [C# calculation][group-prediction] and its F# counterpart average over a grid from −8 to 8 in steps of 0.1.
Within each draw, keep `m` and `s` together and weight each probability by the standard normal density at its grid
point. Divide by the sum of the densities. This gives one population mean per draw. Check the grid again if you
change the model, especially if the spread can be much larger.

Across draws, `Summary()` uses the draw weights, equal here. Averaging `newRate` this way also estimates the overall
mean for a new group, with extra sampling error. Its quantiles still describe single groups. To get an interval for
the population mean, take the quantiles of `populationRate` instead. With these data the posterior means are about
0.442 at zero deviation and 0.448 averaged over groups.

How likely are zero or ten successes in ten trials in **one** new group? All ten trials share the same p. Average
`p^10 + (1-p)^10` over z first, then over the model draws. Using the population mean in the powers would give each
trial a fresh group. With `Normal(0, 1.5)` for m and `HalfNormal(1)` for s, the probability falls from about 0.188
under the prior to 0.035 after fitting. See [prior sensitivity][prior-sensitivity] and
[prediction for a held-out group][held-out-group] for related checks.

The [CatchRates sample][catch-rates] reports the same four rates for counts with a log link. There the average over new
groups has a formula. With a gamma prior on the precision, the posterior mean of that average is infinite, so the sample
reports medians.

In [brms][brms-groups], `re_formula = NA` omits group effects. Allowing new levels and choosing
`sample_new_levels = "gaussian"` draws fresh effects from the fitted population. [Stan's mixed predictive
replication][stan-mixed] also keeps each draw's population parameters, draws new group effects and simulates
observations, as `Simulate` does for school D above.

## Average over a reference population

Suppose we plan 200 more trials: 60 in group 2, 40 in group 4 and 100 in groups that we have not seen. What share do we
expect to succeed? The answer depends on the mix of groups, so describe the population first. In QuickStart the unit is
one trial, and each cell is a group with its number of trials. The [C# calculation][reference-population] and its
[F# counterpart][reference-population-fsharp] then use two kinds of weight.

1. **Cell counts apply within a draw.** Use the inverse link to get the rate in each group. Multiply each rate by the
   group's share of the trials, then add them up. This gives one probability per draw.
2. **Draw weights apply across draws.** `Summary()` uses them for the mean and quantiles of those probabilities. They
   are equal after `Sample` and can differ after [an update](Updates.md).

You can check this by hand with two draws of the rates in two groups. The groups have 1 trial and 3 trials.

| Draw | Draw weight | Rate in group 0 | Rate in group 1 | Average over the four trials |
| --- | ---: | ---: | ---: | --- |
| First | 3 | 0.2 | 0.8 | (0.2 + 3 × 0.8) / 4 = 0.65 |
| Second | 1 | 0.8 | 0.2 | (0.8 + 3 × 0.2) / 4 = 0.35 |

Equal draw weights would give (0.65 + 0.35) / 2 = 0.5. The posterior mean with the stated weights is
(3 × 0.65 + 0.35) / 4 = 0.575. If you average the log odds in each draw and then apply the inverse link,
you get about 0.583, which is not the mean probability.

QuickStart does the same with the fitted rates.

| Row | Population | What does it describe? | Posterior mean |
| --- | --- | --- | ---: |
| `studyRate` | The 296 trials in the data, in the same eight groups | Probability per trial | About 0.47 |
| `planRate` | 200 trials, including 100 spread over many new groups | Probability per trial | About 0.39 |
| `planCount` | Same plan | Expected successes, 200 times `planRate` | About 78 |
| `oneGroupRate` | 200 trials, including 100 together in one new group | Probability per trial | About 0.39 |
| `oneGroupCount` | Same plan with one new group | Expected successes, 200 times `oneGroupRate` | About 78 |

- **A new population is a new question.** The first two rows use the same draws of the same fit. They differ only
  because the plan has another mix of groups, so neither one corrects the other. Report the population with the result.
- **The intervals describe expected counts.** They leave out the binomial variation in the trials themselves.
  Use `Simulate` to predict the number that you will observe.
- **Fitted groups need no integration.** Each uses its own deviation from the same draw.
- **A population average integrates over new groups.** For `planRate`, use `populationRate`, the average over z in
  each draw. Setting z to zero gives a different answer because the inverse link is nonlinear. This calculation
  assumes the new groups come from the same population as the eight in the data. Its interval leaves out variation
  from selecting a particular set of new groups.
- **One new group needs a fresh effect.** For `oneGroupRate`, the 100 trials share the same `newRate` within each
  draw. The mean agrees with `planRate` up to sampling error. The interval also includes variation between groups.

The calculation refuses a negative count, a population with no trials and a group that the model did not fit. To allow
the last, pass a single rate per draw for all unfitted cells. The helper rejects a vector of rates because the cells
have no mapping to its entries. The program prints how many planned trials depend on that choice.

## Compose a varying intercept

You can also write the group effects yourself. Use the design of the
[Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression) with a new model. The
first and last observations come from the South site and the middle one from the North site. Both site effects share one
positive scale.

```csharp
using Axiotypic.DataFrames;

string[] site = ["South", "North", "South"];
var sites = GroupIndex.Create(Series.Create(site, name: "site"), levels: ["North", "South"]);

var varying = new Model();
var population = varying.Coefficients("beta", design.Schema, new Normal(0, 1));
var scale = varying.Parameter("scale", new HalfNormal(1));
var z = varying.ParameterBy("z", new Normal(0, 1), sites);
var effect = scale * z;
varying.Observe("y", spec, population, standardDeviation: 1, additionalPredictor: effect[sites]);
var compiled = varying.Compile(); // beta[0], beta[1], log(scale), z[0], z[1]
```

```fsharp
open Axiotypic.DataFrames

let sites =
    GroupIndex.Create(Series.Create([| "South"; "North"; "South" |], name = "site"), levels = [| "North"; "South" |])

let varying =
    bayes {
        let! population = coefficients "beta" design.Schema (Normal(0., 1.))
        let! scale = parameter "scale" (HalfNormal 1.)
        let! z = parameterBy "z" sites (Normal(0., 1.))
        let effect = scale * z
        do! observeGaussianWithEffects "y" spec population (Expr.FromDouble 1.) (effect[sites])
    }
    |> build
```

`ParameterBy` declares one value per site. `effect[sites]` then gives each row the value of its site. It is the same as
`Functions.ByRow(sites, effect)`.

- **A lookup by another grouping throws `ArgumentException`,** even if both groupings have the same number of levels. A
  second call to `GroupIndex.Create` makes another grouping, so create it once and use it in both places. For new rows,
  use `sites.Map(keys)`.
- **Positions count from zero.** `effect[0]` is the value for the North site, and `effect[1] - effect[0]` is the
  difference between the sites. To look up several positions, pass an array, such as `effect[codes]`. This is the same
  as `Functions.Gather(effect, codes)`.
- **Codes are not checked against a grouping.** They only have to be in range. The codes of another grouping, or codes
  from R that count from 1, can then give a wrong model without an error. Prefer the grouping itself for the groups of
  rows.
- **An operator takes an array of numbers.** For a slope `b` and a `double[]` with one dose per row, write `b * dose`.

Each block in `compiled.Parameters` records its coordinate transform and optional named `Dimension`.
For coefficient blocks, `Schema.Columns` supplies the column labels in parameter order.
`compiled.CoordinateCount` counts all unconstrained coordinates.

A `HalfNormal` prior transforms each unconstrained position u to exp(u). Its log factor includes the
half-normal normalization and the log Jacobian u, once for each value. The reverse pass sums derivatives at repeated group
indices and at a scalar used across a vector. For a custom target declare real coordinates with
`model.FreeParameter(name)` and add a scalar factor with `model.AddLogDensity(expression)`. Include the
Jacobian yourself for any transformation you introduce when defining a density on another scale.
Without such a factor, the prior density of a free parameter is flat. One call to `AddLogDensity` prevents prior
sampling and prior scoring for the whole model. The model cannot tell which factors describe priors and which
describe data. To keep these operations available, [define a distribution](Custom-models.md#define-a-distribution).

Suppose `z` is a free vector of length two and the log density reads only `z[0]`. The density is
constant along `z[1]`, so its integral diverges. You can compile and evaluate this expression. NUTS refuses to sample
and names the unused element. Saving `z[1]` as an output leaves the problem in place. Give the vector a proper prior,
include the missing element in a suitable density or remove it.

This check covers vectors read only by direct lookups in the density. A lookup in the result of another lookup can hide
an unused element. For example, let `both` be `z[codes]` with the codes 0 and 1. Then `both[0]` reads both elements in
the first lookup, so the check passes even though only `z[0]` contributes to the result. You still need to check that
the posterior is proper and the model is identifiable.

## Make the effects add up to zero

`ZeroSumEffects` declares one effect per group, and in every draw the effects add up to zero. An intercept is then the
average over exactly these groups, each with the same weight. In this example a country has three regions. Each region
has two readings, with a known standard deviation of 0.5.

```csharp
using Axiotypic.DataFrames;

string[] region = ["North", "South", "East", "North", "South", "East"];
var regions = GroupIndex.Create(Series.Create(region, name: "region"), levels: ["North", "South", "East"]);

var model = new Model();
var average = model.Parameter("average", new Normal(0, 5));
var scale = model.Parameter("scale", new HalfNormal(1));
var effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups(regions));
model.Observe("y", new Normal(average + effect[regions], 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 3.2]);
model.Outcome("next", new Normal(average + effect[regions.Map(["East", "North"])], 0.5), 2);
```

```fsharp
open System
open Axiotypic.DataFrames

let region = [| "North"; "South"; "East"; "North"; "South"; "East" |]
let regions = GroupIndex.Create(Series.Create(region, name = "region"), levels = [| "North"; "South"; "East" |])
let next = regions.Map(ReadOnlySpan [| "East"; "North" |])
let readings = [| 2.1; 3.4; 2.9; 1.8; 3.9; 3.2 |]

let model =
    bayes {
        let! average = parameter "average" (normal 0. 5.)
        let! scale = parameter "scale" (halfNormal 1.)
        let! effect = zeroSumEffects "region" (Dimension.ForGroups regions) scale
        do! observeValues "y" (normal (average + effect[regions]) 0.5) readings
        do! outcomeValues "next" (normal (average + effect[next]) 0.5) 2
    }
    |> build
```

The draws hold `region[North]`, `region[South]` and `region[East]`, in the order of the levels. The outcome `next`
predicts one more reading in the East and one in the North. After you [reload a saved posterior](Saved-draws.md),
declare the same model and predict in the same way. The levels must have the same order as in the fit, or the prediction
throws `ArgumentException`. The model samples `region.z`, which has one value fewer than there are groups, and
calculates the effects from it. No value of `region.z` belongs to one region.

Which effects should you use? It depends on what the intercept should describe.

- **Use `ZeroSumEffects` if the data hold every group that you want to describe,** such as all the regions of a country
  or all the waves of a survey.
- **Use `GroupEffects` if the groups are a sample from a wider population,** or if you need predictions for a new group.
  Its intercept is the average of that population. The interval of the intercept is then usually wider, because these
  groups can differ from the population by chance.

The scale is the standard deviation of independent normal effects before you subtract their average. The `ZeroSumNormal`
of PyMC gives it the same meaning. With K groups and scale s, the prior has these standard deviations.

| Quantity | Standard deviation | With three groups and s = 1 |
| --- | --- | ---: |
| Difference between two effects | s√2, as for independent effects | 1.414 |
| One effect | s√(1 − 1/K) | 0.816 |

If your prior describes the standard deviation of one effect, multiply the scale by √(K / (K − 1)).

```csharp
var effect = model.ZeroSumEffects("region", scale * Math.Sqrt(3d / 2), Dimension.ForGroups(regions));
```

```fsharp
let! effect = zeroSumEffects "region" (Dimension.ForGroups regions) (scale * sqrt (3. / 2.))
```

- **A group without rows counts too.** Each level of the grouping has an effect, and the intercept averages over all of
  them. Leave out a level that you do not want in the average.
- **The average is on the scale of the predictor.** With a log link the intercept is the average of the log rates, and
  its exponential is not the average rate. The same holds for log odds. See
  [Which group does the rate describe?](#which-group-does-the-rate-describe)
- **Many rows per group can need the other form.** With an estimated scale, the sampler can then be slow and fail its
  checks. [Sample the effects on their own scale](#sample-the-effects-on-their-own-scale) instead.

### Sample the effects on their own scale

The sampler can move either of two sets of values for these effects. Both describe the same model and have the same
posterior.

- **Standard normal values** are the default. The model multiplies them by the scale and calculates the effects from the
  result. Use them if many of the groups have few rows.
- **Values on the scale of the effects** come from a normal distribution whose standard deviation is the scale. The model
  calculates the effects from them in the same way. Use them if nearly every group has many rows and the model estimates
  the scale.

```csharp
var effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups(regions), ZeroSumCoordinates.EffectScale);
```

```fsharp
let! effect = zeroSumEffectsWith "region" (Dimension.ForGroups regions) scale ZeroSumCoordinates.EffectScale
```

`ZeroSumCoordinates.StandardNormal` gives the default form. In both forms `effect` holds the same effects, and the rest
of the model stays the same. A summary shows `region.contrast` in place of `region.z`. A saved posterior needs a model in
the form of its fit, and predictions from the other form throw `ArgumentException`.

We fitted both forms to simulated readings with a known standard deviation of 1 within groups. The groups had a standard
deviation of 1 too, and the model estimated it. Each cell counts the fits of 100 datasets that passed `CheckSampling` at
the default settings.

| Rows per group | 5 groups, standard normal | 5 groups, effect scale | 30 groups, standard normal | 30 groups, effect scale |
| --- | ---: | ---: | ---: | ---: |
| 1 | 97 | 7 | 100 | 44 |
| 4 | 100 | 53 | 100 | 100 |
| 16 | 81 | 89 | 91 | 100 |
| 64 | 49 | 99 | 6 | 100 |
| 1 and 64 in turn | 47 | 71 | 86 | 99 |
| 1, 4, 16 and 64 in turn | 34 | 71 | 91 | 100 |
| 1 in one group, 64 in the others | 53 | 94 | 13 | 100 |
| 64 in one group, 1 in the others | 35 | 32 | 100 | 65 |

- **What counts as many rows depends on the data.** If the readings are noisier, or the groups differ less, it takes more
  rows. If a fit fails its checks, try the other form.
- **If most groups have only one or two rows, keep the default,** even if one group has many. The last row of the table
  shows such a case.
- **With few groups and unequal numbers of rows, keep the default and make the run longer.** We set `TargetAcceptance` to
  0.99, `Warmup` to 1,000 and `Draws` to 4,000. For 5 groups and the last four rows of the table, the default form then
  passed 95 to 99 of the 100 fits. The effect scale passed 34 to 95.
- **If the scale is a number, keep the default.** With the scale fixed at 0.2 or at 5, each form passed all 240 fits that
  we tried.

The [C# tests][zero-sum-tests] and [F# tests][zero-sum-fsharp-tests] run the example and check the standard deviations.

### Use a table for two groupings

Suppose that a survey asks three age groups the same question in two years. `ZeroSumEffects` can give each year and each
age group an effect. The model then assumes that the age groups differ by the same amount in both years.
`ZeroSumTable` adds an effect for each age group in each year, so the difference can change. Every row and every column
of the table adds up to zero, so the other effects keep their meaning. The effect of a year still says how far its
average over these age groups is from the average of all the cells. The effect of an age group says the same for its
average over these years. In this example each cell has one average answer, with a known standard deviation of 0.2.

```csharp
using Axiotypic.DataFrames;

int[] year = [2024, 2024, 2024, 2025, 2025, 2025];
string[] age = ["18-39", "40-64", "65+", "18-39", "40-64", "65+"];
var years = GroupIndex.Create(Series.Create(year, name: "year"), levels: [2024, 2025]);
var ages = GroupIndex.Create(Series.Create(age, name: "age"), levels: ["18-39", "40-64", "65+"]);

var model = new Model();
var average = model.Parameter("average", new Normal(0, 5));
var yearEffect = model.ZeroSumEffects("year", 1, Dimension.ForGroups(years));
var ageEffect = model.ZeroSumEffects("age", 1, Dimension.ForGroups(ages));
var table = model.ZeroSumTable("year:age", 0.5, Dimension.ForGroups(years), Dimension.ForGroups(ages));
var mean = average + yearEffect[years] + ageEffect[ages] + table[years, ages];
model.Observe("y", new Normal(mean, 0.2), [3.1, 3.4, 4.0, 2.7, 3.3, 4.4]);
```

```fsharp
open Axiotypic.DataFrames

let year = [| 2024; 2024; 2024; 2025; 2025; 2025 |]
let age = [| "18-39"; "40-64"; "65+"; "18-39"; "40-64"; "65+" |]
let years = GroupIndex.Create(Series.Create(year, name = "year"), levels = [| 2024; 2025 |])
let ages = GroupIndex.Create(Series.Create(age, name = "age"), levels = [| "18-39"; "40-64"; "65+" |])
let answers = [| 3.1; 3.4; 4.0; 2.7; 3.3; 4.4 |]

let model =
    bayes {
        let! average = parameter "average" (normal 0. 5.)
        let! yearEffect = zeroSumEffects "year" (Dimension.ForGroups years) 1.
        let! ageEffect = zeroSumEffects "age" (Dimension.ForGroups ages) 1.
        let! table = zeroSumTable "year:age" (Dimension.ForGroups years) (Dimension.ForGroups ages) 0.5
        let mean = average + yearEffect[years] + ageEffect[ages] + table[years, ages]
        do! observeValues "y" (normal mean 0.2) answers
    }
    |> build
```

The draws hold `year:age[2024, 18-39]`, `year:age[2024, 40-64]` and so on, with the cells of each year together.
`table[years, ages]` looks up the cell of each row of the data. `table[1, 2]` is one cell, here the last age group in the
last year. To predict, pass a `Map` of each grouping, such as `table[years.Map([2025]), ages.Map(["65+"])]`. After a
reload both groupings need their levels in the same order as in the fit.

- **Keep the effects of the rows and the columns.** The table holds only what the year and the age group do not explain
  together. Without `yearEffect`, the model would assume that both years have the same average.
- **A cell without rows has an effect too.** The prior and the other cells of its row and column give it.
- **A small table says little about its own scale.** With R rows and C columns the model samples (R − 1)(C − 1) values,
  which is only two here. Two values tell you little about a standard deviation, so the prior of an estimated scale
  matters a lot. This example sets the scale to a number instead.
- **Many rows of data per cell can need the other form.** With estimated scales, the sampler can then be slow and fail its
  checks. [Choose the form for a table](#choose-the-form-for-a-table) says when to change it.

The scale is the standard deviation of independent normal effects before you subtract the average of each row and of
each column, and add back the average of the table. `ZeroSumNormal` of PyMC gives it the same meaning if
`n_zerosum_axes` is 2. With scale s the prior has these standard deviations.

| Quantity | Standard deviation | With two rows, three columns and s = 1 |
| --- | --- | ---: |
| One effect | s√((1 − 1/R)(1 − 1/C)) | 0.577 |
| Difference between two columns in one row | s√(2(1 − 1/R)) | 1 |
| That difference in one row less the same difference in another | 2s, as for independent effects | 2 |

If your prior describes the standard deviation of one effect, multiply the scale by √(R / (R − 1) × C / (C − 1)).

The [C# tests][zero-sum-table-tests] run the example and check the standard deviations. The
[F# tests][zero-sum-fsharp-tests] run the example too.

#### Choose the form for a table

A table offers the same [two forms](#sample-the-effects-on-their-own-scale) as one set of groups. Choose the form for the
rows, the columns and the table separately.

```csharp
var scale = model.Parameter("scale", new HalfNormal(1));
var table = model.ZeroSumTable("year:age", scale, Dimension.ForGroups(years), Dimension.ForGroups(ages),
    ZeroSumCoordinates.EffectScale);
```

```fsharp
let! scale = parameter "scale" (halfNormal 1.)
let! table =
    zeroSumTableWith
        "year:age"
        (Dimension.ForGroups years)
        (Dimension.ForGroups ages)
        scale
        ZeroSumCoordinates.EffectScale
```

We fitted tables with 4 rows and 6 columns to simulated readings with a known standard deviation of 1. The rows, the
columns and the cells also had a standard deviation of 1 each, and the model estimated all three. Each cell below counts
the fits of 100 datasets that passed `CheckSampling` at the default settings.

| Readings per cell | All standard normal | Rows and columns on the effect scale, table standard normal | All on the effect scale |
| --- | ---: | ---: | ---: |
| 1 | 97 | 35 | 17 |
| 4 | 71 | 87 | 81 |
| 16 | 30 | 90 | 99 |
| 64 | 13 | 66 | 100 |
| 1 and 64 in alternate columns | 49 | 92 | 90 |
| 1, 4, 16 and 64 in turn | 51 | 87 | 88 |

- **Count the readings of a row, a column and a cell separately.** A row has the readings of all its cells. With 4
  readings per cell, each row here has 24 and each column 16. The effect scale then suits the rows and the columns, and
  either form suits the table.
- **With one reading per cell, keep the default for all three.** Each row here then has 6 readings and each column 4.
- **With many readings in every cell, sample all three on the effect scale.**
- **If a fit still fails its checks, make the run longer.** We set `TargetAcceptance` to 0.99, `Warmup` to 1,000 and
  `Draws` to 4,000, and kept the default form for all three. With 4 readings per cell, with 16, and with 1, 4, 16 and 64
  in turn, 119 of the 120 fits then passed.
- **With 64 readings per cell, the default form needs a still longer run.** We also fitted 12 datasets for each of two
  tables, 2 by 3 and 4 by 6. With the settings above, 11 and 6 of the 12 passed. All 24 passed with `TargetAcceptance`
  at 0.999, `Warmup` at 3,000, `MaxDepth` at 12 and `Draws` at 4,000.
- **If the scales are numbers, keep the default.** All 24 of those fits passed at the default settings when we fixed the
  three scales at 1.

The [C# tests of the two forms][zero-sum-table-form-tests] compare them.

[catch-rates]: samples/CatchRates/README.md
[quickstart-csharp]: samples/QuickStart/QuickStart.cs
[group-prediction]: samples/QuickStart/GroupPrediction.cs
[reference-population]: samples/QuickStart/ReferencePopulation.cs
[reference-population-fsharp]: samples/QuickStart/ReferencePopulation.fs
[prior-sensitivity]: Priors.md#how-much-does-the-prior-matter
[held-out-group]: Held-out-data.md#score-an-entire-new-group
[brms-groups]: https://github.com/paul-buerkner/brms/blob/79e84a3b592f01d541d4f735d11228fadf7f002a/man/prepare_predictions.Rd#L44-L63
[stan-mixed]: https://github.com/stan-dev/docs/blob/5c77548f13f4c97610b6824ffac8ff12a3ffd6c6/src/stan-users-guide/posterior-predictive-checks.qmd#L425-L469
[quickstart-fsharp]: samples/QuickStart/QuickStart.fsx
[design-graph]: ../docs/design-graph.fsx
[coordinate-tests]: test/Axiotypic.Statistics.Bayesian.Tests/GroupCoordinatesTests.cs
[rule-test]: ../docs/bayesian-diagnosis/README.md#do-the-ranges-hold-for-other-data
[hierarchical-tests]: test/Axiotypic.Statistics.Bayesian.Tests/HierarchicalTests.cs
[fsharp-tests]: test/Axiotypic.Statistics.Bayesian.FSharp.Tests/BayesTests.fs
[zero-sum-tests]: test/Axiotypic.Statistics.Bayesian.Tests/ZeroSumEffectsTests.cs
[zero-sum-table-tests]: test/Axiotypic.Statistics.Bayesian.Tests/ZeroSumTableTests.cs
[zero-sum-table-form-tests]: test/Axiotypic.Statistics.Bayesian.Tests/ZeroSumTableFormTests.cs
[zero-sum-fsharp-tests]: test/Axiotypic.Statistics.Bayesian.FSharp.Tests/ZeroSumEffectsTests.fs
[lkj]: ../docs/multiple-varying-slopes.md#implement-the-lkj-prior
