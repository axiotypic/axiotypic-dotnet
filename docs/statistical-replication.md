# Replicating a statistical analysis in Axiotypic

**Design, partly built.** The types for a plan, a check, a run, a record, a replay and a public report exist in
`Axiotypic.Statistics.Modeling.Plans`. `WaldLogit` and `FrequentistComparison` exist in Regression, and `BayesianLogit`,
`NutsRecipe`, `CoefficientPrior` and `BayesianComparison` in Bayesian. The
[Modeling guide](../site/guides/modeling/plan-an-analysis.qmd) and the
[guide to Bayesian plans](../bayesian/Analysis-plans.md) say how to use them.

Make the scientific question portable across studies. Save a versioned `AnalysisPlan` before fitting, bind it
independently to each cohort, and record what each method actually did in an `AnalysisRun`. Keep the existing fit and
posterior files available for prediction and inspection.

Start with one complete example. Estimate the B versus A log odds ratio at age 12 in two independent synthetic cohorts,
using a binomial regression and a Bayesian model. The original 95% Wald confidence interval includes zero and the second
one excludes it. Yet the estimated change is only −0.103 log odds, with a 95% confidence interval from −1.970 to 1.764.
A useful replication report shows both the agreement in the point estimates and the uncertainty about their difference.

**Decision for the first release.** Support one end-to-end workflow across C# and F#, including failure cases, before
generalizing to every model. Preserve existing defaults, saved formats and random streams. Make analysis capture opt-in.

This design builds on the [shared statistical model](statistical-modelling.md#one-question-two-analyses) and the
[saved-file rules](saved-files.md). The [implementation plan](statistical-replication-plan.md) describes dependencies
and release checks. Section 4 illustrates the C# and F# APIs. Section 9 gives
[equivalent calculations with existing APIs](#9-equivalent-calculations-with-the-current-api) at a pinned source
revision.

Start with the [worked study](#2-the-worked-study), inspect the [contract sketch](#contract-sketch) or go to the
[cross-language example](#4-a-study-that-crosses-languages). The
[open science comparison](#8-open-science-guidance-and-prior-work) describes the decisions that remain with
investigators.

## 1. What travels from one study to the next

Use the [National Academies definitions](https://doi.org/10.17226/25303) to distinguish a rerun on the same inputs from
a new study of the same question. Give each operation a different entry point and different validation rules.

| Operation | Hold fixed | Allow to change |
| --- | --- | --- |
| Replay | Input snapshot, order, resolved design, model, settings and random streams | Execution environment only within the requested comparison policy |
| Independent replication | Scientific question, measurements, eligibility, coding rules, priors, estimator and reporting criteria | Participants, observed values, study ID, realized sample size within plan, prespecified adaptive transformations and seeds |
| Sensitivity analysis | Parent run and named question | Declared alternatives such as prior scale, missing-data policy or covariance estimator |
| Sequential update | Starting draws and evidence history | New evidence, weights, selection and moves |

A replication fits each cohort from scratch. Neither the first cohort’s coefficients nor its posterior inform the second
fit. A separately registered borrowing analysis can use a historical prior, but that changes the interpretation of the
comparison. A replay checks the calculation. A new study can legitimately find a different effect.

**What the software can establish.** Check plan versions, declared units, row identities where available, and which
transforms and priors were used. Record the investigator’s evidence about recruitment, intervention, timing and
independence separately. Disjoint file names or study-local IDs cannot establish independence.

## 2. The worked study

**Primary question.** Among otherwise comparable trials at age 12, how do the odds of success for group B compare with
those for A? Report B minus A on the log odds scale. This is a conditional association. A causal interpretation would
require a suitable study design.

Each cell contains successes out of a known number of independent Bernoulli trials. Each row covers distinct trials. The
original counts come from the repository example. The second set is an invented, independent-study fixture with a
different age range, row order and denominator. Both are synthetic. They illustrate the procedure and provide no
empirical replication evidence.

| Study and group | Ages in years | Successes in age order | Trials per age |
| --- | --- | --- | ---: |
| Original A | 8, 10, 12 | 2, 3, 4 | 10 |
| Original B | 8, 10, 12 | 3, 5, 7 | 10 |
| Original C | 8, 10, 12 | 4, 6, 8 | 10 |
| Replication C | 10, 12, 14 | 9, 13, 16 | 20 |
| Replication B | 10, 12, 14 | 11, 14, 17 | 20 |
| Replication A | 10, 12, 14 | 6, 9, 12 | 20 |

Require exactly one row per planned (group, age) pair. Declare the grid from the protocol before examining the input.
The original has A, B and C at ages 8, 10 and 12 with 10 trials per cell. The replication uses the same groups at 10, 12
and 14 with 20 trials per cell. Verify each denominator even if all counts are legal and the overall total matches. This
gives nine binomial contributions per study, representing 90 and 180 distinct trials. Repeated measurements on one
participant would require a different dependence model.

### Lock the scientific meaning

Set x = age in years − 10. Use an intercept, x, indicators for B and C with A as reference, and the two group-by-age
interactions. The six coefficient positions are intercept, age, B, C, age × B, age × C.

```text
Yᵢ ~ Binomial(nᵢ, pᵢ)
logit(pᵢ) = α + β xᵢ + γB Bᵢ + γC Cᵢ + δB xᵢ Bᵢ + δC xᵢ Cᵢ
θ = logit p(B, 12) − logit p(A, 12) = γB + 2 δB
L = [0, 0, 1, 0, 2, 0]
Δ = θreplication − θoriginal
```

**Why fix the origin?** The original sample mean is 10 and the new one is 12. Relearning the center changes the
coefficient for B to the effect at 12. Rebuilding the age-12 contrast still recovers the same likelihood question, but
independent standard normal priors on the recentered coefficients change the prior variance of θ from 5 to 1.
`BoundEstimand.UnitPriorVariance` gives that number for each study. To preserve the original prior under recentering,
transform its full covariance together with its mean. The example fixes the origin at 10 for both studies.

**Prespecified outputs.** Use maximum likelihood with model-based standard errors and a two-sided 95% Wald confidence
interval. Separately use independent Normal(0, 1) priors on all six coefficients, including the intercept, and report
posterior mean, 95% equal-tailed credible interval and probability that θ exceeds zero. The priors are illustrative.
Check implied probabilities across the full age range before adopting them for a real study. The two analyses use the
same trials and are two views of one study.

### Numerical examples for acceptance tests

| Quantity | Maximum likelihood | 95% confidence interval | Posterior mean | 95% credible interval |
| --- | ---: | --- | ---: | --- |
| Original θ | 1.239 | [−0.452, 2.930] | 0.917 | [−0.604, 2.488] |
| Replication θ | 1.136 | [0.345, 1.927] | 1.019 | [0.279, 1.789] |
| Change Δ | −0.103 | [−1.970, 1.764] | 0.102 | [−1.635, 1.804] |

The two estimated odds ratios are about 3.45 and 3.11. The probabilities that θ is positive are about 0.880 and 0.997
under the specified priors. The two methods give opposite signs for the small estimated change. Both intervals for the
change are wide. These data do not establish equivalence. The study would need a justified margin, declared in advance,
to evaluate practical equivalence.

**How to check these values.** The reference values come from independent numerical calculations. Axiotypic sampling
runs should fluctuate around the Bayesian targets. For the unrestricted logit interaction, fit a two-parameter line
within each group by Newton iteration at origin 12. Subtract the A intercept from B and add their inverse-information
intercept variances. The two standard errors are 0.862904 and 0.403527. The independent difference has SE 0.952595.

For the Bayesian check, let z be the group A intercept and slope at origin 10. Let d and e be the B and C deviations,
each an independent standard bivariate normal, as is z. Write Lg for each binomial likelihood and φ for that normal
density. Integrate over e first, then z.

```text
M(z) = ∫ φ(e) LC(z + e) de
p(d | y) ∝ φ(d) ∫ φ(z) LA(z) M(z) LB(z + d) dz
θ = d₁ + 2 d₂
```

### Numerical reference procedure

**1. Place the likelihoods on the grid.** Use double precision. For the main fixture set N = 1,024, H = 12 and h = 4H/N
= 0.046875. Use signed indices i and j from −N/2 to N/2 − 1 for the parameter pair (ih, jh/2). Use a fast Fourier
transform (FFT). Represent zero at FFT index 0 and wrap negative indices modulo N. Evaluate each group likelihood for
`|intercept| ≤ H` and `|slope| ≤ H/2`. Set it to zero outside that box. Evaluate φ on the full padded grid. Work in log
likelihoods and subtract a fixed maximum per group before exponentiating. Constant factors cancel on normalization.

**2. Integrate the nuisance parameters.** Convolve LC with the symmetric φ to get M. Set A(z) = φ(z) LA(z) M(z). Compute
the inverse FFT of `FFT(LB)` times the complex conjugate of `FFT(A)`. The sign matters because the integrand uses LB(z +
d). Multiply pointwise by φ(d). Retain the real part and check that any negative mass is consistent with rounding. On
this grid θ = (i + j)h. Sum along k = i + j without wrapping k, then normalize the resulting weights w[k] to sum to one.

**3. Compute the change.** Use the same h for both cohorts. For Δ use the linear convolution of the replication weights
and the reversed original weights, with zero aligned to zero. In indices, `wΔ[k] = Σᵢ wOriginal[i] wReplication[i + k]`.
Zero-pad for the full linear result if using an FFT. Normalize once more. Apply steps 4 and 5 separately to each of the
three sets of weights.

**4. Integrate across zero.** Treat w[k] as a quadrature weight for a continuous density sampled at kh. The zero bin
straddles the boundary. Use half its mass and a centered derivative correction to the trapezoidal cumulative
distribution function (CDF). Take weights beyond the grid as zero.

```text
mean = Σₖ (kh) w[k]
F[k] = sum(w[r] for r < k) + w[k]/2 − (w[k+1] − w[k−1])/24
Pr(θ > 0) = 1 − F[0]
```

**5. Invert the corrected CDF.** For p = 0.025 and 0.975 find the first k with F[k] ≥ p and set j = k − 1. Interpolate
the four CDF values `F[j−1]` through `F[j+2]` with a cubic Lagrange polynomial at local coordinates −1, 0, 1 and 2.
Bisect on [0, 1] for 50 steps and return (j + t)h at the final midpoint. Require a valid, increasing bracket and four
available nodes. If the interpolant is nonmonotone within the bracket, refine the grid and investigate before publishing
a fixture.

**Reference values for the 12 release checks.** The extra digits identify this particular grid and integration rule. Use
the rounded table above for scientific reporting.

| Quantity | Mean | Probability above zero | 2.5th percentile | 97.5th percentile |
| --- | ---: | ---: | ---: | ---: |
| Original θ | 0.916897163 | 0.879621553 | −0.603784498 | 2.488215560 |
| Replication θ | 1.018959532 | 0.996712708 | 0.278744512 | 1.788526405 |
| Change Δ | 0.102062369 | 0.549334335 | −1.635376432 | 1.804361301 |

Two shortcuts give detectable errors. Summing only positive bins gives 0.873434257 for the original probability. Taking
the first grid point at or above the required cumulative probability gives 0.28125 for the replication lower endpoint.
For each cohort use `Probability` and `Quantile` on retained draws. Use the
[product quantiles](#empirical-quantiles-for-the-change) for Δ. The half-bin correction and cubic interpolation apply
only to the continuous grid reference.

**Convergence.** Compare the main fixture to N = 512 with H = 12 and to N = 1,024 with H = 15. Across the two cohorts
and Δ, the largest absolute changes from the main fixture were below 0.000054 for endpoints and 0.0000071 for positive
probabilities. The wider check changes both domain and spacing. Archive the unrounded values for each grid and record
the larger absolute change for each target as its numerical sensitivity. This empirical check gives no rigorous error
bound. Keep it separate from the Monte Carlo error estimated by the
[repeated-fit check](statistical-replication-plan.md#test-only-monte-carlo-error-estimates).

## 3. Public API and package boundaries

**Keep one model definition.** Extend the named [RegressionFormula][regressionformula] factories to retain a typed
description beside their current binding delegates. Use the same builder, formula binder and design encoding for every
execution. A second formula language would create a second set of semantics to test.

| Owner | Public types | Responsibility |
| --- | --- | --- |
| Axiotypic.Statistics.Modeling | `AnalysisPlan`, `StudyData`, `SampleRule`, `BinomialGrid`, `RunRequest`, `ParentRun`, `ReanalyzedRun`, `BoundAnalysis`, `Estimand`, `Profile` | Specify inputs, bind a fresh `RegressionSpec`, resolve scientific quantities and validate alignment |
| Axiotypic.Statistics.Modeling | `MethodSpec`, `MethodValues`, `AnalysisRun`, `MethodOutcome`, `ReportedEffect`, `RunRecord`, `RunEnvironment`, `PlanDifference`, `PlanChange`, `StudyHistory`, `StudyAttempt`, `AttemptComparison`, `AttemptedEstimate`, `RunIssue`, `IssueScope` | Store immutable method descriptions, run facts, results and deviations without depending on either engine |
| Axiotypic.Statistics.Modeling | `Disclosure`, `AnalysisKind`, `PublicReport`, `PublicParentRun`, `PublicAttempt`, `WithheldItem` | Take what the authors release from a private record, and say what a reader can no longer check |
| Axiotypic.Statistics.Regression | `WaldLogit`, `CountFitOptions`, `MixedFitOptions`, `RefitPolicy`, `FrequentistComparison` | Resolve optimizer controls, compute estimates and tests, record refits and compare independent effects |
| Axiotypic.Statistics.Bayesian | `BayesianLogit`, `NutsRecipe`, `SamplingRecord`, `BayesianComparison` | Construct registered graphs, run NUTS, retain initialization and diagnostics, compare posterior quantities |
| Axiotypic.Numerics | Existing `PhiloxStreams` and saved-file infrastructure | Register permanent operation IDs, validate bounded input and support deterministic encoding |

In Modeling, the types in the table are in the namespace `Axiotypic.Statistics.Modeling.Plans`, except `Profile`, which
is in `Axiotypic.Statistics.Modeling`.

Both languages consume the same CLR types. Keep the F# computation expression as an optional way of building graphs. Use
static factories and explicit overloads with unambiguous parameter types. Provide array overloads for descriptors where
F# otherwise needs spans or generic numeric conversions. No process-wide registry or ambient random source is required.

### Contract sketch

These are member signatures in Modeling, grouped by declaring type. Existing types such as `RegressionFormula`,
`RegressionSpec`, `Contrast`, `Posterior` and `IReadOnlyDataFrame` keep their roles. The two method adapters in the
examples are the Wald method and the Bayesian method.

```csharp
// AnalysisPlan
static AnalysisPlan Create(string id, RegressionFormula formula);
AnalysisPlan WithUnit(string column, string unit);
AnalysisPlan WithSample(SampleRule rule);
AnalysisPlan WithEstimand(Estimand quantity);
AnalysisPlan WithPopulation(PopulationTarget population);
AnalysisPlan WithMethod(MethodSpec method);
PlanCheck Check(StudyData data, RunRequest request);
BoundAnalysis Bind(StudyData data, RunRequest request);
void Save(Stream destination, SavedFileLimits? limits = null);
static AnalysisPlan Load(Stream source, SavedFileLimits? limits = null);

// Profile
static Profile Empty { get; }
Profile With<T>(string name, T value) where T : notnull, IEquatable<T>;

// Estimand
static Estimand LogOddsRatio(string id, Profile first, Profile second);
Estimand AllowExtrapolation();

// PopulationTarget
static PopulationTarget Create(string id, string source, string unit,
    PopulationPrediction prediction, params PopulationCell[] cells);
PopulationTarget AllowExtrapolation();

// SampleRule
static SampleRule RequireComplete(string keyColumn);
SampleRule RequireBinomialGrid(
    string groupColumn, string valueColumn, string trialsColumn);

// BinomialGrid
static BinomialGrid Create(string[] groups, double[] values, int trialsPerCell);

// RunRequest
static RunRequest Original(ulong seed);
static RunRequest Replicate(RunRecord original, ulong seed, string evidence);
static RunRequest Reanalyze(RunRecord earlier, ulong seed, AnalysisKind kind, string reason);
static RunRequest Replay(RunRecord record);
bool IsReplay { get; }
RunRequest WithExpectedGrid(BinomialGrid grid);
RunRequest WithPlanChange(PlanChangeKind kind, string reason);   // Only for a replication
ParentRun? Parent { get; }
ReanalyzedRun? Reanalyzed { get; }

// ParentRun
string StudyId { get; }
string Revision { get; }
ulong Seed { get; }
string RowFingerprint { get; }
string? ObservedCellFingerprint { get; }
IReadOnlyList<PhiloxStreamRange> Streams { get; }
string Evidence { get; }
AnalysisPlan Plan { get; }
PlanChange? PlanChange { get; }   // Null if both runs have the same plan

// ReanalyzedRun
AnalysisPlan Plan { get; }
string StudyId { get; }
string Revision { get; }
ulong Seed { get; }
string RunFingerprint { get; }   // The ComputeFingerprint of the earlier record
string RowFingerprint { get; }
AnalysisKind Kind { get; }       // Planned or Exploratory
string Reason { get; }

// StudyHistory
static StudyHistory Create(params RunRecord[] records);   // Checks every link
StudyAttempt Primary { get; }
IReadOnlyList<StudyAttempt> Attempts { get; }
AttemptComparison Compare(string estimandId);

// StudyAttempt
int Number { get; }
RunRecord Record { get; }
string RunFingerprint { get; }
StudyAttempt? Earlier { get; }
IReadOnlyList<PlanDifference> PlanDifferences { get; }

// AttemptComparison
Estimand Estimand { get; }
IReadOnlyList<AttemptedEstimate> Estimates { get; }
IReadOnlyList<RunIssue> Notes { get; }   // Which methods share random numbers

// AttemptedEstimate
StudyAttempt Attempt { get; }
string? MethodId { get; }
ReportedEffect? Effect { get; }   // Null if Issue says why
RunIssue? Issue { get; }

// PlanChange
PlanChangeKind Kind { get; }   // PlannedAmendment or ExploratoryAnalysis
string Reason { get; }

// PlanDifference
static IReadOnlyList<PlanDifference> Find(AnalysisPlan earlier, AnalysisPlan later);
PlanPart Part { get; }
string? Name { get; }
string? Field { get; }
string? Earlier { get; }   // As JSON
string? Later { get; }

// MethodValues
static MethodValues Empty { get; }
MethodValues With(string name, double value);   // Also for bool and string
bool TryGetNumber(string name, out double value);   // Also TryGetBoolean and TryGetText

// MethodSpec
static MethodSpec Create(string id, string kind, int version, params string[] estimandIds);
MethodSpec WithSettings(MethodValues settings);
MethodSpec WithStreams(RandomStreamOperation operation, long count);
MethodSpec WithUnknownStreams();
MethodSpec WithCode(MethodCode code);
PhiloxStreamRange? FindStreams(ulong seed);

// MethodCode
static MethodCode Create(string source, string revision, string entryPoint);

// StudyData
static StudyData FromFrame(string studyId, string revision, IReadOnlyDataFrame frame);
StudyData WithUnit(string column, string unit);

// RunIssue
RunIssueCode Code { get; }
bool IsBlocking { get; }
string Message { get; }
string? Column { get; }
int? Row { get; }
string? EstimandId { get; }
IssueScope Scope { get; }  // Plan, Method or Comparison
string? MethodId { get; }

// PlanCheck
IReadOnlyList<RunIssue> Issues { get; }
bool IsValid { get; }
void ThrowIfInvalid();

// BoundAnalysis
RegressionSpec Specification { get; }
IReadOnlyList<RunIssue> Notes { get; }
BoundEstimand Resolve(string id);
BoundPopulation? Population { get; }
bool IsBlocked(string methodId);
AnalysisRun StartRun();

// BoundEstimand
Contrast Contrast { get; }
double UnitPriorVariance { get; }   // The sum of the squared weights
ProfileSupport First { get; }   // The rows and ranges observed near each profile
ProfileSupport Second { get; }
bool IsExtrapolation { get; }

// AnalysisRun
void Record(MethodOutcome outcome);
RunRecord Finish();

// MethodOutcome
static MethodOutcome Succeeded(
    BoundAnalysis bound, string methodId, ReportedEffect[] effects, MethodValues? details = null);
static MethodOutcome Failed(
    BoundAnalysis bound, string methodId, string reason, MethodValues? details = null);
static MethodOutcome Blocked(BoundAnalysis bound, string methodId, string reason);
static MethodOutcome Canceled(BoundAnalysis bound, string methodId);
MethodStatus Status { get; }
string? Reason { get; }
PhiloxStreamRange? Streams { get; }

// ReportedEffect
static ReportedEffect Create(
    string estimandId, EstimateKind kind, double estimate, double level, double lower, double upper,
    MethodValues? details = null);

// RunRecord
RunStatus Status { get; }
string RowFingerprint { get; }
string? ObservedCellFingerprint { get; }   // Null if the plan has no grid
RunEnvironment Environment { get; }
bool MethodSucceeded(string methodId);
ReportedEffect Effect(string methodId, string estimandId);
void Save(Stream destination, SavedFileLimits? limits = null);
static RunRecord Load(Stream source, SavedFileLimits? limits = null);

// RunEnvironment
static RunEnvironment Current { get; }
string LibraryVersion { get; }   // With the commit, if the build knew it
string Runtime { get; }
string OperatingSystem { get; }
string Architecture { get; }
int VectorBits { get; }   // 0 if .NET reports no hardware acceleration for vectors
```

`AnalysisPlan` is immutable. Each `With…` returns a copy with one more part and checks IDs with ordinal comparison. It
refuses to replace a unit, sample rule, estimand, population or method. Keep the bytes of each registered revision.
For a replication with a changed plan, record the reason and whether it was a planned amendment or an exploratory
analysis. A local save alone cannot prove preregistration.

`MethodSpec` holds a stable method ID, a versioned method kind, bounded data-only settings and the estimand IDs to
evaluate. The method factory produces the settings and its own adapter reads them. The shared layer checks the envelope.
An unrecognized method can be listed for inspection. Its adapter throws `NotSupportedException` for a version or a
setting that it does not know. Loading never runs arbitrary code.

For randomized methods the shared envelope includes a versioned description of how to map the request seed to streams.
`Check` and `Bind` can resolve the assignments without running the engine. The adapter verifies them against its actual
settings before drawing and records what it used. A mismatch blocks the method. Section 5 defines the comparison and
replay rules.

`Check` returns all issues in deterministic order without fitting. If the plan, the columns or the grid have a blocking
issue, it stops before the design and the estimands, because those answers would depend on rows that need correction. A
blocking issue has a scope. `ThrowIfInvalid` throws only for plan errors. `Bind` repeats the checks on the same
immutable snapshot, refuses plan errors and carries the other restrictions into the binding.

| Scope | Effect of a blocking issue |
| --- | --- |
| `Plan` | Reject the shared binding before either fit. Examples include bad trial counts, a missing required group and an unsupported primary contrast. |
| `Method` | Identify the method by `MethodId`. Its adapter returns `MethodStatus.Blocked` with the reason before calling the engine. Other methods can run. |
| `Comparison` | Preserve individual fits. Withhold the affected comparison and record why. A study independence concern applies to both methods. |

A run is single-use. `Record` rejects duplicate, foreign or unplanned outcomes. `MethodOutcome` refuses any status but
`Blocked` for a method that the check blocked. Record blocked outcomes explicitly. `Finish` preserves reasons,
distinguishes unattempted methods and returns `Partial` if only some methods succeeded. With no successes the run cannot
report success. `MethodSucceeded` checks the named method in the saved record. A blocked method has no estimate or
draws.

### Method adapters and results

Each adapter has a static `Plan` factory returning `MethodSpec`, and a static
`Run(BoundAnalysis bound, string methodId, CancellationToken cancellationToken = default)` returning a method-specific
result. Its `Outcome` is a `MethodOutcome`, which a run records, and its other members hold the objects of the engine.
The adapter verifies the method kind and version, builds the model from the bound specification and resolves each
declared estimand once. Neither adapter references the other assembly.

`WaldLogit.Run` exposes the original `RecordedFit<BinomialFit>` where fitting was attempted. `BayesianLogit.Run` exposes
the `SamplingRecord` and the `Posterior` if sampling completed, and only the record if it failed. Draws that fail the
limits in the plan keep their estimates, and the outcome says that the check failed. Blocked and canceled runs produce no
partial draws. Each outcome has the method ID, status, reason, streams, details and effects.
Reserve exceptions for invalid calls and corrupted input. Preserve engine diagnostics for attempted fits.

A `ReportedEffect` names the estimand and gives the kind of estimate, its value, the interval level and both bounds.
The plan defines the quantity and input units. `Details` holds method-specific values such as the Wald standard error.
A failed method records a reason and no effects. Population predictions use `BoundAnalysis.Population` separately.

### Scientific quantities

Construct a typed `Profile` from named, typed raw values. For a log odds ratio,
`Estimand.LogOddsRatio(id, first, second)` requires a logit model and defines first minus second. Bind profiles with the
study’s own schema. For equal offsets use `Contrast.Difference`. With different offsets carry the known offset
difference separately and shift the estimate and test target consistently. The first release rejects unsupported offsets
explicitly.

Retain the two source profiles, their order and units, the estimand scale, and the evaluated contrast. For a general
linear restriction preserve ordered weights, schema identity, row labels and targets. A raw coefficient vector binds
only to an identical design. Never reattach it based on column count or display labels. The [rank tests][rank-tests]
show a case where reconstructing a difference from weights alone loses information needed to assess estimability.

For a later `Estimand.ProbabilityDifference`, apply the inverse link to each prediction before subtraction. Bayesian
evaluation must use both predictions from the same joint draw and retain weights. Frequentist uncertainty requires their
joint covariance or a paired refit. For averaging over a population, save the reference grid, weights and their source.
Report when a new population changes the quantity being averaged.

### Binding and study identity

`StudyData.FromFrame(studyId, revision, frame)` snapshots the inputs. Require an explicit unit declaration or a
validated mapping for scientific variables. A unit is an assertion about a measurement. A conversion requires a named
transformation, its version and its parameters. Do not infer units from a column title.

`RunRequest.Original(seed)` records the first fit. `RunRequest.Replicate(originalRecord, seed, evidence)` carries the
original plan identity, private observed-cell fingerprint, recorded streams and investigator’s independence statement.
It supplies no coefficients or posterior draws. A plan other than that of the original run gives the blocking issue
`PlanChangeUnexplained`. `WithPlanChange(kind, reason)` accepts the change. Stream checks can still block individual
methods. The record holds both plans, and `PlanChanged` holds back each comparison that uses a changed part.
`PlanDifference.Find` lists what changed. `RunRequest.Replay(record)` restores the original grid and seed. Binding then
stops if the plan, the study, its version or its ordered rows differ from those of the record.
`ReplayComparison.Compare(original, replay, tolerance)` compares the new estimates. `BayesianLogit.Replay` also takes
the private sampling record of the original run. It blocks the method if that file does not belong to the run.
Prespecify the seed schedule or its derivation before examining outcomes. `RunRequest.Reanalyze(earlier, seed, kind,
reason)` analyzes the rows of an earlier run again, under a changed plan or with another seed. It carries the plan and
the hash of the earlier record, and the reason for another analysis. Binding stops if the study, its version or its rows
differ. The rows are compared in the columns of the earlier plan, so the new plan can use others. The same plan with the
same seed is a replay and is refused. The two runs share their data, so no comparison of independent studies accepts the
pair.

**Separate completeness from coverage.** `RequireComplete("cell")` checks required values and unique, nonmissing row
IDs. `RequireBinomialGrid("group", "age", "trials")` adds a portable requirement for a cohort-specific grid. Its second
column can be any numeric input, such as an age or a dose. `WithExpectedGrid` supplies the protocol’s immutable grid on
the request. `BinomialGrid.Create` requires nonempty lists of distinct group labels and distinct finite values, plus a
positive trial count. It copies the two lists. Binding checks for exactly one row per pair without building the full
grid. It compares group labels by ordinal equality and values in the declared unit, independently of row order.
Never derive expectations from the frame being checked. A new cohort may have its own prespecified grid.

An observation key identifies a row. A participant key may repeat across visits. A group key describes dependence, and a
permutation block describes exchangeability. Treat these roles separately. For resampling, keep source row identity and
selection position so repeated rows remain distinguishable. Preserve the map through `SelectRows`, `Without` and
`WithResponse`. A replacement response creates a new outcome identity.

Bind external cluster labels, holdout groups and permutation blocks by row key when available. A checked join rejects
missing, duplicate or extra keys. Preserve positional overloads for existing users and record unverified alignment.
Check overlap only in a shared key namespace. Subject overlap, shared controls or shared sites may invalidate
independent-study formulas even if rows differ.

## 4. A study that crosses languages

The C# program declares the plan once, saves it, fits the original study and records both results. The F# program reads
that exact plan and fits a new cohort. It never needs to translate a formula or retype a prior. Both programs run
locally with the same working directory for this example. Use fresh paths for each revision in a real project.

### C# — Define the question and run the original study

The first method reports two-sided Wald intervals using model-based covariance. The second constructs the binomial
likelihood from the same bound specification. `NutsRecipe` holds the algorithm settings shared by studies. The run
supplies the seed. Factories materialize all omitted defaults at plan creation, including the sampler’s starting rule,
diagonal adaptation, target acceptance, maximum depth and energy threshold.

```csharp
using System;
using System.IO;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;
using Axiotypic.Statistics.Bayesian;

var age = Formula.Continuous<double>("age", Center.At(10));
var group = Formula.Categorical<string>("group",
    Coding.Treatment("A"), new[] { "A", "B", "C" });
var formula = Formula.Binomial("successes", "trials")
    .On(Formula.Intercept + age * group, Link.Logit);

var at12 = Profile.Empty.With("age", 12d);
var effect = Estimand.LogOddsRatio("B-A-at-12",
    at12.With("group", "B"), at12.With("group", "A"));
// The age-12 effect requires support in both groups by default.
// A protocol allowing extrapolation would use effect.AllowExtrapolation()
// before adding the effect to the plan.

var plan = AnalysisPlan.Create("task-success-v1", formula)
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell")
        .RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(effect)
    .WithMethod(WaldLogit.Plan("wald",
        new CountFitOptions { MaxIterations = 50, Tolerance = 1e-9 },
        0.95, effect.Id))
    .WithMethod(BayesianLogit.Plan("nuts",
        CoefficientPrior.IndependentNormal(0, 1),
        new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 },
        0.95, effect.Id));

using (var file = File.Create("study.plan.json"))
    plan.Save(file);

// Fix the original cohort's design before reading its outcomes.
var grid = BinomialGrid.Create(
    new[] { "A", "B", "C" }, new[] { 8d, 10d, 12d }, 10);
var request = RunRequest.Original(4101UL).WithExpectedGrid(grid);

var frame = new DataFrame();
frame.Add(Series.Create(new[] { "o1","o2","o3","o4","o5",
    "o6","o7","o8","o9" }, name: "cell"));
frame.Add(Series.Create(new double[] { 8,10,12, 8,10,12, 8,10,12 },
    name: "age"));
frame.Add(Series.Create(new[] { "A","A","A","B","B","B",
    "C","C","C" }, name: "group"));
frame.Add(Series.Create(new[] { 2,3,4, 3,5,7, 4,6,8 },
    name: "successes"));
frame.Add(Series.Create(new[] { 10,10,10, 10,10,10, 10,10,10 },
    name: "trials"));

var original = StudyData.FromFrame("original", "v1", frame)
    .WithUnit("age", "year");
var check = plan.Check(original, request);
foreach (var issue in check.Issues)
    Console.WriteLine($"{issue.Scope} {issue.MethodId} {issue.Code} {issue.Message}");
check.ThrowIfInvalid(); // Only plan errors prevent binding.

var bound = plan.Bind(original, request);
var run = bound.StartRun();
run.Record(WaldLogit.Run(bound, "wald").Outcome);
var bayes = BayesianLogit.Run(bound, "nuts");
run.Record(bayes.Outcome); // Record a blocked method without starting NUTS.
if (bayes.Outcome.Status == MethodStatus.Blocked)
    Console.WriteLine($"NUTS blocked. {bayes.Outcome.Reason}");
var record = run.Finish();

// Keep the observed-cell fingerprint in the private run record.
using (var file = File.Create("original.run"))
    record.Save(file);

if (bayes.Posterior is { } draws)
{
    using var file = File.Create("original.posterior");
    draws.Save(file);
}
Console.WriteLine(record.Status);
```

`Profile.With` copies the profile, so the B and A profiles remain distinct. The cell ID is excluded from the predictors.
A deleted row such as `o8` fails coverage even if the eight remaining rows contain no missing values. An accidental
denominator of 11 fails the original trial-count rule even when the count is legal. The Bayesian adapter records θ as an
element of the named deterministic quantity `estimands`, preserving chain and draw indices. A failed method still
contributes a structured outcome to the run.

### F# — Load the plan and run the independent study

The protocol fixes ages 10, 12 and 14 and 20 trials per cell. The frame lists groups C, B, A. The reference group
remains A, the center remains 10 and both cohorts include age 12. The F# consumer needs the private original record and
plan to check for possible reuse. It does not need the original frame. With seed 9203 both methods may run. Try 4101 to
see a partial run with `StreamOverlap` on NUTS and a valid Wald comparison.

```fsharp
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression
open Axiotypic.Statistics.Bayesian

let plan =
    use file = File.OpenRead "study.plan.json"
    AnalysisPlan.Load(file)

let original =
    use file = File.OpenRead "original.run"
    RunRecord.Load(file)

let grid =
    BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.; 12.; 14. |], 20)
let request =
    RunRequest.Replicate(original, 9203UL,
        "Synthetic example with independent trials in each cohort")
        .WithExpectedGrid(grid)

let frame = DataFrame()
frame.Add(Series.Create(
    [| "r1"; "r2"; "r3"; "r4"; "r5"; "r6"; "r7"; "r8"; "r9" |],
    name = "cell"))
frame.Add(Series.Create(
    [| 10.; 12.; 14.; 10.; 12.; 14.; 10.; 12.; 14. |],
    name = "age"))
frame.Add(Series.Create(
    [| "C"; "C"; "C"; "B"; "B"; "B"; "A"; "A"; "A" |],
    name = "group"))
frame.Add(Series.Create(
    [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |],
    name = "successes"))
frame.Add(Series.Create(Array.create 9 20, name = "trials"))

let data =
    StudyData.FromFrame("replication", "v1", frame)
        .WithUnit("age", "year")
let check = plan.Check(data, request)
for issue in check.Issues do
    printfn "%A %A %A %s" issue.Scope issue.MethodId issue.Code issue.Message

check.ThrowIfInvalid() // Method and comparison issues remain on the binding.
let bound = plan.Bind(data, request)
let run = bound.StartRun()
run.Record(WaldLogit.Run(bound, "wald").Outcome)
let bayes = BayesianLogit.Run(bound, "nuts")
run.Record(bayes.Outcome)
if bayes.Outcome.Status = MethodStatus.Blocked then
    printfn "NUTS blocked. %s" bayes.Outcome.Reason
let replication = run.Finish()

let saveRecord () =
    use file = File.Create "replication.run"
    replication.Save(file)
saveRecord ()

match Option.ofObj bayes.Posterior with
| None -> printfn "Review %A" replication.Status
| Some draws ->
    use file = File.Create "replication.posterior"
    draws.Save(file)

let change =
    FrequentistComparison.Independent(
        original, replication, "wald", "B-A-at-12")
printfn $"{change}"
```

The following optional step runs only for two successful Bayesian fits with saved draws. A partial run may still support
the Wald comparison above. Test the saved method status before opening any posterior file. A stale file from an earlier
run cannot supply a missing result.

```fsharp
let loadDraws path =
    use file = File.OpenRead path
    ParameterDraws.Load<Posterior>(file)

if original.MethodSucceeded("nuts") && replication.MethodSucceeded("nuts")
   && File.Exists("original.posterior") && File.Exists("replication.posterior") then
    let posteriorChange =
        BayesianComparison.Independent(
            original, loadDraws "original.posterior",
            replication, loadDraws "replication.posterior",
            "nuts", "B-A-at-12")
    printfn "%A" posteriorChange
else
    printfn "Posterior comparison unavailable. Check the records and saved draws."
```

`BayesianComparison.Independent` verifies the draw identities and stream assignments again after reload. Both comparison
methods check study independence and return a typed outcome with estimates, interval definition and warnings or a reason
the comparison is unavailable. Never reconstruct a missing posterior from two rounded endpoints.

The [replication sample](../bayesian/samples/Replication/README.md) runs this example in both directions. It has a
finished pair of studies and one command that fits them again and checks every file. The
[sample for reports](../bayesian/samples/PublicReports/README.md) makes public reports of the same studies.

### Predict for one reference population

Suppose each study estimates a success rate of 0.2 in A and 0.8 in B at age 12. One study observes ten trials in
each group, the other ten in A and forty in B. Their sample rates are 0.50 and 0.68. To compare them for the same
mix of visits, take one A visit and three B visits from a fixed reference grid. Both predictions are then
$(0.2 + 3 \times 0.8) / 4 = 0.65$ per trial, or 2.6 expected successes in four visits.

Add this target to the age and group plan before saving it. The counts and source below are illustrative. Bind the
saved plan to each study's data and request. Use the same bound specification for the regression fit and for fitting
the Bayesian coefficient block named `beta`. Here `posterior` holds those joint draws.

```csharp
var at12 = Profile.Empty.With("age", 12.0);
var target = PopulationTarget.Create("rate", "Visit survey 2025", "visit", PopulationPrediction.ProbabilityPerTrial,
    new PopulationCell(at12.With("group", "A"), 1),
    new PopulationCell(at12.With("group", "B"), 3));
var bound = plan.WithPopulation(target).Bind(data, request);
var population = bound.Population!;
var fit = GeneralizedLinearModel.FitBinomial(bound.Specification).GetFitOrThrow();
var estimate = fit.EstimatePopulation(population);
var next = posterior.BeginUpdate();
next.Deterministic("rate", population.PopulationMean(next.FittedCoefficients("beta")));
var rate = next.Update()["rate"].Summary();
```

```fsharp
let at12 = Profile.Empty.With("age", 12.0)
let target =
    PopulationTarget.Create(
        "rate", "Visit survey 2025", "visit", PopulationPrediction.ProbabilityPerTrial,
        PopulationCell(at12.With("group", "A"), 1),
        PopulationCell(at12.With("group", "B"), 3))
let bound = plan.WithPopulation(target).Bind(data, request)
let population = bound.Population |> nonNull
let fit = GeneralizedLinearModel.FitBinomial(bound.Specification).GetFitOrThrow()
let estimate = fit.EstimatePopulation population
let next = posterior.BeginUpdate()
next.Deterministic("rate", population.PopulationMean(next.FittedCoefficients "beta")) |> ignore
let rate = next.Update().["rate"].Summary()
```

Regression combines the cell gradients before applying the joint coefficient covariance. Its standard error treats
the counts as fixed. Bayesian prediction converts each cell logit to a probability within a joint draw. For example,
if two draws give (0.2, 0.8) and (0.8, 0.2), their population rates are 0.65 and 0.35. With posterior weights 3 and 1
the mean is 0.575. Choose `ExpectedSuccesses` to get 2.6 and 1.4 per draw and a mean of 2.3.

For a custom model, pass one logit per cell in plan order to `PopulationMeanFromLogits`. A `Fitted` cell uses its
logit as supplied. For `NewGroup`, supply one fresh random intercept per draw, shared by all such cells. For
`AverageOverGroups`, supply several equally weighted intercepts conditional on that draw. For instance, if the
intercept is equally likely to be $-s$ or $s$, pass `Functions.Concat(-s, s)` as `freshEffects`. The mean of the two
probabilities integrates over that distribution exactly. For sampled effects check the integration error by increasing
their number. A fixed-effects regression cannot supply these effects and refuses either request.

Inspect `population.Support` and `population.IsExtrapolation` in each study. A cell outside the observed ranges
requires `target.AllowExtrapolation()` before binding. Even then the rows must determine every cell logit.
Call `population.RequireSameTarget(other)` before comparing predictions. A change to the counts, source, units or
prediction changes the question and prevents replay. The check leaves independence and study quality to the analyst.

### Measure Monte Carlo error for a study and its replication

Use `StudyPrecision` for one log odds ratio in the binomial example. Start with the plan that defines the profiles
for `B-A-at-12`, before adding methods. The following method fits independent standard normal priors on the
coefficients. It uses four NUTS chains with 1,000 warm-up and 2,000 retained transitions each. Set the two
tolerances before sampling. Here the probability above zero must have Monte Carlo standard error at most 0.01
and each endpoint of the 95% equal-tailed interval must have error at most 0.05 in log odds ratio units.

Use the original and replication data and expected grids from the worked study. Keep the plans, records and
posteriors together. The second fit needs the first record for the stream and study checks. It uses only the
second study's observations.

```csharp
var planned = plan.WithMethod(StudyPrecision.Plan("precision", "B-A-at-12", 0.01, 0.05));

(RunRecord Record, StudyPrecisionFit Fit) Fit(StudyData data, RunRequest request)
{
    var bound = planned.Bind(data, request);
    var run = bound.StartRun();
    var fit = StudyPrecision.Run(bound, "precision");
    run.Record(fit.Outcome);
    return (run.Finish(), fit);
}

var a = Fit(originalData, RunRequest.Original(4101).WithExpectedGrid(originalGrid));
var b = Fit(replicationData, RunRequest.Replicate(a.Record, 9203, "Disjoint cohorts")
    .WithExpectedGrid(replicationGrid));
var change = StudyPrecision.Independent(a.Record, a.Fit.Draws, b.Record, b.Fit.Draws, "precision");
```

```fsharp
let planned = plan.WithMethod(StudyPrecision.Plan("precision", "B-A-at-12", 0.01, 0.05))

let fit data request =
    let bound = planned.Bind(data, request)
    let run = bound.StartRun()
    let result = StudyPrecision.Run(bound, "precision")
    run.Record result.Outcome
    run.Finish(), result

let original, a = fit originalData (RunRequest.Original(4101UL).WithExpectedGrid originalGrid)
let request = RunRequest.Replicate(original, 9203UL, "Disjoint cohorts")
let replication, b = fit replicationData (request.WithExpectedGrid replicationGrid)
let change = StudyPrecision.Independent(original, a.Draws, replication, b.Draws, "precision")
```

Inspect each fit's `Outcome` and `Precision`, and the comparison's `Restriction`. For an available comparison,
`Positive`, `Lower` and `Upper` each give the estimate, unit, tolerance and either a Monte Carlo standard error
or a failure reason. A missing error always fails its tolerance. A successful fit can still have an unresolved
tail. Check divergences, chain mixing and model fit separately.

The plan stores the tail probability, both tolerances and the chain budget. Version 1 of `nuts-logit-precision`
fixes the priors and remaining sampler controls. The run stores the effect and its details, including the
estimator and the three results. For example, `lowerMcse` is present on success and `lowerFailure` on failure.
The method records a fingerprint of the ordered contrast draws. The comparison checks the records, the two
stream ranges and those fingerprints after reload. A weighted update cannot stand in for the original chains.

For each study, `ProbabilityPrecision` and `QuantilePrecision` use the retained chains. For the change,
`independent-chain-jackknife-v1` uses [every difference](#empirical-quantiles-for-the-change). Delete one chain
from the first study, keep the entire second study and recompute the statistic. Repeat for each chain, then
exchange the roles. For a study with $m$ chains, its contribution to the variance is
$(m-1)/m$ times the sum of squared deviations of its deletion estimates from their mean. Take the square root
of the sum of the two variance contributions. This allows unequal chain counts and uses no paired draw indices.

For each threshold the method also computes each draw's conditional probability over the opposite sample.
It requires five observations in the smaller tail on both the raw and effective scales of both studies.
A jump in the empirical distribution at an endpoint as large as its local probability error can also leave
that endpoint unresolved. The [repeated-fit check](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision)
compares these errors with the spread of individual fits.

## 5. Validation and inference contracts

### Binding rules

Treat transform policy as part of the plan and the numeric value as part of the run. `Center.At` never learns.
`Center.Mean` recomputes from each study. A later policy could learn once, on a designated derivation cohort, and write
a separate immutable calibration artifact. A replication would have to name that artifact. Never silently replace a
missing value with a new estimate.

| Condition | Independent replication | Exact replay |
| --- | --- | --- |
| Study ID or data revision changes | Require a new study identity and evidence for independence | Reject |
| Missing, repeated or extra pair, or wrong trials per pair | Reject against the new cohort’s declared grid | Require the original grid |
| Overlapping or unverifiable NUTS streams | Block NUTS only. Keep a valid Wald comparison available. | Require the recorded NUTS streams for exact sampling replay. |
| Order changes but keyed rows align | Rebind and record the order | Reject unless restored to the saved order |
| New units or category keys | Require an approved conversion or a new plan revision | Reject |
| Different learned center or divisor | Allow only under the stated policy and report the change to the implied prior | Require the recorded values |
| Missing required group or contrast outside the design row space | Reject the binding even with permission to extrapolate. | Require the same checks. |
| Rank loss with an estimable contrast | Enforce each method’s rank requirements. | Require the recorded rank policy and result. |
| Estimable profile outside the observed range | Require explicit permission on the planned estimand and report the extrapolation. | Require the recorded policy and support. |
| Changed method, prior, target, direction or level | Record as an amendment or sensitivity run and withhold unqualified comparison | Reject |
| Same observed cells under new local IDs or row order | Flag `SuspectedReuse` and hold both independent comparisons for investigation. | Require the original ordered data and study identity. |

Check the declared grid against the input before applying exclusions. In this complete-cell example every row must be
retained. Report `ExpectedGridRequired`, `MissingCell`, `DuplicateCell`, `UnexpectedCell` or `TrialCountMismatch` as
blocking issues. Duplicate observation IDs fail independently of duplicate pairs. Check count integrality and 0 ≤
successes ≤ trials separately. Do eligibility checks before learning any transform. Store original, eligible and
analyzed counts and reasons by stage. When exclusion is supported, apply one declared mask to all methods and reduced
models. A different analysis sample requires explicit labeling. Preserve step order to distinguish a predictor centered
before filtering from one centered afterwards.

Use structured issues such as `UnitMismatch`, `UnexpectedLevel`, `TransformLearned`, `StreamIdentityUnknown` and
`EstimandUnsupported`. Each has a code, a scope and whether it blocks. It gives the column, the row and the estimand as
separate values where they apply, so that a program does not read them from the text. The message says what was expected,
what was found and, where it is not obvious, what to do. It gives the row of a repeated key or of an unknown category,
and does not quote either. It can still quote a number from the study, so treat it as private. Never turn missing
diagnostics into zero.

### Estimability and extrapolation

Validate required groups first. Resolve the contrast through the bound profiles and test whether it lies in the design
row space using the declared rank tolerance. In this workflow a missing required group or a primary contrast that fails
this test blocks the plan. A proper prior can supply information about a missing slope, but it cannot establish that the
data identify the contrast. Check each method’s rank requirements separately. For example, the declared `FitBinomial`
path requires full rank even if a particular contrast survives rank loss.

Only then check the age range within each group used in the contrast. By default each age must lie within its group’s
observed range, including endpoints. `AllowExtrapolation()` returns a new estimand with that range restriction relaxed.
Save the flag in the plan and report the affected profiles, observed ranges and decision. The flag never overrides
required groups, estimability or method restrictions.

| Complete A/B/C grid | Rank | B minus A at age 12 | Binding decision |
| --- | ---: | --- | --- |
| Age 10 only | 3 | The slope difference is unidentified. | `EstimandUnsupported` with either policy. |
| Ages 8 and 10 | 6 | Estimable, outside both ranges. | Refuse by default. Permit with the flag and report extrapolation. |
| Ages 8, 10 and 12 | 6 | Estimable, at the upper endpoint. | Permit under the default policy. |

Use each case’s own expected grid. In the rank-3 case all three age columns vanish and `L = [0, 0, 1, 0, 2, 0]` still
needs the age-by-B coefficient. In the tests check the original profile contrast with
[`DesignRank.IsEstimable`][estimable] before inspecting any fit result.

### Frequentist methods

1. Introduce `CountFitOptions` and `MixedFitOptions` overloads. Keep existing signatures and defaults. Expose requested
   and effective settings on the resulting fit and run, including iteration limits, rank policy, stopping criterion,
   method, factorization, singularity and numerical fallbacks. Mixed fits can resolve `Automatic` to REML or Laplace and
   cap tolerance at 0.2. Record the actual decision, including the preliminary fixed-effect fit.

2. Add explicit `RefitPolicy` values for `LibraryDefaults`, `InheritObserved` and `Explicit`. Existing calls retain
   documented default behavior. A planned bootstrap resolves settings separately for the restricted and full fits and
   for any preliminary fit. Carry the same policy into BCa delete-one fits. Reject impossible inheritance from legacy
   artifacts with unknown settings.

3. Record the restriction, target, covariance estimator, cluster partition, reference distribution, degrees of freedom,
   small-sample adjustment, interval type, level, alternative and multiplicity policy. Distinguish HC3, clustered
   inference, Satterthwaite and Kenward–Roger even when coefficients agree.

4. For resampling store requested budget, actual number evaluated, exact enumeration flag, method, blocks, tie rule,
   tail count, failed replicate indices and statuses. Preserve the existing NaN and sensitivity bounds when replicates
   fail. Keep Monte Carlo uncertainty separate from bounds induced by failures.

These changes address [default bootstrap controls][default-bootstrap-controls], [mixed refits][mixed-refits] and
[grouped errors][grouped-errors]. A loaded fit still needs training rows for new refits and covariance calculations. The
run record preserves already-reported results without fabricating that access.

### Bayesian methods

1. Preserve the declared likelihood, ordered parameters, priors, parameterizations, transforms and derived quantities.
   For the first registered logit model, map exactly one prior to each expanded coefficient and validate that the six
   entries cover the design once. Record offsets and the order of observed and predicted factors where applicable.

2. Resolve `NutsRecipe` plus the operation seed to `NutsOptions`. Example defaults are adaptive diagonal mass, target
   acceptance 0.9, depth 10, energy threshold 1000, automatic first step size and randomized starts. Store
   initialization rule version, attempt counts and any user-supplied unconstrained starts in a private attachment. A
   digest alone cannot replay custom starts. A generated start consumes stream values. Replaying it as a supplied
   position would shift the warm-up stream.

3. Carry [per-chain warm-up results][per-chain-warm-up-results] through [posterior projection][posterior-projection]
   into `SamplingRecord`. Retain final step size, inverse mass, mass updates, acceptance, divergences and depth hits
   separately from retained transitions. Record worker count as execution context. Preserve the
   [current independence of posterior files from worker count][worker-count].

4. Report rank-normalized R-hat, bulk and tail ESS, mean Monte Carlo SE, divergences, depth hits and chain energy
   diagnostics. For each cohort, [estimate Monte Carlo error](../bayesian/samples/Precision/README.md) for the
   probability of a positive contrast and both interval endpoints. Report the reason when an error is unavailable.
   [Compare each error with the spread of individual fits][calibration]. Reserve the spread divided by the square
   root of the repeat count for the average. Keep the separate repeated-fit check for the change across cohorts.
   Require a prespecified response to warnings, such as reporting a flagged estimate and recording a longer run
   separately. Keep every attempt.

5. Give every evidence batch a parent run, data reference, seed, operation, effective update number, smoothing choice
   and weight diagnostics. Record expansion, selection, tuning, moves and repeated or discarded draws. Keep this history
   outside the current saved posterior. For arbitrary graph code, require a versioned source reference, input manifest
   and replay entry point. Mark it as source-dependent. Never deserialize closures.

[calibration]: ../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision

### Reproducible streams

Use [PhiloxStreams][philoxstreams] for regression as well as Bayesian sampling. Preserve each current high word
verbatim, use run zero and the existing zero-based child index. The four permanent identifiers are `0x42535450` for
fixed parametric bootstrap, `0x50414952` for pairs, `0x5045524D` for regression permutations and `0x4D495842` for mixed
parametric bootstrap.

**Identify the random stream, independently of the study.** Save the generator scheme, unsigned seed, operation ID, run
index and child index for every logical job. A compact interval of child indices is sufficient for contiguous chains.
Record the algorithm version and initialization separately. [NutsSampler][nutssampler] uses [Philox][philox] with
operation `BayesianFit` (1), run zero and children 0 through chains − 1. Study IDs, different data, worker counts and
custom starts do not create fresh streams.

**Check the intersection twice.** Before an independent fit, `Check` and `Bind` compare resolved assignments with the
parent record. The same scheme, seed, operation and run with any common child gives `StreamOverlap`. Four chains versus
two can overlap. Missing, inconsistent or incomparable metadata gives `StreamIdentityUnknown`. Never silently change a
seed.

Both issues block only the affected randomized method. The outcome of `BayesianLogit.Run` is `Blocked` with the issue before
initialization or sampling. Record zero sampler calls, no posterior and no Bayesian estimate. With a successful Wald
fit, `Finish` returns `Partial`. Where study independence and Wald diagnostics hold, `FrequentistComparison.Independent`
still returns the change and interval.

After reload, `BayesianComparison.Independent` verifies both recorded assignments and posterior metadata even for
separately successful runs. If this check fails, preserve the individual estimates and withhold the independent Bayesian
comparison and its Monte Carlo error. Require verified history or a new run with disjoint assignments.

**Handle other run purposes explicitly.** Exact replay requires the original streams. A sensitivity run may
intentionally use common random numbers if the coupling is recorded and uncertainty calculations account for it. Exact
enumeration consumes none. For randomized comparisons allocate separate registered streams or explicit disjoint seeds.
Test stream words and entire replicate sequences. Stream checks address simulation dependence only. Study independence
still needs separate evidence.

## 6. What a replication report means

**Check compatibility before arithmetic.** Compare question ID and definition, unit, target population, direction,
scale, adjustment terms, transformations, eligibility rules and the relevant method settings, including priors. List
approved differences. Require the replication record to reference the original. Check both outcomes and diagnostics for
the requested method. A partial run can qualify. An unresolved study independence concern blocks both independent
comparisons. Preserve each available estimate and explain any withheld interval.

**Independent Wald estimates.** For the example, subtract the original estimate from the replication estimate. The
variance is the sum of the two estimated variances. Use the standard normal critical value at the requested level. With
overlapping samples the covariance term is essential, so that case needs an explicit joint method. A replication record
that does not name the original as its parent gives `NotAReplication` and no change. Small-sample, clustered and
bootstrap comparisons need their own reference distribution. Never subtract confidence interval endpoints.

**Independent Bayesian estimates.** Verify that the retained θ draws belong to the recorded runs. Use the product of the
two independent posteriors. Matching draw indices across studies does not create a pair. In release tests, repeat the
calculation with fresh, disjoint fits as described in the
[repeated-fit check](statistical-replication-plan.md#test-only-monte-carlo-error-estimates). For single-run uncertainty,
independently resample chains or contiguous batches within each study after verifying disjoint streams. Recompute the
product distribution for every resample. The two original simulations limit the effective sample size.

### Empirical quantiles for the change

For ordinary unweighted draws, use every replication draw minus every original draw, including duplicates. Let `d`
denote these differences in ascending order, with `N = nOriginal × nReplication`. The phase 0 reference and phase 3
adapter use the same [linear interpolation as ordinary draws][linear-quantile]. For probability `p` in [0, 1], use
zero-based positions.

```text
h = (N − 1) p
i = floor(h)
j = min(i + 1, N − 1)
Q(p) = d[i] + (h − i) (d[j] − d[i])
Pr(Δ > 0) = 1 − count(d ≤ 0) / N
```

A sorted search can select both adjacent order statistics without storing all pairs. Count ties with their full
multiplicity and use a wide integer for the product count. A single inverse step CDF selects only one order statistic.
Defer weighted draws until the dependence and quantile rules for them are defined.

**Acceptance case.** Original draws `[0, 2]` and replication draws `[0, 10]` give `[−2, 0, 8, 10]`. The 95% equal-tailed
interval is `[−1.85, 9.85]`. Exactly two differences are positive, so `Pr(Δ > 0) = 0.5`. The zero contributes to the
denominator only. The grid correction in section 2 never applies to these draws.

### Interpreting a comparison

**Prespecified interpretation.** Report uncertainty in each estimate and in Δ. If a meaningful difference margin m has
been justified, support a planned two one-sided equivalence test at α = 0.05 using a 90% confidence interval for Δ, or
report the posterior probability that `|Δ| < m` under the stated priors. These answer distinct questions. The example
declares neither a success threshold nor a margin. Never infer one from the observed estimates.

**Within-study predictive comparisons use different rules.** [ModelComparison.Compare][modelcomparison-compare] computes
paired LOO or WAIC differences on the same held-out units. Require matching observed responses, denominators, likelihood
kind and grouping, plus aligned observation identity for verified comparisons. Different predictor matrices are allowed.
Keep the existing refusal on unverifiable reloads. Independently recruited cohorts must not enter this paired API.
[Compare two models of one study](../bayesian/Analysis-plans.md#compare-two-models-of-one-study) shows how to do this
for two plans. The plan can also say [what a score leaves
out](../bayesian/Analysis-plans.md#record-a-score-and-what-it-left-out), a row or a group, and the record then has the
score.

**Sensitivity analysis.** Give each prespecified alternative a stable ID and parent plan. Link its run to the first one
with `RunRequest.Reanalyze`. Refit with independent Normal(0, 0.5) or Normal(0, 2) coefficient priors, for example,
while retaining the same profiles. Report every estimate and failed run together, as `StudyHistory.Compare` lists them.
The [sample with four priors](../bayesian/samples/PriorScales/README.md) does this and sets local sensitivities beside
the refits. Repeating a seed checks replay. Changing a seed checks numerical stability. Altering a prior checks
sensitivity. A second cohort checks replication.

## 7. Persistence, verification and disclosure

Keep the existing `.fit` and `.posterior` formats intact. A separate plan and run record can evolve without adding
unknown fields to strict readers. The plan describes intent. The record contains resolved settings and references to
artifacts. Existing files remain usable without either sidecar. An old fit with no run record has unknown provenance.

### Files and identity

| Artifact | Minimum contents | Default handling |
| --- | --- | --- |
| `study.plan.json` | Format and version, study question, allowed inputs, eligibility, formula, transform policies, estimands, inference methods and reporting rules | Shareable after review |
| `study.run` | Plan, purpose, study and revision, parents, expected grid and digest, private observed-cell fingerprint and version, ordered row digest, observed counts and discrepancies, transforms, stream assignments and verification, settings, outcomes, diagnostics, deviations and artifact digests | Private by default |
| Fit or posterior | Existing estimates, schema, posterior draws, supported diagnostics and optional likelihoods | Explicit save with current `TrainingData` classification |
| Restricted attachments | Source snapshots or controlled-access references, row maps, group assignments, custom starts and any sensitive calibration values | Separate access controls |
| `study.report.json` | Redacted summaries, methods, protocol and registry links, data access conditions, source and environment references, limitations | Preview before release. Never auto-publish |

The plan is strict UTF-8 JSON that people can review. The run record uses the
[layout with a checksum](saved-files.md#the-fields-of-a-run-record) that fits and posteriors have, and it holds the whole
plan. The following is an excerpt from the plan’s primary quantity. The
input names, treatment reference, units and fitted model live elsewhere in the complete plan. The
[saved-file rules](saved-files.md#the-fields-of-an-analysis-plan) show all of it.

```json
{
  "id": "B-A-at-12",
  "kind": "logOddsRatio",
  "first": { "age": 12, "group": "B" },
  "second": { "age": 12, "group": "A" },
  "allowExtrapolation": false
}
```

The kind fixes the direction, first minus second, and the population, which is the two profiles. A field for either could
hold only one value. The version of the plan covers its estimands. Add a role, such as primary, together with the first
rule that uses it.

- **Canonical encoding.** Fix field order, ordinal key comparison, ordered arrays for terms and levels, and invariant
  round-trip numeric representations. Represent 64-bit seeds as decimal strings in the new JSON contract. Use explicit
  unavailable states for undefined statistics. Reject duplicate fields, unknown versions, invalid lengths and
  out-of-range values. Use explicit readers and writers for trimming and Native AOT.

- **Provenance.** Record the library build and source revision, consumer code revision and dirty state if supplied, .NET
  SDK and runtime, OS, CPU architecture, numerical backend, JIT or AOT, worker settings and the dependency lockfile
  reference. Capture values once per run. Machine paths and user names add privacy risk and little scientific value.
  `RunEnvironment` holds what the library can find out itself. It also has the vector width, because a sum with wider
  vectors adds its numbers in another order. It leaves out JIT or AOT, because
  `RuntimeFeature.IsDynamicCodeCompiled` is also false under the JIT if a project sets `PublishAot`.

- **Identity.** Retain separate digests for canonical plan bytes, original input bytes when available, the realized
  design including denominators, offsets and group codes, and the scoring target without predictors. Associate the named
  θ draws with a canonical quantity digest before finalizing the run. Verify actual data and draws against their
  recorded identities before replay or comparison. For private grids, retain the definition in a restricted attachment.

- **Coverage.** Fingerprint the declared grid in group and age order, including trials per cell. Different cohorts can
  share a design. Validate the grid independently of the observations.

- **Replay.** Fingerprint the typed analysis rows in input order including their row keys. Exact replay still requires
  the original order and identities even when a reordered copy has the same observed cells.

- **Reuse.** For the complete grouped binomial study, save a separate versioned fingerprint in each private run record.
  After validating cells and units, encode each observed `(group, age, trials, successes)` tuple with the same typed
  representation in both languages. Sort by ordinal group label and then numeric age in years. Include every tuple.
  Exclude row order, local cell IDs, study ID and revision. Use the same rule across studies and keep this digest out of
  publication exports.

- **Investigation.** During replication, `Check` and `Bind` compare the new fingerprint with the one in the parent
  record. Recheck the two records before independent comparison. A match raises `SuspectedReuse` even after a reversal
  and fresh IDs. Preserve the fits and withhold both independent comparisons pending a documented investigation.
  Identical aggregate counts can occur by chance. A mismatch cannot establish independence. If a fingerprint is missing
  or incompatible, report the check as unavailable and require separate evidence. Exact replay uses the ordered
  fingerprint.

- **Privacy.** Raw identifiers, custom initial positions, small-group statistics, rare categories, fingerprints and
  pointwise likelihoods can reveal information. Keep sensitive digests in the private record. Public exports should
  identify controlled-access inputs and missing verification capabilities. Honor the project’s
  [training-data classifications][training-data-classifications]. A checksum detects accidental changes. Authorship,
  independence and priority require separate evidence.

- **Public report.** `PublicReport` withholds by default, and `Disclosure` names each part to release. The report never
  has a fingerprint, of this study or of the earlier one. Its [file](saved-files.md#the-fields-of-a-public-report) is
  plain JSON, so that people can read it before they publish it. Rounding does not protect a small study. In the [worked
  study](#2-the-worked-study), three digits of the estimate and its limits fit the same 40 sets of counts as all the
  digits do. The report does not cover attached files. A report of a later analysis needs the whole `StudyHistory`. It
  lists every attempt and says which were planned and which were exploratory. It has no estimates from the others, and
  says so.

- **Compatibility.** Version the envelope and method payloads separately. Readers support released versions or return a
  specific unsupported-version error. Retain golden fixtures for each release. Unknown user-defined code requires a
  supplied implementation with its own identity. Never resolve executable types or fetch external artifacts merely by
  loading a manifest.

`ReplayComparison.Compare` gives a match, a mismatch or an inconclusive result for each method. In the same recorded
environment it accepts no difference. Between two environments the caller gives one tolerance for all methods. Across
platforms, specify numerical tolerances for deterministic calculations and distributional checks with diagnostics for
stochastic estimates. Comparing independent posterior means can use their combined MCSE when they estimate the same
target on the same data. Between-study comparisons use scientific uncertainty instead.

## 8. Open science guidance and prior work

### Where a library can help

The following recommendations inform the design. They do not confer registration, certification or journal compliance.

| Guidance | Action in Axiotypic | Responsibility outside the library |
| --- | --- | --- |
| [National Academies, 2019](https://doi.org/10.17226/25303) | Distinguish same-data replay from new-data replication. Report effect estimates and uncertainty. | Judge comparability of populations, measurement and conditions. |
| [OSF Preregistration template](https://github.com/CenterForOpenScience/osf.io/blob/develop/website/project/metadata/osf-preregistration-3.json) | Export hypotheses, variables, exclusions, missingness, transformations, models and inference criteria. Link planned and exploratory outputs separately. | Specify recruitment, blinding, sampling rationale, stopping rule and prior access to data. Deposit a dated registration before the relevant observations are inspected. |
| [Replication Recipe template](https://github.com/CenterForOpenScience/osf.io/blob/develop/website/project/metadata/brandt-prereg-2.json) | Save the original effect definition, estimate and interval. Generate a difference report and record prespecified evaluation criteria. | Explain changed instructions, materials, setting, participant populations and reasons those differences might matter. |
| [Transparency and Openness Promotion Guidelines](https://www.cos.io/initiatives/top-guidelines) | Produce explicit availability statements and cite data, materials, code, plan and results with persistent references. Label verification evidence and departures. | Determine applicable journal policy, arrange independent verification and preserve deposited versions. |
| [FAIR principles](https://doi.org/10.1038/sdata.2016.18) | Version machine-readable schemas and include identifiers, provenance, licenses and data access terms. | Curate metadata and maintain repositories. Sensitive data may require access controls. |
| [RO-Crate 1.2](https://github.com/ResearchObject/ro-crate/blob/main/docs/_specification/1.2/index.md) | Offer an optional JSON-LD inventory connecting plan, code, runs, artifacts and people. Retain the typed statistical definitions inside the crate. | Choose storage, access, citation and archival policies. Validate the export before claiming conformance. |

### Related implementations and design choices

Other projects already solve substantial parts of this problem. Axiotypic can reuse their conventions and interoperate
at specific boundaries.

| Project | Relevant capability | Consequence for this API |
| --- | --- | --- |
| [`DeclareDesign`](https://github.com/DeclareDesign/DeclareDesign) · R | Separates the model, inquiry, data strategy and answer strategy. Simulates designs to check bias, power and coverage. | Separate the estimand from the estimator. Later use the saved plan to drive prospective simulation. Keep recruitment and assignment design outside the GLM fitter. |
| [`emmeans`](https://github.com/rvlenth/emmeans) · R and [`marginaleffects`](https://github.com/vincentarelbundock/marginaleffects) · R and Python | Reference grids, contrasts, predictions, slopes and comparisons make model interpretation explicit. | Adopt profiles and reference grids. Add a pre-fit representation that can be rebound to independent schemas with the declared scale and averaging weights. |
| [`brms` update](https://github.com/paul-buerkner/brms/blob/master/man/update.brmsfit.Rd) · R | Reuses a fitted model with new data. Its documentation warns that data-dependent default priors are not automatically updated. | Require a prior policy and disclose the induced prior on the scientific target. Reserve posterior updating for new evidence in the same analysis. |
| [Patsy](https://github.com/pydata/patsy/blob/master/doc/stateful-transforms.rst) · Python and [`StatsModels.jl`](https://github.com/JuliaStats/StatsModels.jl/blob/master/docs/src/formula.md) · Julia | Patsy remembers transformations for predictions. StatsModels applies a data-derived schema to terms. | Retain the project’s existing separation between binding and prediction. Add a third explicit decision for replication, which may relearn some values and freeze others. |
| [Stan reproducibility](https://github.com/stan-dev/docs/blob/master/src/reference-manual/reproducibility.qmd) and [CmdStan CSV](https://github.com/stan-dev/docs/blob/master/src/cmdstan-guide/stan_csv_apdx.qmd) | Documents hardware and software dependencies, initialization, configuration, chain IDs, seeds, adapted step size and metric. | Preserve settings and warm-up records across high-level projection. Scope claims of exact replay to tested configurations. |
| [ArviZ](https://github.com/arviz-devs/arviz-base/blob/main/docs/source/how_to/ConversionGuideCmdStanPy.md) · Python | Converts inference results to labeled DataTree objects for downstream analysis. | Extend the [existing Axiotypic exporter](https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/arviz-export/README.md) with run and estimand references. Keep weight and diagnostic restrictions explicit. |
| [`ReplicationSuccess`](https://github.com/crsuzh/ReplicationSuccess) · R | Implements study planning and named criteria including the skeptical p-value. | Start with estimates and uncertainty. Offer named, independently validated evaluation methods later with assumptions and parameters in the plan. |
| [targets](https://github.com/ropensci/targets) and [`renv`](https://github.com/rstudio/renv/blob/main/vignettes/renv.Rmd) · R, [`DrWatson.jl`](https://github.com/JuliaDynamics/DrWatson.jl/blob/master/docs/src/save.md) · Julia | Track workflow dependencies, restore package environments and tag saved results with code state. | Export inputs and outputs suitable for existing workflows. Use .NET SDK pins and consumer lockfiles. Leave scheduling, environment restoration and repository management to their existing tools. |

**Where to invest.** The hardest part to recover from a collection of standard files is how a scientific comparison
became a particular set of encoded rows, priors and inference choices. Make that relationship explicit and testable
across C# and F#. A registration service, general workflow engine and public data repository can stay separate.

## 9. Equivalent calculations with the current API

These functions use the source APIs at [revision dea58ba7486c][revision-dea58ba7486c]. For phase 0, copy the namespace
imports and the corresponding `frame` construction block from section 4. Omit all plan, grid, request and run
calls. Reference the Numerics, Modeling, Regression and Bayesian projects from the same source revision. Run each
language with both frames, passing `false` for the original and `true` for the replication.

These helpers cover the two fixed frames. They check coverage and the profile contrast before fitting. The private run
record, reuse check and independent comparison belong to the layer in sections 3–7. Use the other grids from
section 5 as separate binding tests with their own expected cells.

Pass the current cohort’s seed. For replication, also pass the verified original seed or use `null` in C# and `None` in
F# for unknown history. In these fixtures the scheme, operation, run and chain range are fixed. Verify the recorded
`Posterior.Seed` values against the schedule. For other settings compare full stream assignments. A language replay of a
cohort keeps that cohort’s seed.

Invalid data and failed fits throw in these short examples. A stream problem returns the Wald estimate and a reason
without calling the sampler. Run the replication with 9203 and parent 4101 for both estimates. Repeat with 4101 or an
unknown parent seed to exercise each blocked case. Each listing ends with the four-difference check from section 6.
These tiny arrays are independent of the sampled data.

### C# — Shared core calculation

```csharp
static void CheckFixture(IReadOnlyDataFrame data, bool replication)
{
    var ids = data.RequireUniqueSeries<string>("cell");
    var groups = data.RequireUniqueSeries<string>("group");
    var ages = data.RequireUniqueSeries<double>("age");
    var trials = data.RequireUniqueSeries<int>("trials");
    var expectedAges = replication
        ? new[] { 10d, 12d, 14d } : new[] { 8d, 10d, 12d };
    var expectedTrials = replication ? 20 : 10;
    var seen = new System.Collections.Generic.HashSet<string>(
        StringComparer.Ordinal);
    var pending = new System.Collections.Generic.HashSet<(string, double)>();
    foreach (var group in new[] { "A", "B", "C" })
        foreach (var age in expectedAges)
            pending.Add((group, age));

    for (int i = 0; i < ids.Length; i++)
    {
        if (string.IsNullOrWhiteSpace(ids[i]) || !seen.Add(ids[i]))
            throw new InvalidDataException("Invalid or duplicate cell ID");
        if (!pending.Remove((groups[i], ages[i])))
            throw new InvalidDataException("Unexpected or duplicate cell");
        if (trials[i] != expectedTrials)
            throw new InvalidDataException("Wrong trials per cell");
    }
    if (pending.Count != 0)
        throw new InvalidDataException("Missing cell");
}

static (MarginalEstimate Wald, Posterior? Draws, string? BlockReason)
    Analyze(IReadOnlyDataFrame data, bool replication,
        ulong seed, ulong? parentSeed)
{
    CheckFixture(data, replication);

    var x = Formula.Continuous<double>("age", Center.At(10));
    var g = Formula.Categorical<string>("group",
        Coding.Treatment("A"), new[] { "A", "B", "C" });
    var spec = Formula.Binomial("successes", "trials")
        .On(Formula.Intercept + x * g, Link.Logit).Bind(data);

    var profiles = new DataFrame();
    profiles.Add(Series.Create(new[] { 12d, 12d }, name: "age"));
    profiles.Add(Series.Create(new[] { "B", "A" }, name: "group"));
    var rows = spec.Design.Schema.Transform(profiles);
    var delta = Contrast.Difference(rows, 0, 1, "B-A-at-12");
    var rank = DesignRank.Find(spec.Design);
    if (!rank.IsEstimable(delta))
        throw new InvalidDataException("The data cannot estimate this contrast");
    if (rank.Rank != spec.Design.ColumnCount)
        throw new InvalidDataException("This fit requires full rank");

    var fit = GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9)
        .GetFitOrThrow();
    var wald = fit.Estimate(delta)[0];

    if (replication && parentSeed is null)
        return (wald, null, "StreamIdentityUnknown");
    if (replication && seed == parentSeed)
        return (wald, null, "StreamOverlap");

    var model = new Model();
    var beta = model.Coefficients("beta", spec.Design.Schema,
        new Normal(0, 1));
    model.Observe("successes", spec, beta);
    model.Deterministic("theta", delta.Evaluate(beta));
    var draws = model.Sample(new NutsOptions(seed)
        { Chains = 4, Warmup = 1000, Draws = 2000 });
    return (wald, draws, null);
}

// With the original C# frame from section 4
var result = Analyze(frame, false, 4101UL, null);
Console.WriteLine(result.Wald.GetConfidenceInterval(0.95));
if (result.Draws is { } posterior)
{
    Console.WriteLine(posterior["theta"].Summary(level: 0.95));
    Console.WriteLine(posterior["theta"].Probability(t => t > 0));
    Console.WriteLine(posterior.Seed);
    Console.WriteLine(posterior.Divergences);
}
else
{
    Console.WriteLine(result.BlockReason);
}

// Check the product of two small samples separately from the fit.
double[] first = [0, 2], second = [0, 10];
var differences = new double[first.Length * second.Length];
int index = 0;
foreach (double r in second)
    foreach (double o in first)
        differences[index++] = r - o;

ReadOnlySpan<double> sample = differences;
Console.WriteLine(sample.Quantile(0.025));
Console.WriteLine(sample.Quantile(0.975));
double positive = Array.FindAll(differences, x => x > 0).Length;
Console.WriteLine(positive / differences.Length);
```

### F# — Same calculation on the independent cohort

```fsharp
let checkFixture (data: IReadOnlyDataFrame) replication =
    let ids = data.RequireUniqueSeries<string>("cell")
    let groups = data.RequireUniqueSeries<string>("group")
    let ages = data.RequireUniqueSeries<float>("age")
    let trials = data.RequireUniqueSeries<int>("trials")
    let expectedAges =
        if replication then [10.; 12.; 14.] else [8.; 10.; 12.]
    let expectedTrials = if replication then 20 else 10
    let seen =
        System.Collections.Generic.HashSet<string>(
            System.StringComparer.Ordinal)
    let pending = System.Collections.Generic.HashSet<string * float>()
    for g in ["A"; "B"; "C"] do
        for a in expectedAges do
            pending.Add((g, a)) |> ignore

    for i in 0 .. ids.Length - 1 do
        if System.String.IsNullOrWhiteSpace(ids[i]) || not (seen.Add(ids[i])) then
            failwith "Invalid or duplicate cell ID"
        if not (pending.Remove((groups[i], ages[i]))) then
            failwith "Unexpected or duplicate cell"
        if trials[i] <> expectedTrials then
            failwith "Wrong trials per cell"
    if pending.Count <> 0 then failwith "Missing cell"

let analyze (data: IReadOnlyDataFrame) replication
            (seed: uint64) (parentSeed: uint64 option) =
    checkFixture data replication

    let x = Formula.Continuous<float>("age", Center.At(10.))
    let g =
        Formula.Categorical<string>("group", Coding.Treatment("A"),
            [| "A"; "B"; "C" |])
    let spec =
        Formula.Binomial("successes", "trials")
            .On(Formula.Intercept + x * g, Link.Logit)
            .Bind(data)

    let profiles = DataFrame()
    profiles.Add(Series.Create([| 12.; 12. |], name = "age"))
    profiles.Add(Series.Create([| "B"; "A" |], name = "group"))
    let rows = spec.Design.Schema.Transform(profiles)
    let delta = Contrast.Difference(rows, 0, 1, "B-A-at-12")
    let rank = DesignRank.Find(spec.Design)
    if not (rank.IsEstimable(delta)) then
        failwith "The data cannot estimate this contrast"
    if rank.Rank <> spec.Design.ColumnCount then
        failwith "This fit requires full rank"

    let fit =
        GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9)
            .GetFitOrThrow()
    let wald = fit.Estimate(delta)[0]

    let sampling =
        match replication, parentSeed with
        | true, None -> Error "StreamIdentityUnknown"
        | true, Some first when first = seed -> Error "StreamOverlap"
        | _ ->
            let model = Model()
            let beta =
                model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
            model.Observe("successes", spec, beta)
            model.Deterministic("theta", delta.Evaluate(beta)) |> ignore
            let draws =
                model.Sample(NutsOptions(seed, Chains = 4,
                    Warmup = 1000, Draws = 2000))
            Ok draws
    wald, sampling

// With the independent F# frame from section 4
let wald, sampling = analyze frame true 9203UL (Some 4101UL)
printfn "%A" (wald.GetConfidenceInterval(0.95))
match sampling with
| Error reason -> printfn "%s" reason
| Ok draws ->
    printfn "%A" (draws["theta"].Summary(level = 0.95))
    printfn "Pr(theta > 0) %f" (draws["theta"].Probability(fun t -> t > 0.))
    printfn "Seed %A" draws.Seed
    printfn "Divergences %d" draws.Divergences

// Check the same product of ordinary draws.
let differences =
    [| for r in [| 0.; 10. |] do
           for o in [| 0.; 2. |] do
               yield r - o |]
let quantile (p: float) =
    Stats.Quantile<float>(System.ReadOnlySpan<float>(differences), p)
let positive = differences |> Array.filter (fun x -> x > 0.) |> Array.length
printfn "%f %f %f" (quantile 0.025) (quantile 0.975) (float positive / float differences.Length)
```

A real analysis must also inspect chain diagnostics, effective sample sizes, Monte Carlo errors, depth hits and
subject-matter plausibility before interpretation. Check the full coefficient vector as well as the target. The
project’s [F# graph example][f-graph-example], [logistic analysis][logistic-analysis] and
[regression expression tests][regression-expression-tests] are natural homes for executable checks. The numerical
targets above were calculated independently. Compile and execute the examples against the pinned .NET source as the
first validation step.

[estimable]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics.Regression/DesignRank.cs#L150-L163
[linear-quantile]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics/SpanPrimitives.Quantiles.cs#L223-L234
[regressionformula]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Modeling/Formula.cs#L233-L251
[rank-tests]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/test/Axiotypic.Numerics.Regression.Tests/DesignRankTests.cs#L450-L472
[default-bootstrap-controls]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics.Regression/README.md#bootstrap-a-nested-test
[mixed-refits]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics.Regression/MixedBootstrap.cs#L59-L88
[grouped-errors]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics.Regression/RegressionFit.cs#L152-L172
[per-chain-warm-up-results]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/src/Axiotypic.Bayesian/Sampling/NutsSample.cs#L33-L49
[posterior-projection]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/src/Axiotypic.Bayesian/Posterior.cs#L42-L74
[worker-count]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/test/Axiotypic.Bayesian.Tests/SavedPosteriorTests.cs#L444-L451
[philoxstreams]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics/PhiloxStreams.cs
[nutssampler]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/src/Axiotypic.Bayesian/Sampling/NutsSampler.cs#L59-L66
[philox]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/numerics/src/Axiotypic.Numerics/PhiloxStreams.cs#L42-L66
[modelcomparison-compare]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/src/Axiotypic.Bayesian/ModelComparison.cs#L115-L151
[training-data-classifications]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/docs/saved-files.md#training-data
[revision-dea58ba7486c]:
  https://github.com/axiotypic/axiotypic-dotnet/commit/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed
[f-graph-example]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/docs/design-graph.fsx
[logistic-analysis]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/docs/logistic-regression.fsx
[regression-expression-tests]:
  https://github.com/axiotypic/axiotypic-dotnet/blob/dea58ba7486cefd47cd2e751494b73cee64239a6aeab11eca23589297faac3ed/bayesian/test/Axiotypic.Bayesian.Tests/RegressionExpressionTests.cs
