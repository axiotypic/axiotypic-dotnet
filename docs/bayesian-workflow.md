# Bayesian workflow in Axiotypic

**Recommendation.** Give an analyst a way to carry the same question, checks and observations across several fits.
Start with grouped predictive checks and a table showing where two models disagree. Then make it easy to simulate data
and measure what each model recovers. All three changes can build on the existing sampler.

Gelman and colleagues describe [Bayesian workflow](https://arxiv.org/pdf/2011.01808) as a series of decisions. A good
fit can reveal a bad assumption. A failed fit can reveal which assumption to investigate. The
[exploration proposal](bayesian-exploration.md) covers much of the work on an individual fit and on ranking models.
The opportunity across fits is to show **why a model changed and what difference it made to the answer**.

The [implementation plan](bayesian-workflow-plan.md) gives the order, dependencies and tests. It separates changes
to the exploration API from work on replication, validation and the examples.

## A check that changes the model

Consider 20 independent batches of ten trials each. The first ten come from process A and the rest from B. For another
batch from each known process, how many more successes should we expect from B? The counts are invented to illustrate
[Figure 14, panels B to D](https://arxiv.org/pdf/2011.01808#page=31). They are a test of the software and the checks,
with no evidence about a real process.

| Process | Successes in each batch | Mean |
| --- | --- | ---: |
| A | 1, 1, 2, 2, 2, 3, 3, 4, 5, 5 | 2.8 |
| B | 5, 5, 6, 7, 7, 8, 8, 8, 9, 9 | 7.2 |

Choose two checks. Can a replicated dataset have as much spread across batches as we saw (sample standard deviation
2.68)? Can it have as large an absolute gap between the two process means (4.4 successes)? Keep the design fixed and
simulate **whole datasets** under each model, once from the prior and again from the posterior. Apply exactly the same
calculation to each dataset, including the observed one.

1. **Common rate.** Start with one binomial probability, with a Beta(2, 2) prior. Even before fitting, the model
   rarely generates this much variation across batches.
2. **Varying rate.** Let each batch draw its own probability. Use a beta-binomial with the same prior on the mean
   probability and a LogNormal(1, 1) prior on the concentration. This allows extra variation for any batch.
3. **Separate rates.** Try another explanation of the spread. Give A and B independent Beta(2, 2) probabilities and
   use binomial sampling within each process.

Each [example](#repeat-the-comparison) reports the share of 8,000 simulations at or above each observed statistic.
A zero means no such simulation in this run. The final column gives the posterior mean of the signed difference in
expected counts, B minus A. The results come from Linux x64. On another system the
[last digits can differ](../bayesian/samples/BatchPlots/README.md#read-the-table-first).

| Model | Prior spread | Prior gap | Posterior spread | Posterior gap | Expected difference |
| --- | ---: | ---: | ---: | ---: | ---: |
| Common rate | 0 | 0 | 0 | 0 | 0 by construction |
| Varying rate | 44.42% | 0.26% | 40.88% | 0.04% | 0 by construction |
| Separate rates | 17.59% | 19.33% | 41.25% | 45.05% | 4.23 |

**The two richer models look almost identical on spread.** Only three posterior simulations from the varying-rate model
had a gap as large as 4.4. A check using a variable omitted from the model exposed the problem. If we had compared only
the overall mean, all three models would have looked reasonable. Posterior checks use the same data for fitting and
checking. Treat the shares as descriptions of what the model can generate. They have no universal pass mark.

### Which batches became easier to predict?

Predict ten trials together, with the process label known. Use Pareto-smoothed importance sampling to approximate
[leaving out one batch at a time][compare]. A positive change in expected log predictive density (ELPD) favors the
second model. The paired standard error (SE) estimates uncertainty across batches.

| Change | ELPD change | Paired SE | Where the change came from |
| --- | ---: | ---: | --- |
| Common to varying | +9.06 | 4.37 | About +2 per batch with one or nine successes, but −0.67 at five |
| Varying to separate | +10.98 | 2.49 | About +0.98 at two or eight, but a loss on all four batches with five |

As in [Figure 17](https://arxiv.org/pdf/2011.01808#page=33), the individual scores reveal a pattern hidden in the total.
The prediction question also matters. These scores say little about a new process C, for which the separate model
specifies no probability.

**Change only the labels.** Put pairs of batches with complementary counts in the same process, alternating processes.
Each now averages five. The varying model sees exactly the same counts and still reproduces the spread. The separate
model now misses it in all 8,000 posterior simulations. Its advantage over the varying model reverses to −10.87
(paired SE 4.63). With a gap of zero, every simulation meets the threshold. This upper-tail check cannot tell us whether
zero is unusually small. The lower tail counts exact ties at zero. The varying-rate model gives a tie in 3.5% of
posterior simulations in this run. Both tails include ties, so they can sum to more than one.

**Check the calculations.** Across both runs there were no divergences, depth hits or Pareto warnings. The largest
rank-normalized R-hat was 1.0022, the smallest bulk and tail effective sample sizes were 3,068 and 2,779, and the lowest
chain E-BFMI was 0.855. All three models sampled well by those measures, including the ones that missed the pattern.

Two independent calculations are available for the original labels.

- The separate posteriors are Beta(30, 74) and Beta(74, 30). The exact expected difference is `10 × (74 − 30) / 104`,
  about 4.23. The sampled 90% interval of 3.16 to 5.23 describes the difference in expected counts. A difference between
  two future counts includes more variation.
- For each omitted batch, add the remaining successes and failures to the two prior shapes, using the relevant process
  for separate rates. Score the batch under the resulting beta-binomial. Summing log probabilities gives −56.53 for
  common and −36.65 for separate. The approximate scores were −56.68 and −36.63. These are useful reference cases for
  refits. The paired SE above measures a different uncertainty from Monte Carlo error.

## What the libraries can do

The middle column describes code in the repository. The last column gives recommendations, including changes to the
[exploration plan](bayesian-exploration-plan.md). Its proposed APIs are still designs.

| Question from the paper | Available now | What would help |
| --- | --- | --- |
| What assumptions did we change? [Sections 2 and 7](https://arxiv.org/pdf/2011.01808#page=8) | [Modeling][plan] checks units, row keys, formulas and contrasts for a limited class of binomial plans. [Scopes][scope] and [F# fragments][fragments] compose larger graphs. `Compile` takes a snapshot. | Build variants with small functions. Keep the outcome, prediction rows and reported contrast fixed. Try one change at a time. Go back to the simplest working version when a larger model fails. |
| Could the model generate plausible observations? [Sections 2.3–2.5](https://arxiv.org/pdf/2011.01808#page=9) | [`SamplePrior` and `Simulate`][simulate] preserve joint draws. `Outcome` permits new designs. A free parameter or `AddLogDensity` prevents direct prior sampling. | Show checks on the measurement scale as predictors or groups are added. Report which inputs stay fixed, which are simulated and any missing generative law. Let a caller supply an independent simulator. |
| Should we spend more time fitting? [Sections 3 and 5](https://arxiv.org/pdf/2011.01808#page=12) | [Recorded NUTS runs][record] capture starts and warm-up summaries. `Posterior.Statistics` and [draw summaries][diagnose] expose problems by chain and quantity. | Distinguish a short exploratory run from a fit used for reporting. Relate diagnostics to predictions by chain. Let a caller set the Monte Carlo error they can tolerate for their quantity. |
| Can we recover a known answer? [Section 4](https://arxiv.org/pdf/2011.01808#page=16) | [Calibration tests][calibration] already generate data independently and exercise faulty fits. | Make the experiment usable on an analyst's own model. Separate recovery at fixed truth, calibration over the prior and stress under different assumptions. |
| What did the model miss? [Section 6](https://arxiv.org/pdf/2011.01808#page=30) | `DrawSet.Probability` evaluates joint events. [`LooPit`][pit] checks held-out calibration. [`Sensitivity`][sensitivity] perturbs prior and likelihood powers. | Retain replicated statistics and group labels. Show prediction errors, changes in the target and unreliable weights separately. |
| Which conclusions survive a change? [Sections 7 and 8](https://arxiv.org/pdf/2011.01808#page=36) | [`ModelComparison`][comparison] supplies paired scores by unit. `Deterministic` records a common quantity in each model. [Updates][update] can add evidence. | Put the quantity, uncertainty and checks side by side across versions, including unsuccessful attempts. Distinguish a change in assumptions from an update with new data. |
| Could someone reproduce this judgment? [Section 9](https://arxiv.org/pdf/2011.01808#page=45) | Saved [draws][save], [random streams][streams] and [sampling records][replay] cover parts of the run. | Associate the code, data version, model choices, results and reason for each revision. Reuse the [replication proposal](statistical-replication.md) for exchange. |

## Changes worth making first

### 1. Let one check explain several fits

Use the [grouped check](../bayesian/src/Axiotypic.Bayesian/README.md#check-a-statistic-within-and-across-groups)
with the same batch keys on every fit. Each example simulates once on prior draws and once on posterior draws
that passed the sampling checks. The two statistics use the same replications.

- `Statistic` measures pooled spread. The programs use an integer multiple of sample variance to preserve ties.
- `ByGroup` sums successes for each process. `Contrast` takes the absolute difference of those sums within each
  draw. Both groups have ten rows, so comparing sums gives exactly the same tails as comparing means. For unequal
  group sizes, compute the mean within each group first.
- The model can omit the process label. Match the label column to the response by ordered observation keys before
  simulation. Use [`BoundAnalysis.RowKeys`][bound] where available. A swap on the four batches with five successes
  can change the interpretation without changing the observed values.
- The target here is a new batch of ten trials from a known process. For a new process with a population model,
  use [fresh effects][groups] shared by rows of that process. For a count reported as a range, the same reporting
  rule must apply to the simulations.

Keep the joint draws of each statistic, the weights and both tail probabilities for further comparisons.
The prior check uses [`CheckStatistics`](../bayesian/src/Axiotypic.Bayesian/README.md#keep-only-the-statistics)
to discard each replicated dataset after calculating the spread and totals. The posterior check retains the
counts for intervals and PIT. The [memory comparison](../bayesian/benchmarks/PredictiveMemory/README.md)
repeats the calculation with up to 5,000 batches.

### 2. Show where the answer changed

Add a table to [comparison and refitting](bayesian-exploration-plan.md#stage-4-compare-and-refit). Use
`ModelComparison.ByUnit()` to read the two contributions and their difference. Keep the existing checks on
responses, trials, grouping and criterion. Require matching ordered unit keys when supplied. Values alone cannot tell
which of the four batches with five successes was left out.

Read the [batch table and paired score plots](../bayesian/samples/BatchPlots/README.md) together. With the
original labels, the batches with five successes favor varying rates even though separate rates win overall.
With balanced labels, the batches at either extreme account for much of the loss from using separate rates.
The known process is available before prediction. Use the observed count only to diagnose the result.

| Question | Report per unit |
| --- | --- |
| Which observations are hard to predict? | Each model's held-out log score and the paired difference, with the predictor or group the caller wants to examine |
| Is the approximation dependable? | Pareto k, warning and refit status for each model. Keep the original warning alongside any replacement. |
| Which observations change the conclusion? | Change in a named posterior quantity after leaving the unit out. Use a refit as the reference. |

These questions can give different answers. In the separate model, removing a batch from A with five successes changes
the mean probability for A from 30/104 to 25/94. The expected gap **increases by 0.225** successes per ten, even though
the approximation raised no warning. Whether that matters depends on the precision the analyst needs.

The [C# and F# batch examples](../bayesian/samples/Workflow/README.md#how-much-does-one-batch-change-the-answer)
use `PredictiveScore.Influence` to select batches 09 and 11 by their original keys. Each training fit omits one
batch. Both fits retain A and B, use the same calculation of expected B minus A and report the change as
omitted minus full. Under the balanced labels the exact change is zero. Inspect the original Pareto k and
sampling check alongside each estimate. Failed or canceled attempts have no change to report.

Keep three safeguards.

1. Choose the unit from the question. For a [new participant][heldout], integrate a shared new effect over the joint
   likelihood of all visits. `ByGroup` sums terms at the fitted effect and can have unstable weights. For a future
   value, use [`ValidateForecasts`](../bayesian/samples/ForecastOrigins/README.md) to move the origin forward one
   period at a time as in [Forecasting][forecast]. Use [`ValidateForecastsAt`](../bayesian/samples/BatchForecasts/README.md)
   to replay recorded cutoffs. Score the next window jointly. Overlapping windows share outcomes, so the report
   leaves the standard error unavailable. As in [Learning][learn], fit transformations inside each training split.
   Also remove the held-out information from other responses and derived inputs.
2. Use [`RefitFlagged`](../bayesian/samples/Refits/README.md) to check each training fit before replacing a warned
   score. Compare `Original` with `Score` and inspect each attempt's diagnostics. Rebuild learned transformations on
   training rows. Automatic deletion refuses opaque factors, joint Gaussian process observations and multiple
   observation factors. For an analytic correction use [`WithExactRefits`][heldout]. A predictive percentile or an
   effect estimate still needs predictions or draws from the refit.
3. Use `ModelRanking.MixPredictions` to combine predictions from credible alternatives on the same target. Retain
   the simple baselines and failed fits for explanation. Exclude them from averaging by default. Repeatedly choosing
   the largest score can overfit the comparison. For a large search, investigate projection from a well-checked
   reference model separately ([Sections 8.2–8.3](https://arxiv.org/pdf/2011.01808#page=44)). If the data suggested
   the changes, reserve fresh data to assess the chosen procedure where possible. See the
   [discussion of selection](https://arxiv.org/pdf/2011.01808#page=64).

**Test.** Check both analytic scores and the change of 0.225 above. Change a held-out response. The training design and
fit should stay fixed while the score can change. Report failed refits, skipped checks and any uncertain unit matches.

### 3. Make simulation experiments reusable

Start with a sample in `bayesian/`. Let the caller supply a generator of truth and data, a function building a fresh
model from those data and a function extracting the quantities of interest. Run the same generated data through each
candidate. Keep three purposes distinct.

| Experiment | Draw truth from | What to look for |
| --- | --- | --- |
| Recovery | Fixed values, including difficult cases | Bias, interval width and how much the data teach us. One miss can occur even with correct code. |
| Simulation-based calibration (SBC) | The fitted model's joint prior, then data conditional on that draw | Ranks of truth among posterior draws over repeated experiments, including a quantity that depends on the data |
| Stress test | A deliberately different mechanism | How much a wrong likelihood, missingness rule or assignment process moves the answer |

For a quick check, allow `SamplePrior` and `Simulate`. For validation, keep the independent generation strategy in
[`CalibrationTests`][tests]. Shared mistakes can cancel, and a procedure that ignores data can still give uniform
parameter ranks. Check for uniform ranks across datasets. Include the log likelihood, account for correlated draws
and randomize ties. Keep finite-difference gradient checks. A rank check can miss a gradient error.

Record a seed and stream for each dataset, fit and prediction. Preserve failures and the data generation settings so a
single case can be replayed. Bound parallelism across fits and chains. Separate a small fixed-seed test from repeated
runs measuring coverage. Consider a companion library only after the same code works for two substantially different
models, such as this one and the [tutoring example](causal-modeling.md#check-the-calculation-with-existing-libraries).

Run the [C# and F# simulations](../bayesian/samples/Simulations/README.md) to compare recovery with exact
binomial enumeration and see which ranks detect an omitted Jacobian or ignored data. The tutoring experiment
varies assignment and outcome curvature independently as in [Section 4.3](https://arxiv.org/pdf/2011.01808#page=20).
Compare the error in the estimated effect with the prediction error for the same students.

To [inspect a single fit](../bayesian/samples/Simulations/README.md#replay-one-fit-or-try-a-new-stream), copy the
experiment size and fit seed from its row. Replay uses the original streams. A retry keeps the same data and
uses new streams for fitting and breaking ties. Keep the original failure in the experiment report.

## When to change the computation or the model

The paper's two case studies suggest different next steps.

Run the [four-site example](../bayesian/samples/Troubleshooting/README.md) in C# or F#. Both versions trace
the first site's expected response to the retained transition that selected it. They keep a failed start,
two pilots and a fresh reporting fit separate. The centered pilot can meet the tolerance for the mean of
the effect while still having divergent transitions. Check the computation before interpreting this fit.

In the [batch example](../bayesian/samples/Workflow/README.md), the common rate passes sampling and meets its
mean tolerance of 0.002. With the original labels it misses both the overall spread and the gap between
processes. This gives a reason to change the model.

**The sampler struggles.** In the [planetary motion example](https://arxiv.org/pdf/2011.01808#page=56), a chain can
explain some observations by completing extra orbits. Pair a trace of an intermediate `Deterministic` quantity with
`PredictExpectedResponse` by chain and mark divergent transitions. Show the [recorded starts and tuning][record]
separately. For draws selected by importance sampling, respect the [restrictions on time order][order]. Use
[`fit.Trace`](../bayesian/src/Axiotypic.Bayesian/README.md#match-a-prediction-to-its-transition) on the
original fit. For a reported effect choose a scalar from `fit.Quantities`. For an expected response choose
one from the predictions made with that same fit.

The [chain example](../bayesian/samples/ChainPredictions/README.md) passes that table to
`BayesPlots.Trace`. The panels share both scales so a shift between chains stays visible. Read a marker at its
zero-based chain and retained draw in `trace.Rows`. The marker follows `Diverged` even if the record omits
the termination reason. Read `trace.Check.Unavailable` before interpreting a chain with no marked points.

Try simpler components on simulated data and vary the starts. Compare centered and noncentered forms of a hierarchy
on the same reported effects, or compare a latent curve with the [integrated Gaussian process][gp]. If prior knowledge
rules out a region, document it and check what that constraint implies for predictions. Avoid automatically dropping
chains. The exploratory chain weighting in Section 5.5 cannot demonstrate that the posterior was explored correctly.

A short fit can expose trouble early. The [Laplace trials](bayesian-laplace.md) show why any faster approximation
needs checking on the actual quantity, especially a tail probability. For the final fit, complement
`CheckSampling` with Monte Carlo error for that quantity. Use `MeetsMeanTolerance` for the mean.
For a probability, quantile or standard deviation, check [the precision of the statistic you
report](../bayesian/src/Axiotypic.Bayesian/README.md#check-the-precision-of-a-reported-statistic).
An unresolved tail cannot meet a tolerance even if no sampled draw exceeded the threshold.

**The data reveal a missing assumption.** In the [putting example](https://arxiv.org/pdf/2011.01808#page=49), new
distances exposed a limitation of the model for direction alone. Compare residuals against distance, then show how the
estimate of angular error moves when speed also varies. In Axiotypic, predict the new observations before updating.
If the mechanism changed, rebuild and refit the alternatives. Recheck the joint prior as the number of predictors
grows. For a planned contrast, `BoundEstimand.UnitPriorVariance` can reveal a change of scale. For a fitted model,
inspect all four [sensitivity weight checks][sensitivity] and refit for a substantially different prior.

For a [population prediction](https://arxiv.org/pdf/2011.01808#page=66), run the
[C# and F# QuickStarts](../bayesian/samples/QuickStart/README.md#which-trials-are-we-averaging-over).
At each joint draw, turn the log odds into cell probabilities before weighting them by the target trial counts.
Then summarize the averages with the posterior draw weights. Changing the trial mix changes the question, even
when the fitted model and its draws stay fixed.

Compare [two plans for 200 trials][rates]. Both keep 60 trials in fitted group 2 and 40 in fitted group 4. For the
other 100 trials, `planRate` integrates over possible new effects and `oneGroupRate` uses one shared fresh effect per
draw. Both plans imply about 78 expected successes. The shared effect gives a wider interval. State how the model covers
cells absent from the sample. Predictive accuracy alone cannot establish a causal effect or justify extrapolation.

## What to keep with each fit

Start with a table in the analysis script, under version control. Give each attempt a name, any parent attempts,
what changed and why, its role (exploration, sensitivity or reporting), the data and code versions, the target and
its units, prediction rows, split rules, resolved priors, options and streams. Link the findings, skipped checks,
failures and figures. For estimates from different fits, show intervals side by side. Matching draw numbers across
fits does not give a joint distribution for their difference.

Keep this record separate from the posterior format. A [saved posterior][save] omits the training data, and
[`SamplingRecord.Replay`][replay] checks the dimension without verifying target identity. Protect the private starts.
Check the original inputs and target before replay. Distinguish replay, a revised analysis after seeing the data and
an independent replication. A script plus the [proposed run record](statistical-replication.md) should suffice until
examples demonstrate a need for more infrastructure.

## Repeat the comparison

Run either file from the repository root with the SDK in `global.json`. The [C# program](../bayesian/samples/Workflow/Workflow.cs)
and [F# script](../bayesian/samples/Workflow/Workflow.fsx) each run both assignments. They set target acceptance to
0.8 to reproduce the original run. The library default is 0.9.

```shell
dotnet run --file bayesian/samples/Workflow/Workflow.cs -c Release --
dotnet fsi --exec bayesian/samples/Workflow/Workflow.fsx
```

Each fit declares the keys in the order of the [batch rows](../bayesian/samples/Workflow/Batches.csv). All three
models predict successes per batch with the same process information available. Some models ignore that information.
The second experiment changes the labels, so the programs declare a separate conditioning rule for that assignment.

Read the separate-minus-varying table in batch order. Under the original assignment, look for losses on batches
09 through 12, all with five successes. Under the balanced assignment the losses move toward the extremes. Within
each table the changes sum to the reported difference, up to rounding. The
[independent calculations](../bayesian/test/Axiotypic.Bayesian.Samples.Tests/ReferenceValues/README.md#workflow)
check the scores and paired standard errors.

### Verify the study before pairing scores

The [keyed comparison](../bayesian/src/Axiotypic.Bayesian/README.md#explain-a-score-difference-by-unit)
checks the declared question and ordered observations. It cannot establish which study supplied them. For
[replication phase 3](statistical-replication-plan.md#phase-3-ship-the-independent-replication-workflow), verify
the private binding, observations and scoring target first. Take the row keys and specification from the same
snapshot. The adapter can delegate row alignment to `ModelComparison.Compare` when keyed scores are available.
With unkeyed scores the adapter must verify ordered membership itself. Keep these comparisons within one study.

Saved likelihoods omit the observations and row keys. Rebind the verified inputs and recompute the scores before
comparing. A list of keys supplied after a reload cannot recover the original correspondence.

[compare]: ../bayesian/src/Axiotypic.Bayesian/README.md#compare-predictive-accuracy
[plan]: ../numerics/src/Axiotypic.Modeling/README.md#use-one-plan-in-several-studies
[scope]: ../bayesian/src/Axiotypic.Bayesian/ModelScope.cs
[fragments]: ../bayesian/src/Axiotypic.Bayesian.FSharp/README.md#compose-model-fragments
[simulate]: ../bayesian/src/Axiotypic.Bayesian/README.md#predict-means-and-simulate-outcomes
[record]: ../bayesian/src/Axiotypic.Bayesian/README.md#record-starts-and-tuning
[diagnose]: ../bayesian/src/Axiotypic.Bayesian/README.md#check-convergence-and-sampling-precision
[calibration]: numerical-validation.md#1-simulation-based-calibration
[pit]: ../bayesian/src/Axiotypic.Bayesian/README.md#check-calibration-with-loo
[sensitivity]: ../bayesian/src/Axiotypic.Bayesian/README.md#how-much-does-the-prior-matter
[comparison]: ../bayesian/src/Axiotypic.Bayesian/ModelComparison.cs
[update]: ../bayesian/src/Axiotypic.Bayesian/README.md#update-a-posterior-with-new-evidence
[save]: ../bayesian/src/Axiotypic.Bayesian/README.md#save-and-reload-draws
[streams]: ../bayesian/src/Axiotypic.Bayesian/README.md#random-streams
[replay]: ../bayesian/src/Axiotypic.Bayesian/Sampling/SamplingRecord.cs
[bound]: ../numerics/src/Axiotypic.Modeling/Plans/BoundAnalysis.cs
[groups]: ../bayesian/src/Axiotypic.Bayesian/README.md#predict-for-previously-unseen-groups
[heldout]: ../bayesian/src/Axiotypic.Bayesian/README.md#score-an-entire-new-group
[forecast]: ../numerics/src/Axiotypic.Forecasting/README.md#test-a-method-on-past-data
[learn]: ../learning/src/Axiotypic.Learning/README.md#validate-a-plan
[tests]: ../bayesian/test/Axiotypic.Bayesian.Tests/CalibrationTests.cs
[order]: bayesian-exploration.md#respect-weights-and-the-order-of-the-draws
[gp]: ../bayesian/src/Axiotypic.Bayesian/README.md#integrate-out-a-gaussian-curve
[rates]: ../bayesian/src/Axiotypic.Bayesian/README.md#average-over-a-reference-population
