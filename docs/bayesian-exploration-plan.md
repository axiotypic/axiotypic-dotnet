# Building the exploration API

The [proposal](bayesian-exploration.md) shows the API in C# and F# and maps it to ArviZ. This page puts the work in
order, and gives each stage an exit test. Each task below is one pull request, except those marked large.

| Stage | Result | Works in | Waits for |
| --- | --- | --- | --- |
| [1](#stage-1-summaries-and-sampler-checks) | A readable summary, one check of the sampler, and draws from other software | `bayesian/` | Nothing |
| [2](#stage-2-shapes-of-a-distribution) | Density curves, empirical distributions and tests of even spread | `numerics/` | Nothing |
| [3](#stage-3-predictions-against-data) | Predictive checks, calibration and scores | `bayesian/`, `numerics/` | 1.1, and 2.3 for the tests |
| [4](#stage-4-compare-and-refit) | Rankings of several models, and refits without some rows | `bayesian/` | Nothing |
| [5](#stage-5-what-plot-and-drawing-must-add) | Bands, steps, ranges, see-through layers and a grid | `plot/`, `drawing/` | Nothing |
| [6](#stage-6-figures) | `Axiotypic.Bayesian.Plot` | `bayesian/` | Parts of 1 to 5 |
| [7](#stage-7-a-guide-from-arviz) | A guide for people who know ArviZ | `bayesian/` | The first release |

Stages 1 to 4 need no figures and can go out in any release. Stage 5 can run beside them, because it changes other
files. Sizes compare the tasks with each other, and are not measured in weeks. Small is a few types with a known
answer. Medium needs new numerical work or a new contract. Large should be split when someone takes it.

## The first release

Do these tasks first, in this order. Together they cover one full analysis: check the sampler, summarize, check the
predictions and compare the models.

1. Summaries: 1.1, 1.3 and 1.4.
2. Predictions and comparisons: 2.3, 3.1, 3.2 and 4.1.
3. Figures: 1.2, 2.1, 2.2, 5.1 to 5.3, 6.1 and 6.2. From 6.4, take only the densities of many simulations.

The first two groups are useful without the third. Review the rest of this plan when people have used them.

## Stage 1. Summaries and sampler checks

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 1.1 Quantities | `DrawSet.Quantities` and `DrawQuantity`, with the names of elements | Nothing | Small |
| 1.2 Monte Carlo errors | Standard errors and ESS for a quantile, a probability, the median and the standard deviation | Nothing | Medium |
| 1.3 Summary table | `SummaryTable` and `SummaryOptions`, as text and as a data frame. The median options need 1.2, and can follow it. | 1.1 | Medium |
| 1.4 Sampler check | `CheckSampling`, its options and its findings | 1.1 | Medium |
| 1.5 Draws from elsewhere | `ExternalDraws`, from arrays in chain order | 1.1 | Medium |

- The [replication plan](statistical-replication-plan.md#phase-4-broaden-the-supported-models) also needs 1.2. Do it
  once, for both.
- Imported NetMC draws and reloaded files can lack some records of the sampler. `CheckSampling` must list the checks
  that it could not run. It must not count them as passed.
- Measure how often `CheckSampling` gives a warning on independent draws, for 1, 100 and 1,000 quantities, and near the
  minimum ESS. Put the result in the guide. A limit that suits one quantity can give false alarms for many.

**Exit test.** The default columns equal those of today's `Summaries` to the last bit. New errors match ArviZ within a
recorded tolerance, and match the spread of repeated runs. Made-up draws trigger each problem: one shifted chain, one
chain that barely moves, one divergence and one undefined value. Independent normal chains trigger none. Weighted draws
give weighted results or a clear refusal. The same draws, copied through `ExternalDraws`, give the same table. C# and F#
print the same text in every culture.

## Stage 2. Shapes of a distribution

These go in `Axiotypic.Numerics.Statistics`, because they work on any sample.

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 2.1 Density curve | `KernelDensity`, with weights, a choice of bandwidth and limits such as zero for a standard deviation. The mode comes from its peak. | Nothing | Medium |
| 2.2 Simple shapes | Empirical distribution, quantile dots, automatic bins, median absolute deviation and interquartile range | Nothing | Small |
| 2.3 Even spread | A test that values are spread evenly between 0 and 1, and a band that holds the whole curve of a good sample with a chosen probability | Nothing | Medium |
| 2.4 Intervals in parts | The highest density region, which can have several parts | 2.1 | Small |

- A plain density estimate puts mass below zero for a standard deviation. That is the usual mistake to test for.
- ArviZ chooses its bandwidth with its own method. Compare the two only at a fixed bandwidth.
- 2.3 has two forms. One is for independent values. The other is for LOO-PIT values, which depend on each other. Do not
  use the first in place of the second.

**Exit test.** Each density has an area of 1 within a stated tolerance and puts no mass outside its limits. Densities of
normal, exponential and two-peaked samples come closer to the true curve as the sample grows. In 10,000 simulated
samples of each of several sizes, a 95% band holds the whole curve in 95% of them, within the error of the simulation.

## Stage 3. Predictions against data

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 3.1 Predictive check | `CheckPredictions` and `PredictiveCheck`: statistics, intervals and PIT values | 1.1 | Medium |
| 3.2 Tests of PIT values | A result that prints as a sentence, for predictions and for LOO | 2.3, 3.1 | Small |
| 3.3 Calibration curve | A curve that can only rise, for yes or no outcomes and for ordered ones, with a band | 3.1 | Medium |
| 3.4 Scores | Scores for predictive samples and R², in plain and leave-one-out forms, and expectations under LOO weights | 3.1 | Medium |
| 3.5 Censored times | A survival curve for the data and for each simulation | 3.1 | Small |

- `CheckPredictions` must work for every outcome that the model can simulate, and say why for one that it cannot.
- After a reload, the library cannot tell whether the model holds the same data as before, because a
  [saved file](saved-files.md) does not contain them. Say so in the guide.

**Exit test.** In a model with a known predictive distribution, the shares and intervals match the exact ones within
Monte Carlo error. A model with half the true spread fails the LOO test, and the right model passes it at the stated
rate over repeated data. The calibration curve matches `isoreg` in R. The score of a normal prediction approaches its
closed form.

## Stage 4. Compare and refit

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 4.1 Ranking | `ModelRanking` with stacking weights, and a mix of predictions by those weights | Nothing | Medium |
| 4.2 Refits | `RefitFlagged` and `CrossValidate` | Nothing | Large |
| 4.3 Later rows | Predict later rows from earlier ones, with a refit only when the approximation fails | 4.2 | Medium |
| 4.4 Repair without a refit | Shift and scale the draws for one row until its score is reliable | 4.2 | Medium |

- 4.1 must keep the checks of `ModelComparison`, which refuses scores from different data.
- A ranking of many models favors a lucky one. Say so in the output when the differences are small beside their standard
  errors.
- 4.2 refuses a model that uses `AddLogDensity`, because the library cannot tell which rows a custom term uses. It also
  refuses a Gaussian process outcome, which counts as one unit.
- Refits are slow, so take a cancellation token, report progress and give each fit its own random stream. Check each fit
  with `CheckSampling`, and report a refit that failed.
- For groups, offer the joint score of each group, to match `ByGroup`. The sum of the scores of its rows is a different
  quantity.

**Exit test.** Weights match ArviZ on the same scores. Under stacking, two copies of one model get the same total weight
as one copy, to the tolerance of the optimizer. In a normal model with an exact answer, refits match it within Monte
Carlo error. As many folds as rows gives the leave-one-out score. A held-out fit does not change when the held-out value
does.

## Stage 5. What Plot and Drawing must add

The [plotting plan](plotting-plan.md) already lists most of these as its next increments. The order here is what Bayesian
figures need. The counts are from the [proposal](bayesian-exploration.md#plots).

| Task | Work | ArviZ plots that need it | Size |
| --- | --- | ---: | --- |
| 5.1 Bands and steps | The area between two curves, and a line that moves in steps | 13 | Medium |
| 5.2 Ranges | An interval beside a category on either axis, and rectangles with categories on y | 4 | Small |
| 5.3 Layer style | Opacity, color and width of one layer | 2 | Small |
| 5.4 Grid | Several panels with shared axes and one legend | 7, and most figures of several quantities | Large |
| 5.5 Scales | A square root scale, and labels at chosen positions | 2 | Medium |
| 5.6 Names in SVG | A [prefix for the names](drawing.md#svg) inside a file, so that one page can hold several | None. Reports need it. | Small |

A bitmap is not on this list. The [trials](#what-the-trials-showed) found that SVG files of ordinary fits are small
enough. Very large scatter plots will need the bitmap work that is already planned.

**Exit test.** The rules of the [plotting implementation plan](plotting-implementation-plan.md#rules-for-every-pull-request)
apply. Each new mark has a table and a text summary, in both languages.

## Stage 6. Figures

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 6.1 First figures | The package, and the nine figures that today's marks can draw | 1.1, 1.2, 2.1, 3.1 and [the new name of the `Plot` class](https://github.com/axiotypic/axiotypic-dotnet/issues/602) | Medium |
| 6.2 Ranks, PIT values and ranges | Ten figures: ranks, PIT values and convergence, then forests, comparisons and intervals | 2.2, 3.2, 4.1, 5.1, 5.2 | Medium |
| 6.3 Other bands | Seven figures: calibration, autocorrelation, regression lines, prior sensitivity and censored times | 3.3, 3.5, 5.1 | Medium |
| 6.4 Many lines and areas | Densities of many simulations, parallel lines, ridges and rootograms. The first needs only 5.3. | 5.1, 5.3, 5.5 | Medium |
| 6.5 Several panels | Pairs, and the figures that put two views side by side | 5.4 | Medium |

- Put the project at `bayesian/src/Axiotypic.Bayesian.Plot`. Keep `IsPackable` at `false` until
  [Plot is released](https://github.com/axiotypic/axiotypic-dotnet/issues/134).
- Until 5.4, a figure of several quantities needs one file for each. A forest or a set of rank curves already fits
  several quantities in one panel.
- Refuse a trace, a rank figure or an autocorrelation of draws that importance selected. They have no time order.

**Exit test.** The table behind each figure equals the public statistic that it shows. Every figure appears in a gallery
in both languages, with a title and a text description. A program that uses only `Axiotypic.Bayesian` does not load
Plot.

## Stage 7. A guide from ArviZ

One small task. Turn the [coverage tables](bayesian-exploration.md#what-each-arviz-function-becomes) into a guide with
the call in Python, C# and F# side by side. List each place where the numbers differ on purpose. The
[export guide](../bayesian/arviz-export/README.md) already has such a list, for the statistics that exist now.

## How to check the numbers

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). Use three kinds of evidence
and do not rely on ArviZ alone, because it can be wrong or can choose another definition:

1. **Exact answers**, such as a normal model whose predictions have a closed form.
2. **Repeated simulation**, for anything that claims a rate, such as a 95% band or a standard error.
3. **ArviZ 1.4.0**, run by a locked script that writes JSON, as the
   [reference values](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md) of Bayesian do now. The .NET
   tests read the file and never run Python.

## What the trials showed

These ran in throwaway code on 27 December 2026, on Linux x64 with SDK 11.0.101. The code is not in the repository.

| Question | Result | What the plan does |
| --- | --- | --- |
| Do the proposed calls work in both languages? | Yes. The code of both sessions in the proposal compiled, against the current libraries plus empty stand-ins for the new types. | This checks names and types only. Each task must show its own example running. |
| Can F# pass a list to `ExternalDraws.Create`? | Not with `params ReadOnlySpan<T>` or `params T[]`. It can with `params IEnumerable<T>`, which C# also accepts as separate arguments. | 1.5 uses `params IEnumerable<T>`. |
| Can the library leave out a row without help from the caller? | Yes, for one model. In the eight schools model, a small change left out each school in turn. All eight scores were within 0.008 of the same fits with the row removed by hand. Each used 4 chains of 2,000 draws. | 4.2 needs no function from the caller, unlike `SamplingWrapper` in ArviZ. Other outcomes and group effects are not tried. |
| Is SVG small enough? | Mostly. For 4 chains of 1,000 draws, a trace took 81 KB, or 30 KB when compressed. A scatter of 4,000 points took 243 KB, or 39 KB. | Bitmaps do not hold up this work. |
| Are today's marks readable for four chains? | Partly. The figures were right, but the last chain covered the others. | 5.3 adds opacity. Prefer rank curves to traces in the guide. |
| Can today's marks draw a forest? | Only by a workaround. Points work with categories on y, but rectangles there fail with an error. | 5.2 adds a range mark. |
| Can one web page hold several figures? | Not if the SVG text goes straight into the page. Four figures came out garbled, because their inner names repeat. Separate `img` elements were right. | 5.6 adds a prefix. |
| Does the package name cause trouble? | Yes, while Plot has a class named `Plot`. A file with its `using` lines above `namespace Axiotypic.Bayesian.Reports` failed to compile. | 6.1 waits for the rename. |

## Risks

- **The range grows without users.** ArviZ will add more functions. The aim is the set of questions and not the list of
  names. Take a function from the on-request list only when someone describes a use.
- **A pass reads as proof.** Every result that can pass must name the checks that it ran and those that it skipped.
- **Two libraries give two numbers.** Some differences are deliberate. Record each one where a user will look, or people
  will report them as faults.
- **The public API grows quickly.** The stand-ins for the examples already have 20 public types. Record each in the
  [API baseline](../CONTRIBUTING.md#public-api-baselines), and question each one in review.
