# Implementing Bayesian workflow across models

**First deliverable.** Run the [batch comparison](bayesian-workflow.md#a-check-that-changes-the-model) in C# and F#.
Show why a model can predict the overall spread and still miss the difference between processes. Change only the
labels and show why the preferred prediction changes. This gives us a test of the workflow before we add public types.

The [review](bayesian-workflow.md) relates these decisions to [Gelman and colleagues](https://arxiv.org/pdf/2011.01808).
This plan connects two designs.

- [Exploration](bayesian-exploration-plan.md) owns calculations on draws, predictive checks, scoring, refits and
  figures. Its [first release][explore] keeps tasks 1.1, 1.3, 1.4, 2.3, 3.1, 3.2, 4.1, 2.1, 2.2 and 6.1.
- [Statistical replication](statistical-replication-plan.md) owns the scientific question, binding, run records,
  verification and comparison across studies. Its [first release][replicate] keeps phases 0 through 3 and the
  age-12 log odds ratio. It can report diagnostics without waiting for an exploration table or figure.

The examples can proceed alongside those releases. The extensions below are proposals for separate review after the
first releases of the parts they use. Neither release waits for this plan. The [workplan](workplan.md) and linked
issues govern scheduling. Numbers such as 3.6 refer to exploration tasks. A phase always refers to replication.

## What to build together

| Question | Reuse | Additional work | Where it belongs |
| --- | --- | --- | --- |
| Does a design or a prior make the observed pattern possible? | [3.1][predict], `SamplePrior`, `Simulate` | Check a statistic within and across groups, with labels outside the model. Retain the draws of the statistic. | Bayesian 3.6, optional 3.7 |
| Which units explain the score difference? | [4.1][rank], `ModelComparison`, phase 2 row keys | Verify row order and deletion units, then report each pair of scores. | Bayesian 4.6 and the phase 3 adapter |
| Which units change the answer? | 4.2–4.4 refits, 3.4 expectations | Refit selected units even without a warning and evaluate the same quantity. | Bayesian 4.7 |
| Can we trust this fit for this use? | [1.4][sampler], 1.2, phase 0 repeated fits | Relate predictions to transitions and measure precision for a named result. | Bayesian 1.6, phase 4 |
| Can we recover a known answer? | Independent calibration tests and the worked studies | Run recovery, calibration and stress experiments with caller models. | Samples and validation, then phase 5 |
| How did our conclusion change? | Phase 3 records, phase 4 targets and phase 5 alternatives | Carry reasons, checks and failed attempts across revisions. Compare one population target across fits. | Modeling and the engine adapters |
| How do we show the evidence? | [6.1][figures], 6.2 and 6.4 | Draw discrepancies, score changes and predictions by chain from the same tables. | Optional Bayesian.Plot adapter |

## Order and size

S means one pull request and M means two to four. Sizes cover the additions only. In each M row, split at the steps
listed, with tests in the same change as the behavior. Review one change to the Bayesian core at a time. Examples,
validation and Modeling can proceed independently where they share no files.

| Deliverable | Depends on | Suggested division | Size |
| --- | --- | --- | --- |
| [Two batch examples](#start-with-two-label-assignments) | Current APIs | Exact reference cases, C# program, F# program and comparison | M |
| [Grouped statistics](#check-the-same-statistic-across-fits) 3.6 | 3.1 and the examples | Key checks, group calculations, weighted results and guide | M |
| [Retain only statistics](#check-the-same-statistic-across-fits) 3.7 | 3.6 and measured memory pressure | Measure the existing path, add reduction during simulation, check replay | M |
| [Per-unit scores](#explain-a-predictive-comparison) 4.6 | Existing pairwise comparison and the examples | Attach row identity at scoring, produce paired rows, expose them from 4.1 when available | M |
| [Influence](#measure-influence-by-refitting) 4.7 | 4.2 and 4.6 | Selected refits, quantity changes, failure report | M |
| [Chain diagnostics](#relate-the-sampler-to-the-question) 1.6 | 1.1 and 1.4 | Align transitions and predictions, add a troubleshooting example | M |
| [Figures](#draw-the-public-results) 6.5 | 6.1 and either 4.6 or 1.6 | One example and figure per result | S each |
| [Simulation experiments](#test-the-analysis-on-constructed-data) | Examples and current sampling APIs | Schedule and recovery, independent calibration, stress case, second language | M |
| [Population estimates](#compare-the-same-population-quantity) | QuickStart for the example, phase 4 for a portable target | Example, then target support in the adapters | S, then M |
| [History and reporting](#preserve-what-changed-and-why) | Phase 3 for records, phase 5 for exchange | Revision links, evidence references, redacted reports | M |

Start with the examples. For the first useful extension, deliver 3.6 and the pairwise part of 4.6 together in the
example, without waiting for automated refits. The next decision is whether the reader can explain the reversal from
those tables alone. Use that example to review the API before adding a shortcut to the ranking or a new figure. Try
3.7 only if retaining every simulated response is a measured problem.

## Start with two label assignments

Use `Workflow.cs` and `Workflow.fsx` in `bayesian/samples/Workflow`, following the layout of QuickStart. The
[sample tests][samples] discover the pair by name and stage the programs. Give them one shared synthetic
fixture with immutable batch keys, counts, trials and both label assignments. Keep the [replication study][study]
separate. The batch models use graph code outside the version 1 analysis plan.

1. Build fresh common-rate, beta-binomial and separate-rate models. Keep the number of trials and batch order fixed.
   Compare prior predictions before fitting, run four chains, inspect diagnostics, then repeat the same checks on
   posterior replications. Keep the signed expected difference separate from the absolute gap in noisy counts.
2. Produce one row per attempt with model, purpose, labels, priors, seed, diagnostic findings, both checks and expected
   difference. A zero implied by the model is structural. An unavailable estimate has a reason. Retain a deliberately
   failed attempt and leave it out of ranking and averaging. Make eligibility for averaging an explicit choice.
3. Compare scores within each label assignment. Report candidate minus reference and its paired standard error.
   Changing labels defines a second experiment. Never combine its units with the first experiment for scoring.

**Independent references.** For a common or separate rate, remove one whole batch. Let `a` and `b` be two plus the
remaining successes and failures in the relevant pool. Sum the log beta-binomial probabilities of the omitted counts,
including the binomial coefficients. Use a test-only calculation independent of the model's density code.

| Check | Reference |
| --- | --- |
| Posterior shapes for A and B | (30, 74) and (74, 30) |
| Expected B minus A in ten trials | `10 × (74 − 30) / 104` |
| Change after deleting an A batch with five successes | `10 × (30/104 − 25/94)`, about +0.225 |
| Total exact leave-one-out log scores | Common −56.5307 and separate −36.6503, rounded for display |
| Complementary pairs assigned together | Both groups have 50 successes in 100 trials. The expected gap is zero. The separate score is −58.5605. |

For the varying-rate model use a second reference calculation. Integrate the product of the normalized beta-binomial
masses over the mean `p` and `z = log(concentration) − 1`. Weight by `6p(1 − p)` and the standard normal density of `z`.
For each batch subtract the log integral omitting that batch from the full log integral. Both assignments have the
same total, **−47.6267**, because this model ignores the labels. The separate model gains 10.9764 with the original
labels and loses 10.9338 with the balanced labels.

As a check, midpoint grids of 60 by 120 and 120 by 240 over the unit interval and respectively [−7, 7] and [−8, 8]
in `z` agreed to the digits shown. Evaluate the masses with sums of logarithms of rising factors. For the fixture,
refine each axis and expand the integration limits separately. Record the changes and the formula in the reference
generator. Grid agreement measures sensitivity to these choices and gives no formal error bound.

**Acceptance.** Store full precision references. Check exact identities on fixed data and draws. For sampled values
set numerical and Monte Carlo allowances from independent runs before the test. Check that varying and separate rates
can both reproduce the spread, that only separate rates routinely reproduce the original gap, and that the sign of
their score difference reverses under the second assignment. With an observed absolute gap of zero the inclusive upper
share must be one. The [observed simulation counts](bayesian-workflow.md#a-check-that-changes-the-model) illustrate
the behavior and should not become exact thresholds.

## Share the observation keys

The first of 3.6 and 4.6 implements one internal check in `Axiotypic.Bayesian`. The other reuses it. Keep the ordered
row keys beside the observation factor. Store one key per observation row, even for a response with several columns.
A group label, a fold number and a row key serve different purposes. None belongs in the predictor matrix by default.

When consuming [a bound study][binding], take the key sequence from the same snapshot as its specification.
For graph code, accept a key sequence with the observation declaration. A caller-supplied key can check alignment but
cannot establish which study produced the data. Leave keys out of ordinary posterior files. Both C# and F# tests must
cover missing or duplicate keys, mutation of the input array and a label column in the wrong order.

## Check the same statistic across fits

**3.6 builds on 3.1.** First exercise `PredictiveCheck.Statistic` with a function that closes over the labels. Add
a convenience operation only for the repeated work of validating the rows, slicing them and preserving joint draws.
Support one named scalar response per row first. Keep 3.1's existing coverage and named refusals for other shapes.

- Accept a snapshot of ordered, unique observation keys and a keyed column of labels. Keys identify rows. Labels may
  repeat. Compare keys ordinally. Reject empty or duplicate keys, missing labels, a different order and different
  lengths before drawing. Never infer identity from a group label, a response or its position after sorting.
- Evaluate the same function on the observations and on each simulated dataset. Give groups first-appearance order.
  For a contrast, compute both group statistics within the same draw. Keep the observed result, replicated values
  indexed by chain and draw, source order, normalized weights, group names, tail direction and treatment of ties.
  Reuse `DrawSet` probability and summary behavior. Compute the two tails separately for discrete data.
- Identify the prediction explicitly. Record the response, units, trial counts or exposure, what was held fixed and
  whether group effects were fitted or drawn anew. For new groups reuse one fresh effect per key in a draw. Distinguish
  conditional means, replicated observations and fresh groups. A seed alone cannot do that. A simulated count needs
  the same reporting rule as a count observed in ranges before comparing a statistic. Without the rule explain why
  that check is unavailable.
- Use the model's observations for the baseline. Allow checks on supplied simulations in the example when the graph
  lacks a generative law. Label the source and verify the axes and keys. Never infer a simulator for a free parameter
  or custom log factor. A prediction-only `Outcome` has no observed counterpart in the model.

**Tests.** Compare weighted and unweighted tails to `Predictions.Probability`. Skip zero-weight draws before reading
their values. Fail on a nonfinite statistic with positive weight and identify the draw. Reordering all inputs together
preserves the batch statistics on fixed draws. Reordering only the keyed labels must fail, even for tied counts.
Test unequal groups, an empty requested group, a one-row group and a statistic undefined on one row.

**3.7 is conditional.** Measure peak memory for a grid of draw and row counts with [`Generate`][generate]. If retaining
all responses is prohibitive, add a statistics-only path that reduces one simulated dataset at a time. Keep one result
per draw and statistic plus the working buffers. Preserve the random words consumed by earlier outcomes, update
numbers, shared effects and cancellation. Compare every result with the materialized path under the same seed.
Intervals and probability integral transforms (PIT) that require missing response draws must say so.

## Explain a predictive comparison

**4.6 extends the pairwise comparison.** Use the same identity checks for the batch table, rankings, refits and the
verified comparison in replication phase 3. Keep the row checks in Bayesian. Modeling supplies keys and the study
binding without taking a dependency on a sampler.

1. Have `LogLikelihood` read keys from the factor. Accept keys with `FromValues`. Carry them through grouping and
   scoring. Extend the internal [scoring target][comparison] or keep an immutable companion. Never attach a fresh list
   of keys to an old score and call the match verified. Preserve current unkeyed calls, with their existing limitations.
2. Require both sides to supply keys for a keyed comparison. Check the criterion, response name, probability or
   density, values, ranges, column count, trial counts and grouping as today. Also check the target scale, observation
   keys, held-out membership and conditioning rule. Compare group partitions by their member rows. Display keys can
   differ. Keep an explicit map from a canonical unit to each score's local `Unit`. Different predictors are allowed.
3. Call `ModelComparison.Compare` once. For each unit return both expected log predictive density (ELPD) contributions,
   the paired difference, both Pareto diagnostics where defined, warnings and refit status. Join optional covariates by
   key. Require an explicit summary if one unit spans several values. Provide a table in unit order before any sorting.
   Let `ModelRanking` reuse it for a chosen pair. Keep the larger set of exploratory attempts outside the stacking fit.

For the phase 3 adapter, verify the same study snapshot and scoring target from the private inputs. If keyed scores
are unavailable, check the bindings and original observations in the adapter before calling the existing comparison.
That keeps phase 3 independent of 4.6. When 4.6 is available, delegate the row checks to it. The
[saved log likelihoods][save] omit the observations. Rebind the verified data and recompute the scores.
Keep cross-study comparisons out of this path.

**Tests.** Swap two batch keys at a count of five. Reject the pair in either order and at any position in a ranking.
Accept different coefficients and equivalent group partitions. Reject changed trials, an extra visit, a change of
horizon, mixed keyed and unkeyed inputs and unverifiable reloads. Match the pairwise ELPD difference and standard error
exactly. Check the undefined standard error for one unit. A WAIC variance warning must never be labeled as Pareto k.

## Measure influence by refitting

**4.7 uses the refit machinery of 4.2.** The first caller of 4.2 selects flagged units. Let a second caller name
units, including ones without warnings. For each, request a scalar quantity on a specified scale. Start with the mean
of a named calculation, such as expected B minus A. Report the full estimate, the estimate without the unit and the
latter minus the former. An unreliable score and a large change in that estimate answer different questions.

- Separate the rows held out of training, the units scored together and the groups used to display a check. In
  [Learning][learning] folds determine training sets. Pass assignments as data. Avoid a new dependency on Learning.
  For 4.3 a fold may contain several prediction units. For 4.4 record the origin, training cutoff and horizon as in
  [Forecasting][forecasting]. Overlapping forecasts need a separate uncertainty calculation.
- Rebuild learned transformations and all affected likelihood factors on training rows only. Refuse automatic removal
  when custom factors, joint Gaussian process observations or a second use of the response prevent safe deletion.
  Provide a caller-built training model in the sample for such cases. Refuse an estimate if deletion makes the target
  undefined. Do not change its population silently.
- For a new participant score the visits jointly, integrating a shared fresh effect at each population draw. Compare
  against the [analytic grouped example][heldout]. `ByGroup` at fitted effects can give unstable weights. Never
  multiply separate averages over independent effects for visits that belong to one participant.
- Keep the original score and warning. Only a successful, checked refit supplies a replacement to
  [`WithExactRefits`][scores]. Use the omitted unit's key in the original score. A replacement log score cannot repair
  a PIT value or estimate a quantity. Keep those outputs unavailable until the needed predictions or draws exist.
  Use 3.4 for optional importance estimates later and compare them against the refits.

**Tests.** Reproduce the +0.225 change for an unflagged unit. Change only the held-out response. At a fixed seed the
training transformation, fit and held-out prediction stay fixed but its score can change. For later rows, changing the
future leaves earlier training and forecasts unchanged. Simulate a failed and a canceled refit. Preserve diagnostics,
the original warning and the identities of unfinished units. Return no replacement or partial draws for those units.

## Relate the sampler to the question

**1.6 uses the findings from 1.4.** Expose a table for one selected calculation or expected response at a time.
Join by verified posterior source, chain and draw to `Posterior.Statistics(chain)`. Include log density, energy, depth,
leapfrog count and termination. Keep [initialization and warm-up][sampling] separate. Limit failures identify the
quantity, chain and diagnostic. Reject a wrong source or selected particles for a time trace. List unavailable
diagnostics for imported runs.

Use a synthetic hierarchy to compare centered and noncentered fits on the same reported effect. Show a short trial
and a separate reporting run. Inspect predictions by chain, vary starts and simplify the model before spending more
iterations. Keep failed attempts visible. A faster [Laplace trial](bayesian-laplace.md) stays separate and labeled as
approximate. Neither dropping nor reweighting a bad chain can turn a failed sampling check into a pass.

**Precision.** Use the mean Monte Carlo standard error (MCSE) now. Task 1.2 owns the single-run errors for quantiles
and probabilities. Phase 4 checks them against the spread of separate fits in [phase 0][repeats]. The error of the
average across repeats is smaller by the square root of the number of repeats. Preserve the independent phase 3
release test. Let the analyst specify a tolerance in the target's units. Report sampling findings, achieved precision
and model fit separately. A missing error estimate cannot satisfy a tolerance.

**Tests.** Use fixed chains with a shifted mean, an isolated divergence and a missing energy record. Match the exact
transition and prediction, distinguish a skipped check from a pass and refuse a trace after importance selection.
Confirm that a well-mixed common-rate fit can still fail both predictive checks.

## Draw the public results

After 6.1, reuse 6.2 for a replicated statistic with an observed marker and for traces. Add 6.5 for a paired score
difference against a predictor and a view of expected responses by chain with divergent transitions marked. Each
figure needs only its own input table and the plotting package. Use separate panels until 5.4 and 6.4 can place
them together. No figure computes its own statistic.

Check all plotted values against the public rows, including a reversed model order, a tied observation, a failed
refit and missing diagnostics. Supply a title, text description and table in both languages. Keep Plot optional and
respect its [publication dependency][figures]. The guide in stage 7 should explain the difference between a posterior
check and held-out calibration, and the effect of retaining posterior weights.

## Test the analysis on constructed data

Build a sample with three inputs supplied in code. A generator returns immutable data, design and known quantities.
A factory creates a fresh model for each candidate. An extractor reports named estimates, intervals and diagnostics
on the declared scale. Use the same simulated dataset for every candidate in a replicate. Keep the independent
[calibration generator][calibration] in tests as a reference.

| Mode | What varies | What to measure | Independent check |
| --- | --- | --- | --- |
| Recovery | Repeated datasets at fixed truth, including weak information | Bias, interval width, empirical coverage and failures | Exact beta posteriors and enumeration for a small binomial |
| Simulation-based calibration | Draw fresh truth from the matching joint prior, then conditional data | Ranks of parameters and a data-dependent quantity such as log likelihood | [Existing controls][sbc] for an omitted Jacobian and ignored data |
| Stress | Generate under a different likelihood or assignment rule | Movement in the target, predictive error and failure rate | Vary assignment and curvature separately in the [tutoring example][tutoring] |
| Numerical repetition | Same data and method with disjoint fit streams | Spread of the computation alone | [32 pairs of complete fits][repeats] on the two replication cohorts |

Keep the fourth mode in the release tests. It answers a different question from the first three. Fixed-truth coverage
need not equal the posterior interval level at every parameter value. For calibration, randomize ties with a separate
stream, check dependence before thinning for ranks, predeclare bins and simultaneous error limits, and retain invalid
runs. Test generated parameters and responses independently of the fitting code. `SamplePrior` with `Simulate` is
useful as a quick exercise, but the same defect in generation and fitting could cancel.

### Schedule fits and retain failures

Use the same execution rules for simulations and refits. Try them in the sample before sharing any implementation.

1. Enumerate scenario, dataset, candidate, fold or omitted unit, operation and attempt in a stable order. Assign
   explicit seeds in a checked schedule before starting. Use existing [Philox ranges][streams] for library operations.
   NUTS uses run zero and one child per chain. Allocate disjoint fit seeds, including retries. A different worker or
   dataset ID does not create a fresh stream. Reserve a new [operation ID][registry] only for a genuinely new library
   operation, with replay vectors and shared review.
2. Record intentional reuse of generated data once. Check for accidental stream overlap before running and on reload.
   Give each job a fixed output slot. Limit total workers across jobs and chains. Start with parallel jobs and one
   worker per job. Propagate cancellation into fitting and scoring. Stop scheduling new jobs on cancellation.
3. Store the attempt, resolved settings, stream assignment, findings and outcome. Distinguish failed, canceled,
   blocked and unattempted jobs. Keep the scheduled count, completed count and reasons for exclusions. Mark a required
   aggregate unresolved if a needed result is missing. Never retry with a new seed to erase a failure.

**Tests.** Vary worker count and execution order, replay a single failing case and compare results by job identity.
Detect overlap of two chains with four under one seed. Inject a failure in the middle and cancel during a fit. Check
the counts and slot identities, including after reload in phase 5.

Promote only the parts needed by both the batch and tutoring examples. In phase 5 evaluate the experiment on a known
coverage or power calculation under a prespecified rule. Decide then whether to expose a runner. A standalone package,
distributed scheduler and automatic model search are outside this plan.

## Compare the same population quantity

Extend [QuickStart][groups] in both languages first. In replication phase 4, let Modeling describe the reference grid,
units, population weights and source. The adapters evaluate it. Distinguish a probability per trial from an expected
count, a fitted group from a new group, and one new group from an average over groups. Apply the inverse link before
averaging. Where needed integrate over the new effect within each draw.

Normalize nonnegative population counts with a positive total. Average the cell probabilities at each joint draw.
Then summarize the resulting draws with their posterior weights. Report unsupported cells and any explicit permission
to extrapolate. Preserve the existing estimability checks. Record a changed target population as a change of question.

**Test.** With cell counts 1 and 3, probabilities (0.2, 0.8) and (0.8, 0.2) at two draws give 0.65 and 0.35.
Posterior weights 3 and 1 then give 0.575. Reject a missing cell without a policy, negative counts and a zero total.
Round-trip the grid and reproduce both draw values across languages. For regression use joint covariance or paired
refits when evaluating uncertainty.

## Preserve what changed and why

Use a table in the examples first. In phase 3, [Modeling owns][owners] the private run record and method outcomes.
Bayesian owns the mapping from a sampler record and a posterior to those facts. Phase 5 groups attempts across
revisions. Keep the record data-only, with references to restricted attachments. Avoid a parallel workflow file format.

| Purpose | Keep fixed | Allowed comparison |
| --- | --- | --- |
| Replay | Plan, method, ordered input, grid, target and streams | Verify the recorded result within its declared policy |
| Same-study alternatives | Snapshot and named question, plus common units for paired scores | Side-by-side estimates and checks. Pair scores only after validation. |
| New evidence | Parent fit and ordered evidence history | Predict before updating, then report the change and weight diagnostics |
| Independent cohort | Scientific definition and compatible methods | Fit afresh. Use independent Wald or product-posterior comparisons after the phase 3 checks. |

- Give each attempt a stable ID and parent references, purpose, planned or exploratory classification, reason, code
  and data revisions, resolved priors, transformation choices, prediction target, unit of deletion and random settings.
  Keep the primary result separate from later alternatives. A local timestamp cannot establish preregistration.
- In phase 3 store method status, diagnostic values, thresholds and unavailable reasons. Reuse 1.4 findings where
  available, preserving the study's prespecified rules. A completed sampler run can still need investigation.
  Keep the independent stream and suspected-reuse checks. A blocked Bayesian method must leave a valid Wald result
  available. Never construct an interval for a difference by pairing draw numbers from distinct fits.
- In phase 5 declare the alternatives before the analysis. Exercise prior scales 0.5, 1 and 2 on the same age-12
  profiles. Compare the actual refits alongside local `Sensitivity` results and all four weight checks. Record any
  extra alternative chosen after inspection separately. Distinguish a new model from an update with new observations.
  Keep the trial that motivated the change even when it failed.
- Follow the [saved-file rules][files]. Preserve version 1 plan bytes and the existing posterior and sampling formats.
  Version new descriptions explicitly. Arbitrary graph builders and check functions require a source revision and
  replay entry point. Never serialize delegates. Verify inputs and target before replay. A coordinate count or a list
  of equal outcomes alone cannot establish identity.
- Keep row maps, unit scores, simulation truth, private digests, starts and linked diagnostics private by default.
  Generate summaries, methods text and tables from the same record. Preview a redacted export and mark what can no
  longer be verified. Do not publish automatically.

**Acceptance.** Write a plan and run in one language and inspect it in the other in a fresh process, then reverse the
direction. Include a failed alternative, a changed prior, a modified artifact, a copied cohort with renamed rows and an
unavailable stream history. Check that only eligible comparisons are offered. Verify the public report excludes all
restricted fields and distinguishes planned analyses, exploratory changes and independent studies.

## Verification and release decisions

- Put key, weight, arithmetic, stream and failure tests in the owning family's `*.Tests` projects. Exercise public
  results in C# and F#. Add new public members only to `PublicAPI.Unshipped.txt`. Preserve the existing defaults and
  the [decisions on summaries and sampler limits](bayesian-exploration.md#decisions).
- Use the repository's [test tiers][tiers]. Mark slow fits, programs launched by the sample tests and explicit release
  experiments appropriately. Keep ordinary .NET tests independent of Python and R. Validate coverage, false alarm
  rates and error estimates by repeated simulation with declared tolerances and a recorded seed schedule.
- Check the numerical examples and tables without Plot. Benchmark repeated work under Release JIT, measure fresh
  starts separately and verify numerical results and diagnostics under Native AOT before claiming support. For 3.7
  report peak retained bytes and elapsed time against the same materialized simulation.
- Defer projection predictive selection, automated weighting of poorly mixing chains and a general approximation API.
  Revisit each with a concrete example and a separate numerical review. No such feature is needed to explain why
  the batch comparison changes.

[explore]: https://github.com/axiotypic/axiotypic-dotnet/issues/677
[replicate]: https://github.com/axiotypic/axiotypic-dotnet/issues/496
[predict]: https://github.com/axiotypic/axiotypic-dotnet/issues/684
[rank]: https://github.com/axiotypic/axiotypic-dotnet/issues/686
[sampler]: https://github.com/axiotypic/axiotypic-dotnet/issues/682
[figures]: https://github.com/axiotypic/axiotypic-dotnet/issues/689
[samples]: ../bayesian/test/Axiotypic.Bayesian.Samples.Tests/Axiotypic.Bayesian.Samples.Tests.csproj
[study]: statistical-replication.md#2-the-worked-study
[binding]: ../numerics/src/Axiotypic.Modeling/Plans/BoundAnalysis.cs
[generate]: ../bayesian/src/Axiotypic.Bayesian/CompiledModel.Prediction.cs
[comparison]: ../bayesian/src/Axiotypic.Bayesian/ModelComparison.cs
[save]: ../bayesian/src/Axiotypic.Bayesian/PointwiseLogLikelihood.Saved.cs
[learning]: ../learning/src/Axiotypic.Learning/README.md#validate-a-plan
[forecasting]: ../numerics/src/Axiotypic.Forecasting/README.md#test-a-method-on-past-data
[heldout]: ../bayesian/src/Axiotypic.Bayesian/README.md#score-an-entire-new-group
[scores]: ../bayesian/src/Axiotypic.Bayesian/PredictiveScore.cs
[sampling]: ../bayesian/src/Axiotypic.Bayesian/Sampling/SamplingRecord.cs
[repeats]: statistical-replication-plan.md#test-only-monte-carlo-error-estimates
[calibration]: ../bayesian/test/Axiotypic.Bayesian.Tests/CalibrationTests.cs
[sbc]: numerical-validation.md#1-simulation-based-calibration
[tutoring]: causal-modeling.md#check-the-calculation-with-existing-libraries
[streams]: ../numerics/src/Axiotypic.Numerics/RandomNumbers/PhiloxStreamRange.cs
[registry]: ../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomStreamOperation.cs
[groups]: ../bayesian/src/Axiotypic.Bayesian/README.md#which-group-does-the-rate-describe
[owners]: statistical-replication.md#3-public-api-and-package-boundaries
[files]: saved-files.md#the-fields-of-an-analysis-plan
[tiers]: ../CONTRIBUTING.md#run-the-fast-tests-while-you-work
