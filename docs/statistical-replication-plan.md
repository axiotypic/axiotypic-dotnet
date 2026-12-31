# Implementing statistical replication in Axiotypic

The [design](statistical-replication.md) defines the scientific question, the two synthetic cohorts and the public
contracts. The first release lets a second analyst load one plan, check the original calculation and independently fit a
new cohort in the other .NET language. Its result is a comparison with uncertainty, regardless of whether the two
estimates agree.

Phases 0 through 3 form the first release. After the reference checks in phase 0, the engine work and the shared model
can proceed in parallel. Phase 3 needs both. The test harness estimates Monte Carlo standard errors (MCSEs) from
repeated fits in phases 0 and 3. Public estimates from one run follow in phase 4.

The [Bayesian workflow plan](bayesian-workflow-plan.md#what-to-build-together) sets out the shared work with
[exploration](bayesian-exploration-plan.md). Keep the first independent study small. Graph experiments, grouped
predictive checks, automated refits and figures can be developed separately. A comparison across studies never
requires the analysts to rank models on pooled observations.

| Phase | Deliverable | Depends on | Size |
| --- | --- | --- | --- |
| [0](#phase-0-establish-reference-cases-and-sampling-checks) | Reference data and test estimators | Existing source APIs | Medium |
| [1](#phase-1-capture-settings-at-the-source) | Recorded fit controls and random streams | 0 | Medium |
| [2](#phase-2-bind-a-portable-scientific-question) | Study validation, binding and plan exchange | 0 | Large |
| [3](#phase-3-ship-the-independent-replication-workflow) | Independent fits, replay and comparison | 1 and 2 | Large |
| [4](#phase-4-broaden-the-supported-models) | Additional methods and single-run MCSEs | 3 | Large, in increments |
| [5](#phase-5-support-research-workflows) | Planning, reporting and exchange | 3 and validation for each method | Medium per extension |

Use [the workplan](workplan.md) for ownership and the rules for shared files. Sizes express relative engineering effort.
Split larger phases into focused pull requests and track progress and agreed acceptance checks in the issues.

## Phase 0. Establish reference cases and sampling checks

**Test projects.** Modeling, Regression and Bayesian.

- Store the study grids and planned seeds separately from the observed rows. Generate frequentist fixtures with R `glm`
  and Bayesian fixtures by the
  [numerical reference procedure](statistical-replication.md#numerical-reference-procedure). Record source, generation
  command, package versions, signed grid indices, zero-bin correction, quantile interpolation, grid refinements and
  unrounded outputs. Ordinary .NET tests read the fixtures without requiring external programs.

- Run the [current API examples](statistical-replication.md#9-equivalent-calculations-with-the-current-api) in C# and
  F#. Capture current output of all four regression stream mappings, default and supplied NUTS starts, reload behavior
  and failure cases. Benchmark allocations before adding metadata.

- Remove `o8`, repeat its pair under another ID, add an unplanned age and change 10 trials to 11. Also swap one trial
  from one cell to another so the total stays fixed. Expect distinct coverage or denominator errors before fitting.
  Reordering whole rows must still pass. Include reversed profiles, changed coding, age units, recentering, altered
  priors and swapped keys among tied responses.

- Add three complete A/B/C designs with their own expected grids. Check `DesignRank.Find` and `IsEstimable` on the
  profile difference. At age 10 alone expect rank 3, a false result for the age-12 contrast and `RankDeficient` from
  `FitBinomial`. For ages 8 and 10 expect rank 6 and an estimable contrast outside both ranges. Include ages 8, 10 and
  12 as the supported control.

- Reverse the original cells and replace the study and cell IDs. Also make a control with the same grid and a single
  changed success count within bounds. Retain expected ordered rows and the observed tuples in canonical order for both
  consumers.

- Use the [empirical quantile rule](statistical-replication.md#empirical-quantiles-for-the-change) in both languages.
  For original draws `[0, 2]` and replication draws `[0, 10]`, sort all replication minus original differences to obtain
  `[−2, 0, 8, 10]`. Require an equal-tailed 95% interval of `[−1.85, 9.85]` and `Pr(Δ > 0) = 0.5`. Include the tie in
  the total. Use the small explicit array as an independent reference for the phase 3 selection algorithm.

**Exit test.** Both languages build the same nine-by-six designs for each corresponding cohort and produce L = [0, 0, 1,
0, 2, 0]. The known coefficient vector [0, 0.25, 1, −0.5, 0.5, −0.25] gives a log odds ratio of 2 and a probability
difference of about 0.30168249. Check the grid benchmarks and the test-only MCSE calculation below before accepting the
fixtures.

### Test-only Monte Carlo error estimates

Keep both datasets fixed. The independent unit here is a complete fit, including initialization and warm-up. Implement
the following harness in phase 0 and run it against the new adapters in phase 3. It requires only existing summary,
probability and quantile operations plus the test implementation of the product distribution.

1. Prespecify R = 32 independent pairs of full fits. For r = 0 through 31 assign original seed 10000 + 2r and
   replication seed 10001 + 2r. Use four chains, 1,000 warm-up iterations and 2,000 retained draws per chain. Verify
   disjoint stream assignments before running. The worked examples at seeds 4101 and 9203 remain separate replay
   fixtures. A language replay of a seed contributes no extra independent replicate.

2. For each pair, summarize the original θ, the replication θ and the change Δ separately. Record the mean, probability
   above zero and 2.5th and 97.5th percentiles. For Δ, use the full unweighted product distribution, including ties.
   Interpolate adjacent order statistics at zero-based index `(N − 1) × p` for all `N` differences. Use a strict
   positive count for the event. Reserve the grid correction for continuous quadrature. Retain every failure and
   diagnostic.

3. For each of the 12 series, let Tᵣ be the scalar from pair r. Compute the mean T̄ and sample standard deviation s
   across pairs. The estimated Monte Carlo spread of one fit or one pair is s. The MCSE of the average T̄ checked
   against the numerical target is s/√R. These describe computation with data held fixed. Neither replaces a posterior
   SD, confidence interval or credible interval.

4. Validate the harness against known normal distributions and independent normal differences. Include rare events,
   constant indicator sequences and failed chains. For a simple arithmetic check, inputs [1, 2, 3, 4] give s = √(5/3)
   and MCSE = √(5/12). An undefined estimate, zero estimated variability for an interior probability, inadequate tail
   information, overlapping streams or a failed diagnostic means the check is unresolved. Never drop a failed repeat and
   recompute on the survivors.

5. Before running the comparison, freeze a family-wide error budget, maximum allowed MCSE, diagnostic limits, a
   numerical allowance based on the independent grid checks and a finite-draw bias allowance validated on separate
   simulations. For example, screen each target with
   `|T̄ − reference| ≤ numerical allowance + bias allowance + critical value × s/√R`, where the critical value is the 1
   − α/24 quantile of Student’s t with R − 1 degrees of freedom for family error rate α and 12 two-sided tests.
   Calibrate the screen on independent simulations, especially for skewed or rare-event estimates. Treat it as a release
   diagnostic. Investigate failures before changing any tolerance.

Keep the short arithmetic and analytic checks in routine CI. Mark the full repeated-fit check as an
[acceptance test](../CONTRIBUTING.md#run-the-fast-tests-while-you-work) and run it explicitly for release validation.
Mark tests that start an external program as functional. Ordinary builds can read committed reference values offline.
Persist both the per-repeat values and aggregate decision so another implementation can recompute it.

Keep the [repeated-fit reference](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReplicationSimulation.cs)
independent of the public MCSE calculation and the
[simulation experiments](bayesian-workflow-plan.md#test-the-analysis-on-constructed-data). A repeated fit holds data
fixed. A recovery experiment changes the data. Calibration varies truth and data together.

## Phase 1. Capture settings at the source

**Depends on phase 0.** Extend `PhiloxStreams`, regression fit and refit paths, `NutsSampler` and `Posterior`
projection.

- Register permanent operation IDs with known-answer vectors. Add opt-in records for requested and resolved settings,
  including deterministic fallbacks. Capture failure reasons even when no fit object is returned.

- Add immutable fit options and refit policies without removing positional overloads. Retain NUTS starts and adaptation
  privately when requested. Keep a low-allocation path for unrecorded runs.

- Verify Philox stream equality against the old implementation at several seeds and job indices. Verify that a shared
  seed on two versus four NUTS chains reuses children 0 and 1. Check serial and parallel replicate ordering, exact
  enumeration, default starts, supplied starts, rejected initial points and cancellation.

**Exit test.** The previous APIs retain their defaults and file bytes. The private run record captures the actual
generator, seed, operation, run and child range, including rejected starts within each chain. Recorded custom controls
survive a private round trip and are either reused on refit or explicitly superseded. A regression fixture that fails
under default controls must preserve that failure in the record.

Use these assignments for [refits and simulations](bayesian-workflow-plan.md#schedule-fits-and-retain-failures).
Check the assignments actually used by each engine. Preserve the original stream mapping for ordinary fits and replay.

## Phase 2. Bind a portable scientific question

**Depends on phase 0.** Extend `Formula`, `FormulaPlan` and `RegressionSpec` in Modeling. Implement `Profile`,
`Estimand`, `StudyData`, `AnalysisPlan` and a validator.

- Begin with named grouped-binomial inputs, a fixed numeric center, treatment coding, an interaction, complete cases and
  two fixed profiles. Implement `BinomialGrid` and `WithExpectedGrid` so the plan mandates coverage while each protocol
  supplies its own values. Carry row identity separately from design columns and preserve transform rules and results.

- Implement strict data-only version 1 plan serialization. Give custom builders and graphs an explicit source-dependent
  status until their recipes can be represented faithfully. Avoid reflection-based anonymous profiles.

- Verify that `Check` and `Bind` catch `ExpectedGridRequired`, `MissingCell`, `DuplicateCell`, `UnexpectedCell` and
  `TrialCountMismatch` on the phase 0 examples. Also test cultures, input and row order, missing categories, duplicate
  keys, overlapping samples, changed units, repeated row selection, reductions and mixed grouping maps.

- Check [estimability and extrapolation](statistical-replication.md#estimability-and-extrapolation) independently. Test
  `Check` and `Bind` under both policies on the phase 0 grids. Reject age 10 alone and a missing required group even
  with `AllowExtrapolation()`. For ages 8 and 10, refuse by default and allow explicit permission with both affected
  profiles and ranges reported. The supported control passes without the flag. Round-trip the flag with the estimand.
  Validate against the Regression test oracle without adding a dependency from Modeling to Regression.

- Separate plan, method and comparison issues. A bad shared grid stops binding. `ThrowIfInvalid` and `Bind` must allow a
  valid shared design to proceed when only NUTS is blocked. Preserve the affected method ID and reason in the binding.

- Check three identities independently. Keep the expected grid digest for coverage and the ordered row fingerprint for
  replay. For the private record, fingerprint the observed `(group, age, trials, successes)` tuples sorted by ordinal
  group and numeric age, excluding local IDs. Reversing rows and replacing IDs must change the ordered fingerprint while
  preserving the grid and observed-cell fingerprints. Changing one success count must change the observed fingerprint
  while preserving the grid. Verify agreement across languages.

**Exit test.** A plan written in either language loads in a fresh process in the other. Both cohorts resolve the same
estimand using different recorded grids. A missing row or offsetting denominator edits fail even on a full-rank design.
Replay refuses a changed grid. Changing the age rule from fixed 10 to per-study mean produces a recorded difference in
prior scale. A reordered column label alone cannot redirect a contrast.

Pass [the ordered keys](bayesian-workflow-plan.md#share-the-observation-keys) from `BoundAnalysis.RowKeys` to the
adapter. Keep check labels separate from predictors. Different predictors can describe the same scoring units.
A valid reordering at binding time does not authorize guessing a pairing later. Test tied counts with swapped keys.

## Phase 3. Ship the independent replication workflow

**Depends on phases 1 and 2.** Implement the two adapters, run records, private artifact verification, replay checks and
independent comparisons. This phase produces the first complete public example.

- For a same-study comparison verify the private scoring target and row membership before comparing paired scores.
  Use the [checks in exploration 4.6](bayesian-workflow-plan.md#explain-a-predictive-comparison) when available.
  Until then the adapter checks both bindings and calls `ModelComparison`. Reject a pair from different cohorts.
  Keep a refusal scoped to the affected comparison.
- Store the actual diagnostics, unavailable reasons and study limits. When exploration 1.4 is available, map its
  findings to the run record. Keep the prespecified release checks independent of library defaults. Verify the
  original target before invoking `SamplingRecord.Replay`. A matching parameter count alone is insufficient.

- Run C# to F# and F# to C# in fresh processes. Verify the normal case at seeds 4101 and 9203. Reuse 4101 and test
  partial chain overlap for `StreamOverlap`. Remove the parent stream history for `StreamIdentityUnknown`. In both
  failures require zero sampler calls, a blocked NUTS outcome with the reason, no posterior, a partial record and the
  same valid Wald comparison after reload. Do not read a stale posterior file. Verify that replay accepts the recorded
  streams.

- Check stream provenance again on two separately successful saved runs. If assignments overlap or cannot be verified,
  preserve both estimates and withhold the independent Bayesian comparison and its Monte Carlo error. If the second run
  names the first as its parent and the streams cannot be verified, keep the valid Wald comparison. Two successful runs
  can overlap only if the second does not name the first. Nothing then says that the studies are independent, so
  withhold the Wald comparison too, with `NotAReplication`.

- Use only the private parent record and plan with the copied frame from phase 0. Require `SuspectedReuse` on binding
  and after reload. Hold both independent comparisons for investigation, keep individual fits and reject the reordered
  copy for exact replay. A shared grid with a changed outcome must not trigger a match. Check missing fingerprints,
  explicit independence evidence and redaction of the private digest.

- Run the four-difference fixture through the phase 3 adapter. Match both interpolated endpoints and the strict
  probability from phase 0 in C# and F#. Test repeated differences and compare the efficient selection against small
  sorted products with unequal sample sizes.

- Test the independent Wald and product-posterior calculations against analytic normal examples, then use the phase 0
  harness with all 32 fit pairs and the same 12 targets. Verify probabilities and quantiles with their own repeat-based
  errors, including both endpoints for Δ. Reject paired predictive comparisons between cohorts and mismatched keys among
  tied responses. Test a missing posterior and a failed method without losing the other result.

- Validate immutable capture, bounded reading, changed artifact detection, unsupported versions, unknown method
  descriptors and removal of private fields. Add a public example bundle with synthetic data, C# and F# consumers,
  method notes and a single verification command. Run the example from the repository revision that supplies the bundle.
  In that revision, `Directory.Packages.props` sets the package versions and `global.json` names the SDK, so the example
  has no lockfile of its own.

**Exit test.** A second analyst can recover the scientific definition from the bundle, reproduce the original within its
specified comparison policy and independently fit the new cohort. The report shows both estimates, Δ, grid checks,
stream verification, diagnostics, exclusions, data availability and deviations. All release checks must pass or be
explicitly investigated and resolved before release. No inference step reads the first cohort’s posterior while fitting
the second.

## Phase 4. Broaden the supported models

**Depends on phase 3.** Add Gaussian and Poisson models, fixed offsets and log exposures, then clustered errors,
refit-based intervals, permutation blocks and mixed effects. Add reference-grid averages, nonlinear contrasts and
explicit prediction targets. Distinguish binomial probability per trial from expected successes. Distinguish setting
group deviations to zero from integrating over new groups.

Expose public MCSE estimates for event probabilities and quantiles from a single run. Validate indicator-chain estimates
and chain-aware quantile methods against the spread s of individual fits from phase 0. Reserve s/√R for the average
across repeats. Include failure reasons for unresolved tails and validate independent comparison methods separately.
Keep the release harness as an independent check. Add sequential histories, predictive summaries, weighted comparisons
where justified and Monte Carlo uncertainty for randomization p-values. Reject unsupported combinations explicitly.

- For single-fit MCSEs, use the
  [precision methods](../bayesian/Convergence.md#check-the-precision-of-a-reported-statistic).
  Validate against the phase 0 spread. A comparison across independent posteriors still needs its own error estimate.
- For [population targets](bayesian-workflow-plan.md#compare-the-same-population-quantity), check the reference grid
  in Modeling, then evaluate it within each adapter. Test unequal cell counts and unequal posterior weights together.
- Keep a predictive refit inside its study. Record the training split, deletion unit, target, seeds and failures for
  [influence checks](bayesian-workflow-plan.md#measure-influence-by-refitting). Keep the history of a sequential
  update separate from both deletion and replication.

**Exit test for each extension.** Check an independent numerical example in both languages, round-trip all added
settings and exercise at least one unsupported comparison. For a single-run error estimate, verify its calibration
across repeated fits and its failure behavior when the relevant tail is unresolved.

## Phase 5. Support research workflows

**Depends on phase 3 and method-specific validation.** Add planned sensitivity families, prospective power and coverage
simulation, prior calibration, registry-ready methods text, machine-readable result tables and optional RO-Crate and
ArviZ links. Preserve the full set of alternatives and their statuses. Keep external registration and publication
explicit user actions.

Divide the [workflow extensions](bayesian-workflow-plan.md#preserve-what-changed-and-why) into independent changes.

1. Link attempts to their parent records and declared alternatives. Compare prior scales 0.5, 1 and 2 at the original
   age-12 profiles. Preserve a failed fit and an extra exploratory revision, with the reason for each.
2. Use the [simulation examples](bayesian-workflow-plan.md#test-the-analysis-on-constructed-data) to specify a design
   experiment with a known answer. Require its generator, schedule, decision rule, failures and uncertainty in the
   measured rate. Adopt a shared runner only after testing a second model.
3. Produce the private table and redacted report from the same facts. Check that the public output omits row keys,
   per-unit scores, private digests, simulation truth and sampler starts. Test both directions of language exchange.

Only an extension that uses a phase 4 method needs that method. The basic history and disclosure work needs phase 3.

**Exit test.** A controlled-access example publishes a redacted report with enough metadata to locate the code and
request the data. A public synthetic example can be reproduced independently from the deposit. An external reader can
identify planned and exploratory analyses without consulting application logs.

## Verification on every release

| Test level | What to compare | Pass condition |
| --- | --- | --- |
| Deterministic | Canonical plan, expected grids, encoded design, targets and stream assignments | Exact agreement for the same input and supported configuration |
| Numerical | Coefficients, covariance, profile estimates and change | Independent tolerances plus [reference checks](statistical-replication.md#numerical-reference-procedure) of zero-bin weighting, interpolated endpoints and grid stability |
| Monte Carlo | Posterior means, event probabilities and quantiles | From phase 3, require disjoint simulations, diagnostics and phase 0 repeated-fit MCSE for all 12 targets. From phase 4, also validate public single-run estimates. Never replace a failing seed. |
| Independent study | Identity of the question and compatibility of methods | Validate the analysis and report the observed difference, whatever its sign or size |
| Interoperability | C# and F# exchange, legacy files, malformed inputs, trimmed builds | Both directions pass in fresh processes. Unknown settings cannot acquire invented defaults. |

Follow the repository’s public API baselines. Add new members to the applicable `PublicAPI.Unshipped.txt` and check
source compatibility from both languages. Only a release changes the shipped baseline. Use the pinned SDK with
`dotnet build Axiotypic.slnx` and `dotnet test --solution Axiotypic.slnx`. Keep short deterministic checks in ordinary
CI. Mark expensive calibration, coverage and external reference generation separately. Compare Release JIT and Native
AOT results and performance before making cross-platform guarantees. See the existing
[validation approach][validation-approach] and [posterior reference checks][posterior-reference-checks].

[validation-approach]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/docs/numerical-validation.md
[posterior-reference-checks]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/test/Axiotypic.Bayesian.Tests/PublishedPosteriorTests.cs#L197-L224
