# Building the exploration API

The [proposal](bayesian-exploration.md) shows the API in C# and F#, and the [review](bayesian-exploration-review.md)
maps it to ArviZ. This page puts the work in order, and gives each stage an exit test. The [tracking
issue](https://github.com/axiotypic/axiotypic-dotnet/issues/677) holds the tasks that are ready to start.

| Stage | Result | Works in | Waits for |
| --- | --- | --- | --- |
| [1](#stage-1-summaries-and-sampler-checks) | A readable summary, one check of the sampler, and draws from other software | `bayesian/` | Nothing |
| [2](#stage-2-shapes-of-a-distribution) | Density curves, empirical distributions and tests of even spread | `numerics/` | Nothing |
| [3](#stage-3-predictions-against-data) | Predictive checks, calibration and scores | `bayesian/`, `numerics/` | 1.1, and 2.3 for the tests |
| [4](#stage-4-compare-and-refit) | Rankings of several models, and refits without some rows | `bayesian/` | Nothing |
| [5](#stage-5-what-plot-and-drawing-must-add) | Bands, ranges, see-through layers and a grid | `plot/`, `drawing/` | Nothing |
| [6](#stage-6-figures) | `Axiotypic.Bayesian.Plot` | `bayesian/` | Parts of 1 to 4 for the first figures, and of 5 for the rest |
| [7](#stage-7-a-guide-from-arviz) | A guide for people who know ArviZ | `bayesian/` | The first release |

Stages 1 to 4 need no figures and can go out in any release. Sizes are those of the
[workplan](https://github.com/axiotypic/axiotypic-dotnet/issues/32). S is one pull request and M is two to four. Divide
anything larger before someone takes it.

## The first release

Do these tasks first, in this order. Together they cover one full analysis: check the sampler, summarize, check the
predictions and compare the models.

1. Summaries: 1.1, 1.3 and 1.4.
2. Predictions and comparisons: 2.3, 3.1, 3.2 and 4.1.
3. Figures: 2.1, 2.2 and 6.1.

The first two groups are useful without the third. Plot can already draw what 6.1 needs, so stage 5 is not part of this
release. Review the rest of the plan when people have used the first release.

The [workflow plan](bayesian-workflow-plan.md#order-and-size) proposes follow-ups 1.6, 3.6, 3.7, 4.6, 4.7 and 6.5.
The [batch examples](bayesian-workflow-plan.md#start-with-two-label-assignments) exercise the questions with existing
calls. Use them to review each addition. The first release keeps its scope and has no dependency on run records.

Most of these tasks change `bayesian/src/Axiotypic.Bayesian`. Only one of those should be open at a time, unless the
people who take them agree on the files. The tasks of stage 2 change `numerics/`, so they can run beside them.

## Stage 1. Summaries and sampler checks

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 1.1 Quantities | `DrawSet.Quantities` and `ElementDraws`, with the names of elements | Nothing | S |
| 1.2 Monte Carlo errors | Standard errors and ESS for a quantile, a probability, the median and the standard deviation | Nothing | M |
| 1.3 Summary table | `SummaryTable` and `SummaryOptions`, as text and as a data frame. The median options need 1.2, and can follow it. | 1.1 | M |
| 1.4 Sampler check | `CheckSampling`, its options and its findings | 1.1 | M |
| 1.5 Draws from elsewhere | `ExternalDraws`, from arrays in chain order | 1.1 | M |
| 1.6 Predictions by chain | [Pair a calculation or expected response with transition diagnostics](bayesian-workflow-plan.md#relate-the-sampler-to-the-question) | 1.1, 1.4 | M |

- The [replication plan](statistical-replication-plan.md#phase-4-broaden-the-supported-models) also needs 1.2. Do it
  once, for both.
- For 1.6 check posterior identity and draw order before joining. A trace must identify the actual transition and
  keep warm-up separate. Sampling diagnostics and the precision of a reported quantity answer different questions.
- Imported NetMC draws and reloaded files can lack some records of the sampler. `CheckSampling` must list the checks
  that it could not run. It must not count them as passed.
- A limit that suits one quantity can give [false alarms for
  many](bayesian-exploration-review.md#how-often-the-limits-warn-about-a-good-sampler). Measure how often
  `CheckSampling` warns about good chains, for 1, 100 and 1,000 quantities, from independent draws down to the minimum
  ESS. Put the result in the guide.

**Exit test.** The default columns equal those of today's `Summaries` to the last bit. New errors match ArviZ within a
recorded tolerance, and match the spread of repeated runs. Made-up draws trigger each problem: one shifted chain, one
chain that barely moves, one divergence and one undefined value. Independent normal chains trigger none. Weighted draws
give weighted results or a clear refusal. The same draws, copied through `ExternalDraws`, give the same table. C# and F#
print the same text in every culture.

## Stage 2. Shapes of a distribution

These go in `Axiotypic.Numerics.Statistics`, because they work on any sample.

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 2.1 Density curve | `KernelDensity`, with weights, a choice of bandwidth and limits such as zero for a standard deviation. The mode comes from its peak. | Nothing | M |
| 2.2 Simple shapes | Empirical distribution, quantile dots, automatic bins, median absolute deviation and interquartile range | Nothing | S |
| 2.3 Even spread | A test that PIT values are spread evenly between 0 and 1, and a band for the ranks of several chains | Nothing | M |
| 2.4 Intervals in parts | The highest density region, which can have several parts | 2.1 | S |

- A plain density estimate puts mass below zero for a standard deviation. That is the usual mistake to test for.
- ArviZ chooses its bandwidth with its own method. Compare the two only at a fixed bandwidth. Its `mode` uses a
  different method from the peak of a density, so expect a different value.
- 2.3 has two parts, because one method does not serve both uses. LOO-PIT values depend on each other, and [Tesso et al.
  2026](https://arxiv.org/abs/2603.02928) give a test that allows for it. The test also says how much each value
  contributes. That paper does not cover the ranks of several chains. For those, [Säilynoja et al.
  2022](https://doi.org/10.1007/s11222-022-10090-6) give a band that holds all the curves of good chains with a chosen
  probability. ArviZ uses another test for ranks, and we found no paper that describes it.

**Exit test.** Each density has an area of 1 within a stated tolerance and puts no mass outside its limits. Densities of
normal, exponential and two-peaked samples come closer to the true curve as the sample grows. In 10,000 simulated
samples of each of several sizes, a 95% band for ranks holds every curve in 95% of them, within the error of the
simulation. The test of PIT values is approximate. State the largest error allowed in its rate before the work starts.
The version in ArviZ rejected [6% to 7% of good samples](bayesian-exploration-review.md#what-the-trials-showed) at a
nominal 5%.

## Stage 3. Predictions against data

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 3.1 Predictive check | `CheckPredictions` and `PredictiveCheck`: statistics, intervals and PIT values | 1.1 | M |
| 3.2 Tests of PIT values | A result that prints as a sentence, for predictions and for LOO | 2.3, 3.1 | S |
| 3.3 Calibration curve | A curve that can only rise, for yes or no outcomes and for ordered ones, with a band | 3.1 | M |
| 3.4 Scores | Scores for predictive samples and R², in plain and leave-one-out forms, and expectations under LOO weights | 3.1 | M |
| 3.5 Censored times | A survival curve for the data and for each simulation | 3.1 | S |
| 3.6 Grouped checks | [Validate labels, then compare a statistic within and across groups](bayesian-workflow-plan.md#check-the-same-statistic-across-fits) | 3.1 and the batch examples | M |
| 3.7 Statistics only | Reduce each replicated dataset as it is generated | 3.6 and evidence of excessive memory use | M |

- `CheckPredictions` must work for every outcome that the model can simulate, and say why for one that it cannot.
- A label used to check the predictions may be absent from the model. For 3.6 use the ordered row keys also needed
  by 4.6. Test the joint difference on weighted draws and the refusal of misaligned labels among tied counts.
- For 3.7 reproduce the same statistics, including ties, as the full simulation at the same seed. Keep the ordinary
  path for checks needing all response draws.
- After a reload, the library cannot tell whether the model holds the same data as before, because a [saved
  file](saved-files.md) does not contain them. Say so in the guide.

**Exit test.** In a model with a known predictive distribution, the shares and intervals match the exact ones within
Monte Carlo error. A model with half the true spread fails the LOO test, and the right model passes it at the stated
rate over repeated data. The calibration curve matches `isoreg` in R. The score of a normal prediction approaches its
closed form.

## Stage 4. Compare and refit

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 4.1 Ranking | `ModelRanking` with stacking weights, and a mix of predictions by those weights | Nothing | M |
| 4.2 Refits of flagged rows | `RefitFlagged`, and the step inside the library that leaves out a row | 1.4 for checking refits | M |
| 4.3 Refits by group | `CrossValidate`, which leaves out all rows with the same number | 4.2 | M |
| 4.4 Later rows | Predict later rows from earlier ones, with a refit only when the approximation fails | 4.3 | M |
| 4.5 Repair without a refit | Shift and scale the draws for one row until its score is reliable | 4.2 | M |
| 4.6 Paired scores by unit | [Carry row keys through scoring and show where two models differ](bayesian-workflow-plan.md#explain-a-predictive-comparison) | Existing `ModelComparison` and the batch examples. Only the ranking view needs 4.1. | M |
| 4.7 Influence | [Refit selected units and show the change in a named quantity](bayesian-workflow-plan.md#measure-influence-by-refitting) | 4.2, 4.6. Group and time extensions need 4.3 and 4.4 respectively. | M |

- 4.1 must keep the checks of `ModelComparison`, which refuses scores from different data.
- A ranking of many models favors a lucky one. Say so in the output when the differences are small beside their standard
  errors.
- 4.2 and 4.3 refuse a model that uses `AddLogDensity`, because the library cannot tell which rows a custom term uses.
  They also refuse a Gaussian process outcome, which counts as one unit.
- Refits are slow, so take a cancellation token, report progress and give each fit its own random stream. Check each fit
  with `CheckSampling`, and report a refit that failed.
- For groups, offer the joint score of each group, to match `ByGroup`. The sum of the scores of its rows is a different
  quantity.
- Keep 4.6 usable without a study plan. For a verified comparison, share its identity checks with the
  [replication adapter](statistical-replication-plan.md#phase-3-ship-the-independent-replication-workflow). Test a
  change of predictors on the same rows and a swap of tied rows with different keys.
- For 4.7 exercise both a flagged and an unflagged unit. Preserve original warnings and report failed refits. A
  corrected log score alone supplies neither a new percentile nor a new estimate of the quantity.

**Exit test.** Weights match ArviZ on the same scores. Under stacking, two copies of one model get the same total weight
as one copy, to the tolerance of the optimizer. In a normal model with an exact answer, refits match it within Monte
Carlo error. As many folds as rows gives the leave-one-out score. A held-out fit does not change when the held-out value
does.

## Stage 5. What Plot and Drawing must add

The [plotting plan](plotting-plan.md) already lists most of these as its next increments. None of them holds up the
first figures. The counts are from the [review](bayesian-exploration-review.md#plots).

| Task | Work | ArviZ plots that need it | Size |
| --- | --- | ---: | --- |
| 5.1 Filled band | The area between two curves | 5 | M |
| 5.2 Range mark | An interval beside a category or a number, with its two ends in one row | None. It improves the text and the table of 4. | S |
| 5.3 Layer style | Opacity, color and width of one layer | None. It improves figures with many curves or points. | S |
| 5.4 Grid | Several panels with shared axes and one legend | 7, and most figures of several quantities | Larger than M |
| 5.5 Square root scale | A scale for counts | 1 | S |
| 5.6 Names in SVG | A [prefix for the names](drawing.md#svg) inside a file, so that one page can hold several | None. Reports need it. | S |

A bitmap is not on this list. The [trials](bayesian-exploration-review.md#what-the-trials-showed) found that SVG files
of ordinary fits are small enough. Very large scatter plots will need the bitmap work that is already planned.

**Exit test.** The rules of the [plotting implementation
plan](plotting-implementation-plan.md#rules-for-every-pull-request) apply. Each new mark has a table and a text summary,
in both languages.

## Stage 6. Figures

| Task | Work | Waits for | Size |
| --- | --- | --- | --- |
| 6.1 First figures | The package, with figures of ranks, forests, rankings, simulated data and PIT values. They match 7 ArviZ plots. | 1.1, 2.1, 2.2, 2.3, 3.1, 3.2 and 4.1 | M |
| 6.2 Other figures of one panel | The other 17 that today's marks can draw | 6.1, 1.2 and 3.5 | M |
| 6.3 Bands and counts | Calibration curves, regression lines, ridges and rootograms, for 6 ArviZ plots | 6.1, 3.3, 5.1, 5.5 | M |
| 6.4 Several panels | Pairs, and the figures that put two views side by side, for 7 ArviZ plots | 6.2, 5.4 | M |
| 6.5 Compare fits | [Score differences by predictor and expected responses by chain](bayesian-workflow-plan.md#draw-the-public-results) | 6.1 and either 4.6 for scores or 1.6 for chains | S each |

- Put the project at `bayesian/src/Axiotypic.Bayesian.Plot`. Keep `IsPackable` at `false` until [Plot is
  released](https://github.com/axiotypic/axiotypic-dotnet/issues/134).
- Draw an interval or a step curve as one line with a gap between its pieces, until 5.2 adds a mark for ranges. Write
  the text description by hand, because the automatic one counts the ends of the intervals.
- Until 5.4, a figure of several quantities needs one file for each. A forest or a set of rank curves already fits
  several quantities in one panel.
- Use 6.2 for the statistic in 3.6. The two figures in 6.5 can ship separately. Check the signed differences when
  the model order is reversed and the markers when a transition diverges.
- Refuse a trace, a rank figure or an autocorrelation of draws that importance selected. They have no time order.

**Exit test.** The values in each figure equal the public statistic that it shows. Every figure appears in a gallery in
both languages, with a title and a text description. A program that uses only `Axiotypic.Bayesian` does not load Plot.

## Stage 7. A guide from ArviZ

One task of size S. Turn the [coverage tables](bayesian-exploration-review.md#statistics) into a guide with the call in
Python, C# and F# side by side. List each place where the numbers differ on purpose. The [export
guide](../bayesian/arviz-export/README.md) already has such a list, for the statistics that exist now.

## How to check the numbers

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). Use three kinds of evidence
and do not rely on ArviZ alone, because it can be wrong or can choose another definition:

1. **Exact answers**, such as a normal model whose predictions have a closed form.
2. **Repeated simulation**, for anything that claims a rate, such as a 95% band or a standard error.
3. **ArviZ 1.4.0**, run by a locked script that writes JSON, as the [reference
   values](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md) of Bayesian do now. The .NET tests read
   the file and never run Python.

## Risks

- **The range grows without users.** ArviZ will add more functions. The aim is the set of questions and not the list of
  names. Take a function from the on-request list only when someone describes a use.
- **A pass reads as proof.** Every result that can pass must name the checks that it ran and those that it skipped.
- **Two libraries give two numbers.** Some differences are deliberate. Record each one where a user will look, or people
  will report them as faults.
- **The public API grows quickly.** The stand-ins for the examples already have 20 public types. Record each in the [API
  baseline](../CONTRIBUTING.md#public-api-baselines), and question each one in review.
