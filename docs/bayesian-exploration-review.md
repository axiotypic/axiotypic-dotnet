# How ArviZ compares with the .NET libraries

[ArviZ](https://www.arviz.org/) is the Python library that people use to check, summarize and plot Bayesian models. This
page records the comparison used to design the [proposal](bayesian-exploration.md) and the
[plan](bayesian-exploration-plan.md). The counts describe the [versions below](#what-we-compared). See the
[Bayesian guide](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) for the current API.

**Result.** ArviZ 1.4.0 has 59 functions for statistics and 38 for plots.

| | Statistics | Plots |
| --- | ---: | ---: |
| The .NET libraries have it | 13 | 0 |
| They have part of it | 6 | 0 |
| Add it. For a plot, the marks that it needs exist. | 24 | 24 |
| Add it, after Plot learns something new | | 13 |
| Add it when a user asks | 15 | 1 |
| Leave it out | 1 | 0 |
| **Total** | **59** | **38** |

The .NET versions compared have no figure made for a Bayesian model. But their Plot can draw the shapes that 24 of the 38
need.

## What we compared

| | Version |
| --- | --- |
| ArviZ | 1.4.0, with the packages `arviz-stats` and `arviz-plots` that it installs |
| .NET libraries | `Axiotypic.Statistics.Bayesian`, `Axiotypic.Numerics`, `Axiotypic.MachineLearning` and `Axiotypic.Plot` on the main branch |
| Date | 27 December 2026 |

1. **List the functions.** We took the public functions of the two ArviZ packages from the installed code, not from its
   website. Classes and helpers that arrange plots are listed [separately](#data-and-settings).
2. **Find the .NET counterpart.** For each function we looked for a public method that answers the same question. The
   name can differ. "Part of it" means that a caller must still write a calculation.
3. **Read how each plot draws.** The [groups of plots](#plots) come from the source of each function and its default
   options.
4. **Try the doubtful points.** The [trials](#what-the-trials-showed) ran code for those that could change the plan.

A script checked that the tables name each of the 97 functions exactly once, and that the counts add up.

## Statistics

"On request" means that the function is worth adding when a user needs it, and that the plan reserves no time for it.
The last column gives the task in the [plan](bayesian-exploration-plan.md). The plan no longer lists a finished task.

| Group | Number | ArviZ functions | In .NET | Task |
| --- | ---: | --- | --- | --- |
| **Available** | 13 | `mean`, `std`, `var`, `median`, `eti`, `rhat`, `bfmi`, `get_log_likelihood`, `loo`, `loo_i`, `loo_pit`, `psense`, `psense_summary` | `Summary`, `Quantile`, `Ebfmi`, `LogLikelihood`, `Loo`, `LooPit` and `Sensitivity`. The variance is the square of the standard deviation. | |
| **Extend** | 6 | `summary` | A summary that prints as a table, with options | 1.3 |
| | | `mcse`, `ess` | Add errors for a quantile, a probability, the median and the standard deviation, and the ESS that they need | 1.2 |
| | | `hdi` | `ShortestInterval` gives one interval. Add the version that can give several, for a posterior with more than one peak. | 2.4 |
| | | `compare` | `ModelComparison` takes two models. `ModelRanking` takes any number, with weights. | 4.1 |
| | | `reloo` | `RefitFlagged` | 4.2 |
| **Add** | 24 | `diagnose` | `CheckSampling` | 1.4 |
| | | `kde`, `mode` | Statistics. It has the most frequent value now, which suits whole numbers and not continuous draws. | 2.1 |
| | | `histogram`, `ecdf`, `qds`, `mad`, `iqr` | Statistics. It has the quantiles that `iqr` needs. | 2.2 |
| | | `text_ppc_pit`, `text_loo_pit` | A test that PIT values are spread evenly, with a result that prints as a sentence | 3.2 |
| | | `metrics`, `loo_metrics`, `loo_score`, `loo_expectations`, `bayesian_r2`, `residual_r2`, `loo_r2` | Methods on `PredictiveCheck` and on the LOO result. MachineLearning has the plain errors of point predictions. | 3.4 |
| | | `kaplan_meier`, `generate_survival_curves` | A survival curve in Statistics, applied to the observed and the simulated data | 3.5 |
| | | `loo_kfold` | `CrossValidate` | 4.3 |
| | | `lfo_cv`, `lfo_score` | `ValidateForecasts` | 4.4 |
| | | `loo_moment_match` | An option of `RefitFlagged` that repairs a score without a new fit where it can | 4.5 |
| | | `weight_predictions` | A mix of predictions by the weights of a `ModelRanking` | 4.1 |
| **On request** | 15 | `loo_subsample`, `update_subsample`, `loo_approximate_posterior`, `log_lik_nonfactorized` | For very large data, approximate fits and dependent outcomes | |
| | | `rhat_nested`, `thin`, `loo_influence`, `loo_resample` | For many short chains, and for a closer look at LOO | |
| | | `kde2d`, `histogram2d`, `hexbin`, `wasserstein`, `kl_divergence` | A scatter plot with see-through points covers most uses of the first three | |
| | | `ci_in_rope` | The share of an interval inside a region that counts as no effect. `fit["mu"].Probability(value => Math.Abs(value) < 0.1)` already answers a clearer question: how probable is that region? | |
| | | `bayes_factor` | See the [decisions](bayesian-exploration.md#decisions) | |
| **Leave out** | 1 | `get_function` | It finds a function by its name | |

## Plots

The groups depend on what Plot must learn first. A **mark** is a kind of shape that Plot can draw, such as points, a
line, bars or a rule across the panel.

| Group | Number | ArviZ functions | Task |
| --- | ---: | --- | --- |
| **Marks that Plot has** | 24 | `plot_rank`, `plot_forest`, `plot_compare`, `plot_ppc_dist`, `plot_ecdf_pit`, `plot_ppc_pit`, `plot_loo_pit` | 6.1 |
| | | `plot_trace`, `plot_energy`, `plot_khat`, `plot_dist`, `plot_prior_posterior`, `plot_ess`, `plot_ess_evolution`, `plot_mcse`, `plot_autocorr`, `plot_convergence_dist`, `plot_dgof`, `plot_ppc_tstat`, `plot_ppc_censored`, `plot_ppc_interval`, `plot_loo_interval`, `plot_parallel`, `plot_psense_quantities` | 6.2 |
| **A filled band between two curves** | 5 | `plot_ppc_pava`, `plot_ppc_pava_residuals`, `plot_loo_pava`, `plot_lm`, `plot_ridge` | 6.3 |
| **A square root scale** | 1 | `plot_ppc_rootogram` | 6.3 |
| **A grid of panels** | 7 | `plot_trace_dist`, `plot_rank_dist`, `plot_dgof_dist`, `plot_ppc_dist_pit`, `plot_pair`, `plot_pair_focus`, `plot_psense_dist` | 6.4 |
| **On request** | 1 | `plot_bf` | |

Two points explain why the first group is so large:

- **One line can hold many separate pieces.** Plot leaves a gap in a line at a missing value. So one line layer can draw
  steps, a set of intervals or 50 simulated curves.
- **ArviZ 1.4.0 draws no band around a rank or PIT curve.** It runs a test, and marks the points that depart most from
  an even spread. Points and lines are enough for that.

The group holds for one panel. ArviZ often draws one panel for each quantity, and that needs the grid.

`combine_plots`, `PlotCollection` and `PlotMatrix` arrange several plots, and the grid does that work. `add_lines` and
`add_bands` add a layer to a plot. `Panel.Add` already does that for any mark that Plot has.

## Data and settings

| ArviZ | In .NET |
| --- | --- |
| `from_dict`, `from_cmdstanpy`, `from_emcee`, `from_numpyro` and similar | `ExternalDraws.Create`, from arrays. Read the CSV files of Stan on request. |
| `from_netcdf`, `from_zarr` | None. Use the [saved format](saved-files.md) between .NET programs, and the ArviZ export for Python. |
| `dataset_to_dataframe`, `extract` | `ToDataFrame` on a table, and `Quantities` |
| `SamplingWrapper`, which lets ArviZ refit a model of another library | None. The model can refit itself. |
| Accessors, plotting backends, `rc_context`, example data and citations | None. They serve Python's data structures and its choice of plotting libraries. |

## What the trials showed

These ran in throwaway code on 27 December 2026, on Linux x64 with SDK 11.0.101. The code is not in the repository.

| Question | Result | What the plan does |
| --- | --- | --- |
| Do the proposed calls work in both languages? | Yes. The code of both sessions in the proposal compiled, against the current libraries plus empty stand-ins for the new types. | This checks names and types only. Each task must show its own example running. |
| Can F# pass a list to `ExternalDraws.Create`? | Not with `params ReadOnlySpan<T>` or `params T[]`. It can with `params IEnumerable<T>`, which C# also accepts as separate arguments. | 1.5 uses `params IEnumerable<T>`. |
| Do the proposed limits give false alarms? | [Often, when a correct sampler moves slowly](#how-often-the-limits-warn-about-a-good-sampler). | 1.4 says what to do about each finding, and starts with a longer run. |
| Does the ArviZ test of PIT values keep its stated rate? | Nearly. At a nominal 5%, it rejected 6% to 7% of samples that were spread evenly. Sizes were 20, 100 and 1,000, with 1,000 to 2,000 samples of each. | The exit test of stage 2 allows for a stated error. |
| Can the library leave out a row without help from the caller? | Yes, for one model. In the eight schools model, a small change left out each school in turn. All eight scores were within 0.008 of the same fits with the row removed by hand. Each used 4 chains of 2,000 draws. | 4.2 and 4.3 need no function from the caller, unlike `SamplingWrapper` in ArviZ. |
| Can today's marks draw steps, intervals and many curves? | Yes. We drew rank curves for four chains, an autocorrelation with its limits, a forest, vertical intervals, 50 densities, parallel lines and 40 survival curves. | The first figures wait for nothing in Plot. |
| Are those figures as good as they should be? | Not all. Fifty curves in one solid color hide each other. A forest of three intervals describes itself as "6 rows", because each end is a row. | 5.2 adds a range mark and 5.3 adds opacity. |
| Is SVG small enough? | Mostly. For 4 chains of 1,000 draws, a trace took 81 KB and rank curves 143 KB. A scatter of 4,000 points took 243 KB. Compression reduced the trace to 30 KB and the scatter to 39 KB. | Bitmaps do not hold up this work. |
| Can one web page hold several figures? | Not if the SVG text goes straight into the page. Four figures came out garbled, because their inner names repeat. Separate `img` elements were right. | 5.6 adds a prefix. |
| Does the package name cause trouble? | Not now. While Plot had a class named `Plot`, a file in the namespace `Axiotypic.Statistics.Bayesian.Reports` could not call it. The class is now `Plots`, and the same file compiles. | 6.1 can use the name. |

### How often the limits warn about a good sampler

A limit is useful only if a warning means something. We simulated chains that sample the right distribution but move
slowly, so that neighboring draws resemble each other. Each case has 1,500 quantities with 4 chains of 1,000 draws.
ArviZ calculated R-hat and both kinds of ESS. The limits were an R-hat of 1.01 and an ESS of 400.

| True ESS | R-hat above 1.01 | ESS below 400 | Either | Chance of a warning for 10 separate quantities |
| ---: | ---: | ---: | ---: | ---: |
| 4,000 | 0% | 0% | 0% | 0% |
| 1,333 | 0.1% | 0% | 0.1% | 1% |
| 1,000 | 1.1% | 0% | 1.1% | 11% |
| 706 | 6.0% | 0.1% | 6.0% | 46% |
| 444 | 32% | 18% | 41% | Over 99% |

R-hat gives most of these warnings, not the ESS. A run that only just passes the ESS limit will usually fail on R-hat.
In these cases the sampler was right and the run was too short. So the first advice for a high R-hat should be to run
longer, and to look for a fault if it stays high.

The last column assumes that the quantities vary separately. In a real model they often move together, and the chance is
then lower. The chains are also simpler than those of NUTS. Task 1.4 repeats the measurement with the .NET code.

## What this review does not show

- **Agreement of the numbers.** We compared what the functions do, not their results. The
  [reference values](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md) already compare the
  available ones. Each new one needs its own check.
- **What users need.** The tables say what ArviZ has. They do not say how often anyone uses it.
- **Refits of every model.** The trial used one model with a normal outcome. Counts, groups, censored values and
  Gaussian processes are not tried.
- **Every figure.** We drew one example of each kind of shape, and not all 24 figures.
- **Later versions.** ArviZ adds and renames functions. Repeat the first step before a guide says that it is complete.
