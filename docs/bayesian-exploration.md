# Exploring Bayesian models in C# and F#

**Proposal.** Let a C# or F# program answer the questions that [ArviZ](https://www.arviz.org/) answers for Python: did
the sampler work, what did the model learn, does it predict data like ours, and which model predicts best? The
[review](bayesian-exploration-review.md) compares the two function by function, and the
[plan](bayesian-exploration-plan.md) divides the work into tasks. The examples combine existing calls with proposed
APIs marked **new**. For examples that run against this source tree, see the
[Bayesian guide](../bayesian/src/Axiotypic.Bayesian/README.md).

ArviZ 1.4.0 has 59 functions for statistics and 38 for plots, apart from its classes and helpers. Match its range of
questions and do not copy its functions one by one. Some answer the same question twice, some serve Python's data
structures, and a few give results that are easy to misread. The [review](bayesian-exploration-review.md#statistics)
accounts for every one.

- **Much of the calculation exists.** `Axiotypic.Bayesian` has summary tables, sampler diagnostics, predictive
  checks, leave-one-out scores, model rankings and prior sensitivity. The proposed figures would show these results.
- **The statistics need not wait for the figures.** Each picture shows numbers that a caller can also read. Those
  numbers belong in Numerics and Bayesian. Figures need Plot.
- **ArviZ stays available.** A program can already [open saved draws in ArviZ](../bayesian/arviz-export/README.md). So
  this work is for people who want no Python step. Start with what they need in every analysis.

## Terms

| Term | Meaning |
| --- | --- |
| Draw, chain | A draw is one plausible set of values for every unknown in the model. A chain is one run of the sampler, which gives draws in order. |
| R-hat | Compares the spread between chains with the spread inside each. A value near 1 means that the chains agree. |
| Effective sample size (ESS) | Neighboring draws resemble each other. The ESS is the number of independent draws that would give the same precision. |
| Monte Carlo standard error (MCSE) | How far a reported number, such as a mean, would typically move if you ran the sampler again. |
| E-BFMI | Compares the change in energy from one draw to the next with the overall spread of energy. A low value warns that the sampler may explore the tails slowly. |
| Kernel density estimate (KDE) | A smooth curve in place of a histogram. |
| Predictive check | Simulate data from the model and compare them with the data that you have. |
| Probability integral transform (PIT) | The predictive probability at or below the observation. For counts, randomize within the probability step at the observation. |
| Leave-one-out score (LOO) | How well the model predicts each observation from the others. An approximation avoids a new fit for each one, and its Pareto k says when not to trust it. |
| Calibration | Of the cases that the model gave a 30% chance, did about 30% happen? |
| Stacking | Gives each model a weight, so that the weighted mix predicts left-out data as well as possible. |

## A session in C#

The model has eight schools. Each school's true effect `theta` varies around a common mean `mu` with standard deviation
`tau`.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Bayesian;
using Axiotypic.Bayesian.Plot;
using Axiotypic.Modeling;
using Axiotypic.Plot;

double[] effects = [28, 8, -3, 7, -1, 1, 18, 12];
double[] errors = [15, 10, 16, 11, 9, 11, 10, 18];

var model = new Model();
var mu = model.Parameter("mu", new Normal(0, 5));
var tau = model.Parameter("tau", new HalfNormal(5));
var school = new Dimension("school", ["A", "B", "C", "D", "E", "F", "G", "H"]);
var z = model.Parameter("z", new Normal(0, 1), school);
var theta = model.Deterministic("theta", mu + tau * z, school);
model.Observe("y", new Normal(theta, Expr.Constant(errors)), effects);
var fit = model.Sample(new NutsOptions(1));
```

### Check the sampler and summarize

```csharp
var check = fit.CheckSampling();
foreach (var finding in check.Findings)
{
    Console.WriteLine(finding);
}
foreach (var missing in check.Unavailable)
{
    Console.WriteLine(missing);
}

var chosen = fit.Quantities.Where(q => q.Variable.Name is "mu" or "tau" or "theta");
Console.WriteLine(chosen.Summary());
```

[`CheckSampling`](../bayesian/src/Axiotypic.Bayesian/README.md#check-convergence-and-sampling-precision) reports
warnings and checks it could not run. Read both lists. Use `Quantities` to choose the rows of the summary table.
This example shows the columns for a run of the model above with 4 chains of 1,000 draws.

```text
90% central interval
name      mean     sd       5%    95%   mcse  ess bulk  ess tail   rhat
mu        4.39  3.299  -0.9704   9.94  0.044      5479      2475  1.001
tau       3.33  2.514   0.2815   8.11  0.045      2438      1605  1.001
theta[A]  5.84  5.084   -1.667  14.74  0.074      4870      3530  1.001
theta[B]  4.85  4.464   -2.324  12.25   0.06      5519      3093  1.001
theta[C]  3.96  5.053   -4.776  11.76  0.072      5112      3166  1.000
theta[D]  4.78  4.756   -2.744  12.49  0.067      5068      3303  1.002
theta[E]  3.69  4.522   -4.051  10.66  0.062      5400      3422  1.001
theta[F]  4.16  4.731   -3.365  11.65  0.065      5366      3218  1.002
theta[G]  6.16  4.782   -1.028   14.6  0.071      4631      2846  1.003
theta[H]  4.77  4.978   -3.059  12.74  0.067      5724      3335  1.002
```

### Look at the draws

```csharp
void Save(string path, Figure figure)
{
    using var file = File.Create(path);
    figure.WriteSvg(file);
}

Save("ranks.svg", BayesPlots.Rank(chosen));
Save("schools.svg", BayesPlots.Forest(chosen).WithTitle("Effect of coaching"));

var first = fit.Quantities.Single(q => q.Name == "theta[A]");
var curve = first.Density();
```

`BayesPlots` is **new**. Each method returns an ordinary `Figure`, so a caller can change its title or theme, or replace
a layer.

### Compare predictions with the data

```csharp
var before = model.CheckPredictions(model.SamplePrior(1000, seed: 2), "y", seed: 3);
var after = model.CheckPredictions(fit, "y", seed: 4);

var largest = after.Statistic(values => TensorPrimitives.Max(values));
Console.WriteLine($"Observed {largest.Observed}. Share of simulations at or above it: {largest.AtLeastObserved:P0}.");

Save("predictions.svg", BayesPlots.Densities(after));
```

`CheckPredictions` uses the observed values held by the model.
Draws from the prior give a prior check, and draws from the fit give a posterior one.

### Compare models

```csharp
var partial = model.LogLikelihood(fit, "y").Loo();
var complete = pooled.LogLikelihood(pooledFit, "y").Loo();
var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["partial pooling"] = partial,
    ["complete pooling"] = complete,
});
Console.WriteLine(ranking);

var refitted = partial.RefitFlagged(new NutsOptions(5), split =>
{
    var (training, fitLaw, predict) = Laws(split.Training(errors), split.HeldOut(errors));
    return split.Prepare(training, fitLaw, predict);
});
var byDistrict = model.CrossValidate("y", district, new NutsOptions(100), rebuild: split =>
{
    var (training, fitLaw, predict) = Laws(split.Training(errors), split.HeldOut(errors));
    return split.Prepare(training, fitLaw, predict);
});

static (Model, Normal, Normal) Laws(double[] train, double[] heldOut)
{
    var training = new Model();
    var mean = training.Parameter("mu", new Normal(0, 5));
    var spread = training.Parameter("tau", new HalfNormal(5));
    Normal Law(double[] se)
    {
        var error = Expr.Constant(se);
        return new Normal(mean, Functions.Sqrt(spread * spread + error * error));
    }
    return (training, Law(train), Law(heldOut));
}
```

Here `pooled` and `pooledFit` are a second model of the same data, and `district` has a number for the district of each
school. [`RefitFlagged`](../bayesian/samples/Refits/README.md) fits the model again without each school whose
approximate score has a warning. Each school has its own standard error, so the builder selects the corresponding
errors for training and prediction. Integrating out each independent school effect adds its variance to the
measurement variance. Check `refitted.Attempts` before using `refitted.Score`. `CrossValidate` holds out a whole
district for each fit and scores the schools separately. For repeated visits, supply a participant key per row
as `units` and [integrate a shared effect across visits](../bayesian/samples/GroupFolds/README.md).

### Start from draws made elsewhere

```csharp
var stan = ExternalDraws.Create(
    ExternalVariable.FromChains("mu", [firstChain, secondChain]),
    ExternalVariable.FromChains("tau", [firstTau, secondTau]));
Console.WriteLine(stan.Quantities.Summary());
```

`ExternalDraws` is **new**. It gives draws from Stan, or from a sampler of your own, the same summaries and figures. It
has no divergences, energy or model. It therefore has no `CheckSampling`, and a call to it does not compile.

## The same session in F#

F# uses the same types, and starts here from the same `model`, `fit` and second model. The Bayesian and Plot modules
that exist today cover the pipelines, so this needs no new F# package.

```fsharp
open System.IO
open System.Numerics.Tensors
open Axiotypic.Bayesian
open Axiotypic.Bayesian.Plot
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let save path (figure: Figure) =
    use file = File.Create path
    figure.WriteSvg(file)

let named names (draws: DrawSet) =
    draws.Quantities |> Seq.filter (fun q -> List.contains q.Variable.Name names)

// Check the sampler and summarize.
let check = fit.CheckSampling()
check.Findings |> Seq.iter (printfn "%O")
check.Unavailable |> Seq.iter (printfn "%O")

let chosen = fit |> named [ "mu"; "tau"; "theta" ]
printfn $"{chosen.Summary()}"

// Look at the draws.
chosen |> BayesPlots.Rank |> save "ranks.svg"

BayesPlots.Forest chosen
|> Figure.withTitle "Effect of coaching"
|> save "schools.svg"

// Compare predictions with the data.
let after = model.CheckPredictions(fit, "y", seed = 4UL)
let largest = after.Statistic(fun values -> TensorPrimitives.Max values)
printfn $"Observed {largest.Observed}. Share of simulations at or above it: {largest.AtLeastObserved:P0}."
after |> BayesPlots.Densities |> save "predictions.svg"

// Compare models.
let partial = model.LogLikelihood(fit, "y").Loo()
let complete = pooled.LogLikelihood(pooledFit, "y").Loo()

let ranking =
    ModelRanking.Create(dict [ "partial pooling", partial; "complete pooling", complete ])

let laws train heldOut =
    let training = Model()
    let mean = training.Parameter("mu", Normal(0., 5.))
    let spread = training.Parameter("tau", HalfNormal(5.))
    let law (se: float array) =
        let error = Expr.Constant(System.ReadOnlySpan se)
        Normal(mean, Functions.Sqrt(spread * spread + error * error))
    training, law train, law heldOut

let rebuild (split: RefitSplit) =
    let training, fitLaw, predict = laws (split.Training errors) (split.HeldOut errors)
    split.Prepare(training, fitLaw, predict)

let validate (split: ValidationSplit) =
    let training, fitLaw, predict = laws (split.Training errors) (split.HeldOut errors)
    split.Prepare(training, fitLaw, predict)

let refitted = partial.RefitFlagged(NutsOptions 5UL, rebuild)
let byDistrict = model.CrossValidate("y", System.ReadOnlySpan district, NutsOptions 100UL, rebuild = validate)

// Start from draws made elsewhere.
let stan =
    [ "mu", [| firstChain; secondChain |]; "tau", [| firstTau; secondTau |] ]
    |> List.map ExternalVariable.FromChains
    |> ExternalDraws.Create

printfn $"{stan.Quantities.Summary()}"
```

The [original trial](bayesian-exploration-review.md#what-the-trials-showed) compiled both sessions against stand-ins
for the new types. That checked the calls. It could not verify the results.

## The design

### Choose quantities with ordinary code

ArviZ passes text such as `var_names=["theta"]`, `filter_vars="like"` and `coords={"school": "A"}` to every function. C#
has LINQ and F# has `Seq`, so one property is enough:

```csharp
IReadOnlyList<ElementDraws> DrawSet.Quantities { get; }
```

An `ElementDraws` is one number that varies across the draws, such as `theta[A]`. It has its variable, its position, the
name of its element and its draws. The proposed methods `Density`, `MonteCarloError` and `Autocorrelation` are
**new**. Each uses one quantity.

ArviZ also has a `group` argument that says whether to read the prior, the posterior or the predictions. Here the type
says so. Pass `PriorDraws`, `Posterior` or `Predictions`.

### Separate the numbers from the picture

Each figure draws the result of a public method, and has no calculation of its own. A caller can test the numbers, put
them in a report or draw them with another library.

| Namespace | Proposed responsibilities |
| --- | --- |
| `Axiotypic.Numerics.Statistics` | Density, empirical distribution, quantile dots, automatic bins, monotone calibration curve, survival curve and scores for predictive samples |
| `Axiotypic.Bayesian` | Summaries, sampler checks, predictive checks, rankings and refits |
| `Axiotypic.Bayesian.Plot`, **new** | Figures of the above |

Plot must not depend on Bayesian, as the [plotting plan](plotting-plan.md) says. The name follows the proposed
[`Axiotypic.Causal.Plot`](causal-modeling.md). A program that needs no figures does not load Plot, Drawing or
Typography.

### Keep the draws, the data and the model together

ArviZ puts the draws, the data and the log likelihoods in one container, because the model lives in another library.
Here the model holds the observed values and can calculate the rest. So `CheckPredictions`, `RefitFlagged` and
`CrossValidate` are methods of the model.

There is a cost. A saved file [does not hold the training data](saved-files.md). To check predictions after a reload,
declare the model again.

A `PredictiveCheck` holds the observed values beside the simulated ones.

- `Statistic` applies a function to the observed data and to each simulated data set.
- `Intervals` gives a predictive interval for each observation.
- `Pit` gives the PIT values. For counts, it picks a random point inside each step, so it takes a seed.

A posterior check uses the same data twice, to fit the model and to test it. That makes a model look better calibrated
than it is. [`LooPit`](../bayesian/src/Axiotypic.Bayesian/README.md#check-calibration-with-loo) reduces the problem. The
guide should lead readers from one to the other.

### Report problems in the result

`CheckSampling` checks retained draws after warm-up. Each finding identifies the diagnostic, quantity or chain,
value and limit, and suggests what to do next. `Unavailable` explains why a check could not run. `Passed` is true
only if every check ran and found no problem. A pass cannot prove that the sampler reached every region.

| Check | Default limit | Where it comes from |
| --- | --- | --- |
| Divergences | None allowed | ArviZ reports any |
| Trajectories that hit the depth limit | None allowed | ArviZ reports any |
| Rank R-hat | At most 1.01 | [Vehtari et al. 2021](https://doi.org/10.1214/20-BA1221), and the default of ArviZ |
| Bulk and tail ESS | At least 100 times the number of chains, so 400 for four | The default of ArviZ. The same paper asks for more than 400 in all, and advises four chains or more. |
| E-BFMI | At least 0.3 for each chain | The default of ArviZ |

A warning often means only that the run was too short. In a
[simulation](bayesian-exploration-review.md#how-often-the-limits-warn-about-a-good-sampler) of correct but slow chains
with a true ESS of 1,000, the R-hat of about 1 quantity in 100 passed the limit. So each finding says what to do next,
and for a high R-hat that starts with a longer run.

### Respect weights and the order of the draws

Two kinds of draws need care:

- **Weighted draws**, from an update with new data. ArviZ ignores the weights, and the export refuses these draws for
  that reason. Every new statistic must use the weights or refuse the draws, with a message that suggests `Resample`.
- **Draws selected by importance**, which have no time order. A trace, an autocorrelation and a rank comparison have no
  meaning for them, so those methods refuse them. The library already records which draws these are.

### Set options in the call

ArviZ reads defaults from global settings that any code can change. Here each method takes an options object, as
`NutsOptions` does. Two programs that make the same call get the same answer.

`SummaryOptions` holds the level and the kind of interval (central or shortest). The default level is 90%. ArviZ uses
89%. A proposed option would replace the mean and standard deviation with the median and median absolute deviation.

### Design for scripts

Python users often explore a model in a notebook. The usual .NET notebook is no longer an option. Polyglot Notebooks was
deprecated in March 2026, and its [engine is archived](https://github.com/dotnet/interactive). Design for F# scripts and
for C# apps in one file. That is why the summary must print well as text, and why a figure must take one line to save.

## Decisions

The first two were decided on 27 December 2026. The others are recommendations.

1. **Should `CheckSampling` have default limits?** [Decided](https://github.com/axiotypic/axiotypic-dotnet/issues/678).
   Yes, with the values above, visible in `SamplingCheckOptions`. People who need this method most are the least likely
   to know what limits to choose. There are two risks. A pass can look like proof, so the result says which checks ran.
   And a model with many quantities will often give a warning when nothing is wrong, so each finding gives the value and
   what to do next. The R-hat limit is 1.01 for now, because [Vehtari et al.
   2021](https://doi.org/10.1214/20-BA1221) recommend it and ArviZ uses it. The [funnel
   trial](https://github.com/axiotypic/axiotypic-dotnet/issues/666) does not show that a limit of 1.05 would miss a
   fault. All 20 fits that rarely or never reached one tail had an R-hat above 1.01, and 5 of them were at or below
   1.05. But each of those 5 also had an ESS below the limit, and a divergence or a trajectory at the depth limit. A
   [study](https://github.com/axiotypic/axiotypic-dotnet/issues/700) will look at false alarms and missed faults, to
   review the default or to give clearer guidance.

2. **May `fit.Summary()` return a new type?** [Decided](https://github.com/axiotypic/axiotypic-dotnet/issues/679). Yes.
   `SummaryTable` implements the previous return type, `IReadOnlyList<ElementSummary>`, so nearly all source code still
   works and the result prints as a table. Compiled callers must be rebuilt, so this is a [breaking
   change](versioning.md#version-numbers). The same applies to `VariableDraws.Summaries`. The alternative was a
   second method with a similar name, which would have left the unreadable one as the obvious choice.

3. **Is `Axiotypic.Bayesian.Plot` the right name?** Yes. It matches the name proposed for causal diagrams. It used to
   clash with a class named `Plot`, which is now [`Plots`](https://github.com/axiotypic/axiotypic-dotnet/issues/602).

4. **Should we calculate a Bayes factor?** Not at first. A Bayes factor compares how well two models predicted the data
   before seeing them. The method in ArviZ divides the posterior density at one point by the prior density there. The
   answer depends strongly on the width of the prior, even where the posterior hardly does. It is also wrong unless the
   priors of the two models [match in a particular way](https://doi.org/10.1111/bmsp.12150). `ModelRanking` answers the
   more common question, which model predicts better.

5. **Is the full range the right target?** Only as a map. The first release needs the summary, the sampler check, the
   predictive check, the ranking, and figures for ranks, forests, rankings, simulated data and PIT values. Use of those
   should decide what comes next. The on-request list is there so that nobody builds a function only because ArviZ has
   it.

## Sources

ArviZ uses the Apache 2.0 license and this repository uses MIT. Write each method from its paper, and use ArviZ to check
the numbers. If anyone does copy code, keep its notice.

| Topic | Source |
| --- | --- |
| R-hat, ESS and rank plots | [Vehtari et al. 2021](https://doi.org/10.1214/20-BA1221) |
| E-BFMI | [Betancourt 2016](https://arxiv.org/abs/1604.00695) |
| Bands for the ranks of several chains, and for independent PIT values | [Säilynoja et al. 2022](https://doi.org/10.1007/s11222-022-10090-6) |
| Tests of LOO-PIT values, which depend on each other | [Tesso et al. 2026](https://arxiv.org/abs/2603.02928) |
| Which predictive check suits which data | [Säilynoja et al. 2026](https://doi.org/10.54337/jovi.v1i1.11478) |
| Calibration curves | [Dimitriadis et al. 2021](https://doi.org/10.1073/pnas.2016191118) |
| Rootograms for counts | [Kleiber and Zeileis 2016](https://doi.org/10.1080/00031305.2016.1173590) |
| Quantile dots | [Kay et al. 2016](https://doi.org/10.1145/2858036.2858558) |
| Leave-one-out scores | [Vehtari et al. 2017](https://doi.org/10.1007/s11222-016-9696-4) and [2024](https://jmlr.org/papers/v25/19-556.html) |
| Stacking | [Yao et al. 2018](https://doi.org/10.1214/17-BA1091) |
| Limits of a comparison of many models | [McLatchie and Vehtari 2024](https://doi.org/10.1007/s11222-024-10442-4) |
| Repairing a score without a new fit | [Paananen et al. 2021](https://doi.org/10.1007/s11222-020-09982-2) |
| Predicting later values from earlier ones | [Bürkner et al. 2020](https://doi.org/10.1080/00949655.2020.1783262) |
| Scores for predictive samples | [Gneiting and Raftery 2007](https://doi.org/10.1198/016214506000001437), [Bolin and Wallin 2023](https://doi.org/10.1214/22-STS864) |
| R² for Bayesian regression | [Gelman et al. 2019](https://doi.org/10.1080/00031305.2018.1549100) |
| Nested R-hat | [Margossian et al. 2025](https://doi.org/10.1214/24-BA1453) |
