# Exploring Bayesian models in C# and F#

**Proposal.** Let a C# or F# program answer the questions that [ArviZ](https://www.arviz.org/) answers for Python: did
the sampler work, what did the model learn, does it predict data like ours, and which model predicts best? The
[plan](bayesian-exploration-plan.md) divides the work into tasks. The types and methods marked **new** below do not
exist yet.

ArviZ 1.4.0 has 59 functions for statistics and 38 for plots, apart from its classes and helpers. Match its range of
questions and do not copy its functions one by one. Some answer the same question twice, some serve Python's data
structures, and a few give results that are easy to misread. The [coverage tables](#what-each-arviz-function-becomes)
account for every one.

- **Much of the calculation exists.** `Axiotypic.Bayesian` already has convergence checks, leave-one-out scores,
  calibration values and prior sensitivity. The largest gaps are a readable summary, a single check of the sampler,
  checks of predictions against data, comparisons of more than two models, and every figure.
- **The statistics need not wait for the figures.** Each picture shows numbers that a caller can also read. Those
  numbers belong in Numerics and Bayesian, which are published. Figures need Plot, which is not published yet.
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
| Probability integral transform (PIT) | The share of simulated values that are at or below the observed one. If the model fits, these shares spread evenly between 0 and 1. |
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
using Axiotypic.Plot.Svg;

double[] effects = [28, 8, -3, 7, -1, 1, 18, 12];
double[] errors = [15, 10, 16, 11, 9, 11, 10, 18];

var model = new Model();
var mu = model.Parameter("mu", new Normal(0, 5));
var tau = model.Parameter("tau", new HalfNormal(5));
var z = model.Parameter("z", new Normal(0, 1), new Dimension("school", ["A", "B", "C", "D", "E", "F", "G", "H"]));
var theta = model.Deterministic("theta", mu + tau * z);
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

var chosen = fit.Quantities.Where(q => q.Variable.Name is "mu" or "tau" or "theta");
Console.WriteLine(chosen.Summary());
```

`CheckSampling` and `Quantities` are **new**, and so is a summary that prints as a table. Today
`Console.WriteLine(fit.Summary()[0])` prints one line of 397 characters, with up to 16 digits for each number. The
same numbers should print like this. They come from a run of the model above with 4 chains of 1,000 draws:

```text
             mean     sd      5%     95%   mcse  ess bulk  ess tail   rhat
mu           4.43   3.17   -0.72    9.77   0.05      3754      2775  1.000
tau          3.29   2.47    0.27    8.04   0.05      1938      1776  1.001
theta[A]     5.86   4.95   -1.26   14.35   0.08      3679      3249  1.000
theta[B]     4.84   4.35   -2.20   11.90   0.07      4328      2947  1.001
theta[C]     4.10   4.89   -3.86   11.60   0.08      3593      3347  1.002
theta[D]     4.70   4.60   -2.65   12.15   0.07      4182      3124  1.001
theta[E]     3.65   4.40   -3.93   10.56   0.07      3972      2755  1.001
theta[F]     4.13   4.57   -3.33   11.40   0.07      3962      3206  1.000
theta[G]     6.21   4.79   -0.83   14.83   0.07      4212      3414  1.001
theta[H]     4.78   4.84   -2.81   12.46   0.08      3839      2773  1.000
```

### Look at the draws

```csharp
void Save(string path, Figure figure)
{
    using var file = File.Create(path);
    PlotSvg.Write(figure, file);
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
Console.WriteLine($"Observed {largest.Observed}. Share of simulations at or above it: {largest.UpperTail:P0}.");

Save("predictions.svg", BayesPlots.Densities(after));
```

`CheckPredictions` is **new**. The model already holds the observed values, so the caller does not supply them again.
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

var refitted = model.RefitFlagged(partial, new NutsOptions(5));
var byDistrict = model.CrossValidate("y", folds: district, new NutsOptions(6));
```

Here `pooled` and `pooledFit` are a second model of the same data, and `district` has a number for the district of each
school. `ModelRanking`, `RefitFlagged` and `CrossValidate` are **new**. `RefitFlagged` fits the model again without each
observation whose approximate score has a warning. `CrossValidate` leaves out all rows with the same number together, so
it needs no type for the folds. Learning [already has one](machine-learning-api.md), and Bayesian does not depend on
Learning.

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

F# uses the same types, and starts here from the same `model`, `fit` and second model. The Bayesian and Plot modules that
exist today cover the pipelines, so this needs no new F# package.

```fsharp
open System.IO
open System.Numerics.Tensors
open Axiotypic.Bayesian
open Axiotypic.Bayesian.Plot
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let save path (figure: Figure) =
    use file = File.Create path
    PlotSvg.Write(figure, file)

let named names (draws: DrawSet) =
    draws.Quantities |> Seq.filter (fun q -> List.contains q.Variable.Name names)

// Check the sampler and summarize.
match fit.CheckSampling() with
| check when check.Passed -> printfn "No problem found"
| check -> check.Findings |> Seq.iter (printfn "%O")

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
printfn $"Observed {largest.Observed}. Share of simulations at or above it: {largest.UpperTail:P0}."
after |> BayesPlots.Densities |> save "predictions.svg"

// Compare models.
let partial = model.LogLikelihood(fit, "y").Loo()
let complete = pooled.LogLikelihood(pooledFit, "y").Loo()

let ranking =
    ModelRanking.Create(dict [ "partial pooling", partial; "complete pooling", complete ])

let refitted = model.RefitFlagged(partial, NutsOptions 5UL)
let byDistrict = model.CrossValidate("y", district, NutsOptions 6UL)

// Start from draws made elsewhere.
let stan =
    [ "mu", [| firstChain; secondChain |]; "tau", [| firstTau; secondTau |] ]
    |> List.map ExternalVariable.FromChains
    |> ExternalDraws.Create

printfn $"{stan.Quantities.Summary()}"
```

Both sessions [compile against stand-ins](bayesian-exploration-plan.md#what-the-trials-showed) for the new types. That
checks the calls and not the results.

## The design

### Choose quantities with ordinary code

ArviZ passes text such as `var_names=["theta"]`, `filter_vars="like"` and `coords={"school": "A"}` to every function.
C# has LINQ and F# has `Seq`, so one **new** property is enough:

```csharp
IReadOnlyList<DrawQuantity> DrawSet.Quantities { get; }
```

A `DrawQuantity` is one number that varies across the draws, such as `theta[A]`. It has its variable, its position, the
name of its element and its draws. It also has the statistics that need one quantity: `Density`, `MonteCarloError` and
`Autocorrelation`. Every table and figure takes a sequence of quantities.

ArviZ also has a `group` argument that says whether to read the prior, the posterior or the predictions. Here the type
says so. Pass `PriorDraws`, `Posterior` or `Predictions`.

### Separate the numbers from the picture

Each figure draws the result of a public method, and has no calculation of its own. A caller can test the numbers, put
them in a report or draw them with another library.

| Where | What | Package published |
| --- | --- | --- |
| `Axiotypic.Numerics.Statistics` | Statistics of any sample: density, empirical distribution, quantile dots, automatic bins, monotone calibration curve, survival curve and scores for predictive samples | Yes |
| `Axiotypic.Bayesian` | Everything that needs chains, a model or a posterior: summaries, sampler checks, predictive checks, rankings and refits | Yes |
| `Axiotypic.Bayesian.Plot`, **new** | Figures of the above | After Plot |

Plot must not depend on Bayesian, as the [plotting plan](plotting-plan.md) says. The name follows the proposed
[`Axiotypic.Causal.Plot`](causal-modeling.md). A program that needs no figures does not load Plot, Drawing or
Typography.

### Keep the draws, the data and the model together

ArviZ puts the draws, the data and the log likelihoods in one container, because the model lives in another library.
Here the model holds the observed values and can calculate the rest. So `CheckPredictions`, `RefitFlagged` and
`CrossValidate` are methods of the model.

There is a cost. A saved file [does not hold the training data](saved-files.md). To check predictions after a reload,
declare the model again.

A **new** `PredictiveCheck` holds the observed values beside the simulated ones, and offers:

- `Statistic`, which applies any function to the observed data and to each simulated data set;
- `Intervals`, which gives a predictive interval for each observation;
- `Pit`, which gives the PIT values. For counts, it picks a random point inside each step, so it takes a seed.

A posterior check uses the same data twice, to fit the model and to test it. That makes a model look better calibrated
than it is. [`LooPit`](../bayesian/src/Axiotypic.Bayesian/README.md#check-calibration-with-loo) reduces the problem. The
guide should lead readers from one to the other.

### Report problems in the result

`CheckSampling` returns findings, and does not throw or write to the console. Each finding has the problem, the quantity
or chain, the value and the limit that it crossed. The result also lists any check that it could not run. A pass means
that every check ran and found nothing. It does not prove that the sampler reached every region, and the guide should
say so.

| Check | Proposed limit | Where it comes from |
| --- | --- | --- |
| Divergences | None allowed | ArviZ reports any |
| Trajectories that hit the depth limit | None allowed | ArviZ reports any |
| Rank R-hat | At most 1.01 | [Vehtari et al. 2021](https://doi.org/10.1214/20-BA1221), and the default of ArviZ |
| Bulk and tail ESS | At least 100 for each chain, so 400 for four | The default of ArviZ. The same paper asks for more than 400 in all, and advises four chains or more. |
| E-BFMI | At least 0.3 for each chain | The default of ArviZ |

The Bayesian guide says today that E-BFMI has no limit and gives no warning. A limit there is a change of policy, so it
is one of the [decisions](#decisions) below.

### Respect weights and the order of the draws

Two kinds of draws need care:

- **Weighted draws**, from an update with new data. ArviZ ignores the weights, and the export refuses these draws for
  that reason. Every new statistic must use the weights or refuse the draws, with a message that suggests `Resample`.
- **Draws selected by importance**, which have no time order. A trace, an autocorrelation and a rank comparison have no
  meaning for them, so those methods refuse them. The library already records which draws these are.

### Set options in the call

ArviZ reads defaults from global settings that any code can change. Here each method takes an options object, as
`NutsOptions` does. Two programs that make the same call get the same answer.

`SummaryOptions` holds the level, the kind of interval (central or shortest) and whether to report the median and the
median absolute deviation instead of the mean and standard deviation. The default level stays at 90%. ArviZ uses 89%.

### Design for scripts

Python users often explore a model in a notebook. The usual .NET notebook is no longer an option. Polyglot Notebooks was
deprecated in March 2026, and its [engine is archived](https://github.com/dotnet/interactive). Design for F# scripts and
for C# apps in one file. That is why the summary must print well as text, and why a figure must take one line to save.

## What each ArviZ function becomes

The counts come from the public functions of ArviZ 1.4.0. "On request" means that the function is worth adding when a
user needs it, and the plan reserves no time for it.

### Statistics

| Group | Number | ArviZ functions | In .NET |
| --- | ---: | --- | --- |
| **Available** | 13 | `mean`, `std`, `var`, `median`, `eti`, `rhat`, `bfmi`, `get_log_likelihood`, `loo`, `loo_i`, `loo_pit`, `psense`, `psense_summary` | `Summary`, `Quantile`, `Ebfmi`, `LogLikelihood`, `Loo`, `LooPit` and `Sensitivity`. The variance is the square of the standard deviation. |
| **Extend** | 6 | `summary` | The table above, with options |
| | | `mcse`, `ess` | Add errors for a quantile, a probability, the median and the standard deviation, and the ESS that they need. Share this with the [replication plan](statistical-replication-plan.md#phase-4-broaden-the-supported-models). |
| | | `hdi` | `ShortestInterval` gives one interval. Add the version that can give several, for a posterior with more than one peak. |
| | | `compare` | `ModelRanking`, for any number of models, with weights |
| | | `reloo` | `RefitFlagged`. Today the caller refits and passes the scores to `WithExactRefits`. |
| **Add** | 24 | `diagnose` | `CheckSampling` |
| | | `kde`, `histogram`, `ecdf`, `qds`, `mode`, `mad`, `iqr` | Numerics |
| | | `text_ppc_pit`, `text_loo_pit` | A test that PIT values are spread evenly, with a result that prints as a sentence |
| | | `metrics`, `loo_metrics`, `loo_score`, `loo_expectations`, `bayesian_r2`, `residual_r2`, `loo_r2` | Methods on `PredictiveCheck` and on the LOO result. Learning has the plain errors of point predictions. |
| | | `kaplan_meier`, `generate_survival_curves` | A survival curve in Numerics, applied to the observed and the simulated data |
| | | `loo_kfold`, `lfo_cv`, `lfo_score` | `CrossValidate`, and a method that predicts later rows from earlier ones |
| | | `loo_moment_match` | An option of `RefitFlagged` that repairs a score without a new fit where it can |
| | | `weight_predictions` | A mix of predictions by the weights of a `ModelRanking` |
| **On request** | 15 | `loo_subsample`, `update_subsample`, `loo_approximate_posterior`, `log_lik_nonfactorized` | For very large data, approximate fits and dependent outcomes |
| | | `rhat_nested`, `thin`, `loo_influence`, `loo_resample` | For many short chains, and for a closer look at LOO |
| | | `kde2d`, `histogram2d`, `hexbin`, `wasserstein`, `kl_divergence` | A scatter plot with see-through points covers most uses of the first three |
| | | `ci_in_rope` | The share of an interval inside a region that counts as no effect. `fit["mu"].Probability(value => Math.Abs(value) < 0.1)` already answers a clearer question: how probable is that region? |
| | | `bayes_factor` | See the [decisions](#decisions) |
| **Leave out** | 1 | `get_function` | It finds a function by its name |

### Plots

The groups depend on what Plot must learn to draw first.

| Group | Number | ArviZ functions |
| --- | ---: | --- |
| **Marks that Plot has**, for one quantity in each figure | 9 | `plot_trace`, `plot_energy`, `plot_khat`, `plot_dist`, `plot_prior_posterior`, `plot_ess`, `plot_ess_evolution`, `plot_mcse`, `plot_ppc_tstat` |
| **Steps and bands** | 13 | `plot_rank`, `plot_ecdf_pit`, `plot_ppc_pit`, `plot_loo_pit`, `plot_dgof`, `plot_convergence_dist`, `plot_autocorr`, `plot_ppc_pava`, `plot_ppc_pava_residuals`, `plot_loo_pava`, `plot_lm`, `plot_psense_quantities`, `plot_ppc_censored` |
| **Ranges beside a list of names** | 4 | `plot_forest`, `plot_compare`, `plot_ppc_interval`, `plot_loo_interval` |
| **See-through lines, filled areas and a square root scale** | 4 | `plot_ppc_dist`, `plot_parallel`, `plot_ridge`, `plot_ppc_rootogram` |
| **A grid of panels** | 7 | `plot_trace_dist`, `plot_rank_dist`, `plot_dgof_dist`, `plot_ppc_dist_pit`, `plot_pair`, `plot_pair_focus`, `plot_psense_dist` |
| **On request** | 1 | `plot_bf` |

`combine_plots`, `PlotCollection` and `PlotMatrix` arrange several plots, and the grid does that work. `add_lines` and
`add_bands` add a layer to a plot. `Panel.Add` already does that for any mark that Plot has.

### Data and settings

| ArviZ | In .NET |
| --- | --- |
| `from_dict`, `from_cmdstanpy`, `from_emcee`, `from_numpyro` and similar | `ExternalDraws.Create`, from arrays. Read the CSV files of Stan on request. |
| `from_netcdf`, `from_zarr` | None. Use the [saved format](saved-files.md) between .NET programs, and the ArviZ export for Python. |
| `dataset_to_dataframe`, `extract` | `ToDataFrame` on a table, and `Quantities` |
| `SamplingWrapper`, which lets ArviZ refit a model of another library | None. The model can refit itself. |
| Accessors, plotting backends, `rc_context`, example data and citations | None. They serve Python's data structures and its choice of plotting libraries. |

## Decisions

Each one has a recommendation. The first three hold up work.

1. **Should `CheckSampling` have default limits?** Yes, with the values above, visible in `SamplingCheckOptions`. People
   who need this method most are the least likely to know what limits to choose. The risk is that a pass looks like
   proof, so the result says which checks ran.

2. **May `fit.Summary()` return a new type?** It returns `IReadOnlyList<ElementSummary>` today. A `SummaryTable` that
   implements the same interface keeps nearly all source code working, and prints as a table. Compiled callers must be
   rebuilt, so this is a [breaking change](versioning.md#version-numbers). The alternative is a second method with a
   similar name, which would leave the unreadable one as the obvious choice.

3. **Is `Axiotypic.Bayesian.Plot` the right name?** Yes, if [the rename of the `Plot`
   class](https://github.com/axiotypic/axiotypic-dotnet/issues/602) comes first. In a trial, a file in the namespace
   `Axiotypic.Bayesian.Reports` could not call `Plot.Points`, because the compiler read `Plot` as the new namespace.

4. **Should we calculate a Bayes factor?** Not at first. A Bayes factor compares how well two models predicted the data
   before seeing them. The method in ArviZ divides the posterior density at one point by the prior density there. The
   answer depends strongly on the width of the prior, even where the posterior hardly does. It is also wrong unless the
   priors of the two models [match in a particular way](https://doi.org/10.1111/bmsp.12150). `ModelRanking` answers the
   more common question, which model predicts better.

5. **Is the full range the right target?** Only as a map. The first release needs the summary, the sampler check, the
   predictive check, the ranking, and figures for ranks, forests, simulated data and PIT values. Use of those should
   decide what comes next. The on-request list is there so that nobody builds a function only because ArviZ has it.

## Sources

ArviZ uses the Apache 2.0 license and this repository uses MIT. Write each method from its paper, and use ArviZ to check
the numbers. If anyone does copy code, keep its notice.

| Topic | Source |
| --- | --- |
| R-hat, ESS and rank plots | [Vehtari et al. 2021](https://doi.org/10.1214/20-BA1221) |
| E-BFMI | [Betancourt 2016](https://arxiv.org/abs/1604.00695) |
| Bands for ranks and PIT values | [Säilynoja et al. 2022](https://doi.org/10.1007/s11222-022-10090-6) |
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
