# Categorical models and log-linear inference

This proposal extends [statistical models](statistical-modelling-plan.md) to cover the 15 chapters of Ronald
Christensen, [Log-Linear Models and Logistic Regression, third edition](https://doi.org/10.1007/978-3-031-69038-9)
(2025). Start with a labeled count table and a regular Poisson fit. Add inference only for sampling schemes and supports
that the caller can specify and the library can check.

Use the [S13 tracker](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) in the [workplan](workplan.md) for task
ownership, dependencies and status. The [worked checks](categorical-models-checks.md) map 68 method entries to 50
acceptance cases. Codes in these two documents have the prefix S13 in GitHub. A case can exercise several tasks. Each
task owns only its part of the case.

## Scope and order

The libraries supply much of the numerical machinery. A grouped binomial response can already answer a binary question
and a Poisson design can reproduce many fitted counts. Those fits alone cannot establish conditional covariance,
existence of finite estimates or validity of a selected model. Keep the experiment, estimability and failure information
with the result.

| Milestone | Inputs and review boundary |
| --- | --- |
| Regular tables | Start with A0, A1, T1, T2 and T3. Compare the eight cells and four grouped probabilities below. T4, L1 and Bayesian examples can proceed independently after A1. |
| Inference | I2 and I3 supply the common tests. Start margin fitting after T3, graph structure and support analysis after T2, maps after T1 and exact enumeration once the integer design and simple exact tests exist. |
| Specialized models | Develop nominal likelihood, score models, binary extensions and conditional inference against separate examples. Require support analysis for extended fits and searches that can encounter boundary models. |
| Qualification | Verify the reported numerical quantities before integrating figures. Review reference assumptions and packaging separately. Require evidence for each capability and each replication claim. |

Dependencies in each phase are direct implementation inputs. Phases group related reviews and can overlap. Coordinate
writes to shared files through the integrator. These are proposed review units, with one pull request for a small task
and two to four for a medium task.

### Work shared with other streams

| Use | Boundary |
| --- | --- |
| [Known covariance](https://github.com/axiotypic/axiotypic-dotnet/issues/816) | I4a uses diagonal weights. Only I4b needs shared whitening. Leave the time-series prerequisite with Regression. |
| [Normalized evidence](https://github.com/axiotypic/axiotypic-dotnet/issues/822) | B5 supplies probability priors, likelihood units and case deletions. B3 provides independent quadrature. Keep predictive mixtures in their own stream. |
| [Quantiles](https://github.com/axiotypic/axiotypic-dotnet/issues/1015) and [functions](https://github.com/axiotypic/axiotypic-dotnet/issues/1016) | Q1b verifies two statistical examples against the common layers. Q1a uses existing marks and numerical coordinates. |
| [Bayesian checks](bayesian-workflow-plan.md) and [replication](statistical-replication-plan.md) | Use the existing per-chain progress reports for recorded NUTS fits. Reuse draws, precision summaries, refits and replay. Grouped forecasting, study-level estimands and redaction stay with their owners. Follow the [Laplace decision](https://github.com/axiotypic/axiotypic-dotnet/issues/591) in B3. |
| [Content](content-implementation-plan.md) and [Plot](plotting-implementation-plan.md) | Use frame content and terminal figure export for examples. Keep gallery migration, rendering, output formats and generic marks outside the statistical implementation. |
| [Cancellation](cancellation-and-progress.md) | Test forwarding and cleanup in new fits. Leave measurement of active Regression refits to [S12](https://github.com/axiotypic/axiotypic-dotnet/issues/1001). |

## First milestone

1. **A0 and A1.** Review one regular result, one invalid result and one ambiguous boundary example in both languages.
   Freeze a synthetic table and a separate permission-aware manifest for Example 3.2.4. Record event, factor order,
   units and the intended sampling plan before coding.
2. **T1.** Accept a complete indexed table. Let A denote rollover, B ejection, C severity, with C varying fastest and
   severe last. Check N = 820 and AB totals 500, 49, 172, 99. Use opaque axis identities internally so multicharacter
   labels cannot be parsed as products.
3. **T2.** Expand `[AB][AC][BC]` symbolically into an intercept, three main effects and three pairs. Return coding,
   ordering and column recipes. Protect the full AB margin when fixing its totals.
4. **T3.** Check eight active cells, rank seven, estimability and reversible aliases using `DesignRank.Find`. Use the
   recorded Poisson fit. Compare the means (350.488829, 149.511171, 25.511171, 23.488829, 59.511171, 112.488829,
   19.488829, 79.511171), all three pair margins, G² .04332602889 and X² .04322558220 on one residual df. Solve the
   scalar no-three-way-interaction equation independently.

5. **Independent consumer.** Fit a grouped binomial with intercept, A and B to the four profiles. Compare each severe
   probability to the normalized pair of Poisson fitted counts and check equal G². Change the coding, reorder axes,
   inject an impossible positive cell and try a separated table. A successful first preview exposes no routine
   confidence interval for the failed fits.

The sample values above are rounded for review. Use an approved full-precision reference when implementing. In Z1 add
the same test from margins alone. In I2 verify a different covariance when AB totals are fixed. In M1 use this as the
binary limit of the nominal model.

## Packages and dependencies

The [contract decision](https://github.com/axiotypic/axiotypic-dotnet/issues/1037) defines one new library,
`Axiotypic.Statistics.Categorical`. Keep it unpublished until the package review. The [decision
record](https://github.com/axiotypic/axiotypic-dotnet/pull/1097) explains the package graph, binary compatibility,
support certificates and two language consumers. Existing Modeling and Regression consumers must retain their dependency
graphs.

| Scope | Location and responsibility | Dependencies and existing work |
| --- | --- | --- |
| NUM | `numerics/src/Axiotypic.Numerics` and `numerics/src/Axiotypic.Statistics`. Count laws, small rectangular tests and general numerical kernels | Reuse distributions, statistics, SVD and optimization. Leave table feasibility internal to CAT. |
| MOD | `Axiotypic.Statistics.Modeling.Tables` in `numerics/src/Axiotypic.Statistics.Modeling`. Immutable cells, sampling, support, generators and symbolic expansion | Keep the Modeling references to DataFrames, Numerics and Statistics. Produce coding and column recipes. No reference to Regression. |
| REG | `numerics/src/Axiotypic.Statistics.Regression`. Canonical fits, weighted projection, additional GLMs and binary tools | Consumes Modeling, Statistics, DataFrames, Numerics and Content. Use shared generalized least squares (GLS) for known covariance. Leave `CountSolver` internal. |
| CAT | `numerics/src/Axiotypic.Statistics.Categorical`. Rank, numerical basis, table inference, support and joint category fits | Depend directly on Modeling, Numerics and Regression. Leave Plot and Bayesian in consumers. Keep the existing packages independent of CAT. |
| BAY | `bayesian/src/Axiotypic.Statistics.Bayesian` and its F# companion. Priors, expressions, integration and diagnostics | Retain Modeling, Statistics, DataFrames, Numerics and GaussianProcesses. No runtime reference to CAT or Regression. Use independent consumers for cross-engine checks. Share link definitions only where a neutral representation is useful. |
| PLOT | `plot/src/Axiotypic.Plot` and consumer examples | Keep statistical fitting outside Plot. Pass coordinates, labels and reference lines. Reuse Axiotypic.Statistics.Bayesian.Plot in consumers and keep Raster optional. For directed examples only, Axiotypic.Causal.Plot can show standardized effects. |
| VAL | Owning family’s `test/<Project>.Tests`, `.FSharp.Tests`, `ReferenceValues/`, samples and `test/PackageConsumers` | Place ordinary tests with the owning library. Add C# and F# CAT tests. Put cross-engine consumers in a separate test or sample project. Keep external reference generators outside the test runtime. |
| INT | Integrator for shared build, filters, package checks, baselines and registration | Update `Axiotypic.slnx`, family filter, shared versions, streams and packaging as needed. Treat these changes as short, separate reviews. |

**Compatibility decisions.** Follow [the Family decision](https://github.com/axiotypic/axiotypic-dotnet/issues/49) and
the [statistical modeling plan](statistical-modelling-plan.md). Preserve `Family`, `Link`, `RegressionSpec`, existing
`FitResult<T>` behavior and the pairwise semantics of `SeriesFormula.Interaction` and `DesignMatrixBuilder.Interaction`.
Do not reuse a saved tag or silently change its meaning. New table objects stay in memory. Add serialization
only under a separate versioned design with old-file readers, unsupported-tag tests, explicit training-row availability
and cross-language round trips. Use the current plan namespace `Axiotypic.Statistics.Modeling.Plans`. Keep [the existing
replication example](https://github.com/axiotypic/axiotypic-dotnet/issues/491) stable.

**Solver and resource decisions.** Begin with bounded managed feasibility in Categorical. Use HiGHS only as an optional
independent reference. A native adapter, new runtime package or saved table format requires a separate decision. Test
primal witnesses and dual exclusions independently. An uncertain sign yields `Indeterminate`. Neither an integer search
nor a very small fitted value proves a forced zero.

Use checked arithmetic and explicit per-operation budgets. Default to 1,048,576 dense cells, 4,096 terms, 1,024
candidate columns and 256 MiB of estimated simultaneous buffers. Check these before expansion and allocation. Include
rank work and the unreduced design. Test each limit at and around its boundary. Treat the limits as starting values for
measurement. Do not claim a supported capacity from them.

**Current implementation anchors.** Read [design and coding](../numerics/src/Axiotypic.Statistics.Modeling/README.md), [model
reduction](../numerics/src/Axiotypic.Statistics.Modeling/RegressionSpec.cs), [count
solver](../numerics/src/Axiotypic.Statistics.Regression/CountSolver.cs), [fit
outputs](../numerics/src/Axiotypic.Statistics.Regression/CountFit.cs), [Bayesian model
graph](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md), [linear algebra](../numerics/Linear-algebra.md) and
[optimization](../numerics/Optimization.md).

## Proposed API contracts

Use the accepted names below to avoid collisions with Plot, MachineLearning, Bayesian, Causal and Modeling. The
signatures are sketches for new members. Exercise stable named parameters and overload selection from both languages
before fixing a baseline. The examples assume ordered `TableAxis` values, `long` counts and a caller token.

`LogLinearOptions.Counts` carries the existing `CountFitOptions`. In Categorical, read
`RecordedFit<PoissonFit>.Result.Value` and `Record`. Preserve missing data, rank deficiency, separation and
nonconvergence. Treat an empty union as a contract error. Expose `Regular`, `Extended` and `Failure` through a separate
`TableFitResult`. Only an explicit policy may request extension. Keep margins-only results separate.

### Regular table fit in C#

```csharp
// Counts are ordered by rollover, ejection, severity. Severity varies fastest.
var table = CountTable.Create(new[] { rollover, ejection, severity }, counts);
var model = GeneratorSet.Maximal(
    Generator.Of(rollover, ejection),
    Generator.Of(rollover, severity),
    Generator.Of(ejection, severity));
var plan = SamplingPlan.FixedBy(rollover, ejection);
var spec = LogLinearSpec.Create(table, model, plan);
var options = new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 1e-13 } };
TableFitResult result = LogLinear.Fit(spec, options, cancellationToken);
if (result is TableFitResult.Regular ok)
{
    TableFit fit = ok.Fit;
    var severe = fit.ConditionalProbabilities(severity);
    var inference = SamplingInference.From(fit);
    var smaller = spec.Reduce(Generator.Of(ejection, severity));
    if (LogLinear.Fit(smaller, options, cancellationToken) is TableFitResult.Regular reduced)
    {
        var test = TableComparison.Nested(reduced.Fit, fit, NestedStatistic.Pearson);
    }
}
```

### Same fit in F#

```fsharp
let table = CountTable.Create([| rollover; ejection; severity |], counts)
let terms =
    GeneratorSet.Maximal(
        Generator.Of(rollover, ejection),
        Generator.Of(rollover, severity),
        Generator.Of(ejection, severity))
let plan = SamplingPlan.FixedBy(rollover, ejection)
let spec = LogLinearSpec.Create(table, terms, plan)
let options = LogLinearOptions(Counts = CountFitOptions(RankTolerance = Nullable 1e-13))
let result = LogLinear.Fit(spec, options, cancellationToken)
match result with
| :? TableFitResult.Regular as ok ->
    Ok (ok.Fit.ConditionalProbabilities(severity))
| other -> Error other
```

Use F# arrays or overloads for variable-length axes, stable names and pattern matching on the same .NET result. Exercise
both languages against the package. A thin F# module or a `.fsi` change is warranted where an existing companion
improves ergonomics, especially Bayesian expressions. Keep one numerical implementation.

### Selected signatures for review

```csharp
// In Modeling. Factories validate dimensions, levels, support and sampling.
CountTable CountTable.Create(TableAxis[] axes, long[] counts, CellMask? support = null)
CountTable CountTable.Project(params TableAxis[] kept)
SamplingPlan SamplingPlan.FixedBy(params TableAxis[] axes)
LogLinearSpec LogLinearSpec.Create(CountTable table, GeneratorSet terms,
    SamplingPlan sampling, Offset? offset = null, int maxTerms = 4096, int maxColumns = 1024)
LogLinearSpec LogLinearSpec.Reduce(Generator term)
// Returns column recipes and cell mappings. Numerical rank belongs to the fitter.
TableDesign LogLinearSpec.Compile(CodingOptions? coding = null)

// In Categorical. Margins and observations have distinct result contracts.
TableFitResult LogLinear.Fit(LogLinearSpec spec, LogLinearOptions options, CancellationToken cancellationToken)
MarginFitResult Ipf.Fit(MarginProblem margins, IpfOptions options)
SupportResult SupportAnalysis.Find(SufficientStatistics input, SolveBudget budget)
TestResult TableComparison.Nested(TableFit reduced, TableFit full,
    NestedStatistic statistic)
CategoryResult MultinomialLogit.Fit(CategoricalResponseSpec spec, CategoryFitOptions options)
CategoryResult CumulativeLogit.Fit(CategoricalResponseSpec spec, OrdinalConstraints rules)
SearchResult Selection.Stepwise(LogLinearSpec start, SelectionRules rules)
ExactResult ExactConditional.Compare(ConditionalProblem reduced,
    IntegerStatistics additional, ExactTail tail, EnumerationBudget budget)
MapResult CorrespondenceAnalysis.Fit(CountTable table, MapOptions options)

// In Regression. The extended spec carries link, offset, weights and variance law.
ExtendedGlmResult Glm.Fit(GlmSpec spec, Dispersion dispersion)
ConfidenceSet InverseResponse.Fieller(LinearEstimatePair estimates,
    double targetOnLinkScale, double criticalValue, DoseTransform transform)

// In Bayesian. Probability anchors and observations are separate inputs.
ProfileProbabilityPrior ProfileProbabilityPrior.Create(DesignMatrix anchors,
    BetaDistribution[] probabilities)
// Link evidence uses the shared contract proposed in issue 822.
// Its public signature is deliberately left to that task.
```

The signatures describe argument and result shapes and omit implementation details. Follow the [cancellation and
progress design](cancellation-and-progress.md). Use synchronous token overloads for fitting, enumeration, search and
integration. When cancellation is observed, join workers, release rented storage and throw OperationCanceledException
with the original token. Separate a resource cap from cancellation. Require explicit choices for response event, class
order, code for omitted rows, tail, sampling, inference scale and any correction that changes the estimand. Preserve
seed and stream identifiers in stochastic results.

### Result and failure semantics

| Result | Required information | What the caller may do |
| --- | --- | --- |
| Regular table | Axes and IDs, active and structural masks, rank and aliases, coding, sampling, fit options, means, likelihood convention, residuals, df, iterations and maximum equation error | Request estimable effects and conditional or unconditional inference appropriate to the input. Expose small-expected-cell warnings. |
| Margin-only fit | Fitted means, support, sufficient inputs, rank, solver and error history | Report model-based functions and identifiable differences. Require observed cells or additional statistics for absolute G², Pearson, residuals or log-factorial constants. |
| Boundary fit | Witness, nominal support and rank, face support and rank, forced-zero map, surviving estimands, convergence diagnostics | Request finite functions on the face. Explicitly flag divergent coefficients and unavailable ordinary reference laws, even when face df is positive. |
| Invalid or inconclusive | Invalid input, unsupported sampling, infeasible constraints, separation, unidentified effect, ill conditioning, iteration limit, resource limit or unverified certificate | Explain the failing axis, term, state or solver residual. Never turn an incomplete calculation into a successful p-value or an apparently precise coefficient. |
| Category, GLM and search | Category labels, contrast basis, thresholds if any, scale convention, available likelihood information, selection trace, coding and prediction domain | Predict using the same schema. Reject unknown levels, nonmonotone probabilities and unavailable tests. Distinguish point estimates from valid uncertainty. |
| Exact and Bayesian | Ordering and conditioning, accumulated states or draw counts, mass, integration method, uncertainty, seed, chain or overlap diagnostics and reasons for incomplete results | Report a normalized complete law or label the estimate and its uncertainty. Do not present Monte Carlo output as exact enumeration. |

### Numerical decisions that protect the analysis

1. **Design and identity.** For m active cells, design rank r and q independent fixed totals contained in the design,
   residual df is m − r and the conditional parameter dimension is r − q. Fixed totals include one grand intercept or
   one baseline per positive stratum. Exclude zero-total strata from information with their original labels retained.
   Several overlapping conditional margins need explicit sufficient-statistic treatment. Preserve the source design and
   offset identity when using `RegressionSpec.Without` and `Compare`. For general reductions validate column spaces and
   common experimental inputs. `FitEstimable` alone cannot supply a likelihood or cell means.
2. **Covariance and testing.** Project through the estimable basis. For fitted counts in a fixed stratum subtract μμᵀ/N
   from the Poisson covariance block. For log means subtract 11ᵀ/N. Check fixed totals by multiplying the adjusted
   matrix by the constraint directions. Compare models with LR = G²(reduced) − G²(full) or nested Pearson = Σ(`μfull` −
   `μreduced`)²/`μreduced`. Test restrictions Cβ = d using an estimable null space and rank of the contrast. Save the
   hypothesis and reference law.
3. **Selection.** Rank on comparable likelihoods using −2ℓ + 2k with k matched to sampling. Record the chapter’s A − q =
   G² − 2df separately. With common null deviance D₀, R² = 1 − D/D₀ and adjusted R² = 1 − (D/df)/(D₀/df₀). Return
   undefined for zero denominators. Require a named full-model scale for Cₚ. Use the same support and nuisance terms
   along a path. The last-entered effect in a saturated model requires specified contrasts. Removing a generator can
   test a different hypothesis.
4. **IPF and finite estimates.** Start from the offset times a model-compatible positive array. For each marginal slice
   multiply by target/current. A zero target requires a support decision and a positive target with no usable cells is
   infeasible. Stop only after a full sweep meets all scaled margin tolerances and respect a maximum sweep count. For a
   general column x solve xᵀ(μ exp(δx)) = tⱼ with a safeguarded scalar solve. Require an explicit route for signed
   columns. Preserve a residual history even on failure.
5. **Support certificate.** Given A = Xᵀ and t = An, maximize each candidate mᵢ subject to Am = t and m ≥ 0 on legal
   cells. A positive feasible point proves inclusion. A dual vector with Aᵀy ≥ eᵢ and tᵀy = 0 proves exclusion. Check
   both against original units and certify small integer problems with rational arithmetic. Near a tolerance boundary
   report uncertainty. Recompute the independent basis on the union of possible positive cells. Never use a tiny fitted
   value as proof.
6. **GLMs and weights.** For mean μ, derivative dμ/dη and variance function V use working weight w(dμ/dη)²/V(μ) and
   working response η + (y−μ)/(dμ/dη), with the known offset handled once. Guard the domain in trial steps. Grouped
   binomial uses the trial count exactly once. Frequency weights replicate rows, precision weights affect variance, and
   exposure is a log offset. For gamma use V = μ² and canonical η = −1/μ. For known φ scale covariance by φ. For unknown
   φ expose Pearson/df and D/df with consistency caveats. Under the relevant assumptions compare nested models by
   (ΔD/Δdf)/`φ̂full`. A quasi fit has no ordinary likelihood AIC. Robust covariance is a separate option.
7. **Categorical likelihoods.** Work with logits relative to a reference class or a constrained basis. Normalize with
   log-sum-exp. Recover adjacent log odds by differences. Use shrinking denominators for continuation ratios and
   cumulative probability differences for ordered likelihoods. Check category order before prediction. For allocation
   subtract log class sample size, add log class prior and renormalize across classes. Distinguish class contrasts from
   identifiable population intercepts. For nonlinear scores fix location, norm and orientation on free axes and check
   Jacobian rank at the optimum.
8. **Exact tests.** Enumerate nonnegative integer n satisfying A₀n = t₀ with the specified structural zeros. Weight by
   exp(`offsetᵀn`)/∏nᵢ! when conditioning removes nuisance parameters. With no tilt use exact combinatorial weights for
   tiny tables, and stable log sums for larger tables. State how ties are resolved, using rational order comparisons
   where possible. Condition on the reduced statistic first and sum by the full statistic before ordering grouped
   outcomes. Require a finite feasible domain and a completed search.
9. **Geometry.** For Pearson residual matrix R = `UΣVᵀ`, plot U√Σ and V√Σ. For CA decompose R/√N and use inverse
   square-root mass scaling for principal coordinates. For MCA build the complete indicator matrix including every
   level. Check reconstruction, within-set distances, contribution sums and retained inertia. Use subspace projectors
   for repeated singular values. Cross-set distances lack a general interpretation.
10. **Bayesian computation.** For a square full-rank anchor matrix H draw independent probabilities p, then solve Hβ =
    g(p). In coefficient coordinates include the induced-density Jacobian. Use the simpler fractional logit kernel only
    when analytically equivalent. For prediction average the inverse link draw by draw. Compute both KL directions and
    symmetric Bernoulli predictive divergences over the stated profiles. Compute evidence by integrating the likelihood
    including its constants over a normalized proper prior. Use separate weights or refits for changing data and
    changing priors.

## Review units

The scope codes refer to the [package table](#packages-and-dependencies). Each task lists its proposed API or
deliverable, the checks required for review and the [case IDs](categorical-models-checks.md#chapter-index). External
issue numbers identify shared inputs.

## Phase 0

**[Apply the contracts and establish reference data](https://github.com/axiotypic/axiotypic-dotnet/issues/1025)**

Apply the contract decision and establish test ownership before exposing types. Keep access to a particular dataset off
the critical path for numerical development.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| A0 · Review categorical contracts and compatibility | INT, MOD, REG, CAT, BAY · S | Start here | C09 design |
| A1 · Establish categorical reference cases | VAL · S | A0 | C09 design |

### A0 Review categorical contracts and compatibility

[S13-A0](https://github.com/axiotypic/axiotypic-dotnet/issues/1037) · Decision record and two consumer sketches

Use Modeling for symbolic table definitions and Categorical for rank and inference. Preserve response and fit
hierarchies, schema identity, named parameters and saved tags. Compile immediate predecessor consumers in C# and F#,
test the unchanged binaries against the replacement package graph, then rebuild. Record pre-existing migration
exceptions separately.

### A1 Establish categorical reference cases

[S13-A1](https://github.com/axiotypic/axiotypic-dotnet/issues/1038) · CaseManifest and ReferenceResult in tests

Keep CaseManifest and ReferenceResult in the owning Regression tests. Use an original eight-cell table with unequal
profile totals, a separately keyed reading and independently derived fitted means. Pin axis and event order, support,
sampling, transformations, provenance, deterministic algorithm or seed, uncertainty and per-output tolerances. Keep C09
in a separate source checklist until source and measurement review permit a fixture.

A second reading detects a swapped level, transcription error and a changed denominator. The public suite runs offline
and contains no dependency on the book.

Check all cells, exact margins, denominators, ranks, residual degrees of freedom and rational identities. Require
absolute error at most 10⁻¹⁰ + 10⁻⁸ times the reference magnitude plus documented rounding error and maximum scaled
margin error at most 10⁻⁹. Reject incomplete provenance and interchange of synthetic and book evidence.

**Phase 0 acceptance.** A reviewed example manifest, a synthetic fixture, a baseline consumer and an explicit decision
on packages, solver and persistence scope.

## Phase 1

**[Fit a regular table end to end](https://github.com/axiotypic/axiotypic-dotnet/issues/1026)**

Start with the survey and injury examples. Use existing count regression to expose mistakes in coding, cell order,
totals and rank before writing another solver.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| T1 · Represent a labeled count table | INT, MOD, CAT · M | A1 | C01, C08, C09, C29 |
| T2 · Compile generators and sampling terms | MOD · M | T1 | C09, C11, C15, C29, C35 |
| T3 · Expose a regular Poisson route | CAT · M | T2 | C05, C09, C11, C14, C29, C38 |
| T4 · Complete finite count laws | NUM · M | A1 | C01, C02, C03 |

### T1 Represent a labeled count table

[S13-T1](https://github.com/axiotypic/axiotypic-dotnet/issues/1039) · TableAxis, CountTable.Create,
CountTable.FromFrame, Margin, Project, Reorder, SamplingPlan

Place immutable axes, sampling and support in Axiotypic.Statistics.Modeling.Tables in the existing Modeling assembly.
Copy long counts in last-axis-fastest order, retain original indices and use checked 64-bit products and aggregation.
Separate raw observations from keyed cells. Distinguish missing inputs, legal zeros, structural exclusions and empty
fixed strata. Put offsets on LogLinearSpec. Set up Categorical as a separate unpublished project with direct references
to Modeling, Numerics, Statistics and Regression.

Round-trip dense and keyed data. Check both observation-level aggregation and rejection of duplicate already-aggregated
cells. Test projection under permutations, unseen legal combinations, masks, empty strata, overflow and row provenance.

Check the 1,048,576-cell default before dense allocation. Verify that existing consumers acquire no Categorical
dependency and that no publication or saved tag is introduced.

### T2 Compile generators and sampling terms

[S13-T2](https://github.com/axiotypic/axiotypic-dotnet/issues/1040) · Generator.Of, GeneratorSet.Maximal,
LogLinearSpec.Create, Compile, Reduce

Compile symbolic terms in Axiotypic.Statistics.Modeling.Tables. Canonicalize axis sets, take hierarchical closure and retain
required conditioning margins. Return cell-to-row maps, coding and column recipes for arbitrary-order products. Preserve
the schema ownership of Modeling.Term and pairwise Interaction. Leave numerical rank, basis selection and aliases to T3.

Reference and sum coding span the same model, including triples. Test protected terms, unknown axes and invalid
reductions. Enforce limits of 4,096 distinct terms and 1,024 candidate columns before expansion. Verify that Modeling
has no dependency on Regression.

### T3 Expose a regular Poisson route

[S13-T3](https://github.com/axiotypic/axiotypic-dotnet/issues/1041) · LogLinear.Fit, LogLinearOptions.Counts,
TableFitResult, TableFit

In Categorical use DesignRank.Find to select an independent numerical basis, recording alias maps and the effective rank
tolerance. Build higher-order products through public design APIs. Call GeneralizedLinearModel.FitPoisson with the
explicit offset on RegressionSpec, CountFitOptions and the caller token. Read RecordedFit.Result.Value and Record.
Restore cell order and report rank, df, deviance, Pearson, convergence, margin errors and controls. Preserve each
failure and cancellation distinctly.

Check every cell of the injury example, both coding schemes and grouped-logit identity. Exclude unsupported boundary
inference. Verify failures for iteration and memory caps. Verify pre-cancellation, cancellation within an active fit and
no partially successful result.

Verify the 256 MiB default against simultaneous workspace, including the unreduced design. Exercise the regular,
separated, rank-deficient and iteration-limit paths. Keep ordinary and extended outcomes distinct and reject a default
or empty result.

### T4 Complete finite count laws

[S13-T4](https://github.com/axiotypic/axiotypic-dotnet/issues/1042) · MultinomialDistribution,
ProductMultinomialDistribution, CountMoments, ProportionInterval

Use existing binomial and Poisson distributions. Add stable log mass, sampling, normalization, marginal and conditional
moments and Wald, Wilson and transformed-logit intervals. Treat zero probability times positive count as impossible. Use
documented independent random streams.

Sum all masses on small supports. Validate covariance, deterministic limits, fixed totals, reproducible draws and
endpoint behavior. Include dispersion and mixture identities.

**Phase 1 acceptance.** An eight-cell example fits through the public API from C# and F#. Its four grouped logits agree
and an invalid analysis is rejected. Limit the preview to regular fits.

## Phase 2

**[Add sampling-aware inference and categorical statistics](https://github.com/axiotypic/axiotypic-dotnet/issues/1027)**

Separate the observation model from the conditional design. Build estimable contrasts and comparisons once for use by
selection, logits and diagnostics.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| I1 · Provide table summaries and asymptotic tests | NUM · M | T4 | C04, C05, C06, C08 |
| I2 · Make inference conditional on sampling | CAT · M | T3 | C09, C10, C15, C25, C35, C38 |
| I3 · Test restrictions and rank candidates | CAT · M | I2 | C04, C06, C08, C10, C11, C14, C22, C23, C35, C37 |
| I4a · Fit diagonal GSK and one-step estimates | REG, CAT · M | I2 | C13, C36, C37, C38 |
| I4b · Adapt GSK to shared covariance regression | REG, CAT · S | I4a, [816](https://github.com/axiotypic/axiotypic-dotnet/issues/816) | C36, C38 |

### I1 Provide table summaries and asymptotic tests

[S13-I1](https://github.com/axiotypic/axiotypic-dotnet/issues/1043) · TwoWayTable.Analyze, LocalOdds, PowerDivergence,
Partition, PairedTable, StratifiedTable

Reuse ChiSquaredTest and existing association statistics. Expose pooled and unpooled tests, log-odds intervals, Yule Q,
independence MLE, cell residuals, Lancaster–Irwin partitions, symmetry, marginal homogeneity, McNemar and
Mantel–Haenszel. Name corrections and tail rules.

Compare survey and paired results to hand formulas. Reproduce both one- and multi-df stratified hypotheses. Preserve
zero/infinite odds and undefined variance explicitly. Exact Fisher generalizes in X1.

Exercise ContingencyTableStatistics and pass continuityCorrection explicitly to ChiSquaredTest.Independence. Check
corrected and uncorrected values separately.

### I2 Make inference conditional on sampling

[S13-I2](https://github.com/axiotypic/axiotypic-dotnet/issues/1044) · SamplingInference.From, Estimate,
ExpectedCovariance, Contrast, Delta

Keep the fixed-total subspace and profile out nuisance terms. Compute actual Poisson, multinomial or product-multinomial
log likelihood with constants, effective parameter count, covariance of estimates and predicted means on requested
scales. Keep full and estimable coordinates distinct.

Conditioned grand and stratum totals have zero variance. Within-stratum log contrasts retain Poisson variance. Verify
derivative covariance, rank invariance, zero-total behavior and only estimable contrasts on aliases.

Cover independent Poisson, one multinomial total and disjoint fixed strata. For m active cells, design rank r and
fixed-total rank q require m − r residual degrees of freedom and r − q parameters. Test likelihood constants and
covariance null directions. Route overlapping constraints to a distinct conditional problem.

### I3 Test restrictions and rank candidates

[S13-I3](https://github.com/axiotypic/axiotypic-dotnet/issues/1048) · TableComparison.Nested, Modeling.LinearHypothesis,
ModelCriteria.From

For a common experiment support LR, joint Wald, efficient score and nested Pearson tests. Use a null-space basis for
linear restrictions, including nonzero right sides. Report df by subspace rank. Offer ordinary AIC, book A − q, deviance
R², adjusted R² and Cₚ with explicit reference model and scale. Include a worked square-table quasi-symmetry
restriction.

Prove numerical invariance to equivalent coordinates, intercept choice and column permutations. Refuse changed data,
offsets, masks, conditioning, weights, grouping, nonnested spaces and nonregular reference laws.

Accept two fitted models without implicit refitting. Reuse Modeling.Contrast and LinearHypothesis on their bound basis
and Regression comparisons only where identity checks hold. Check actual nesting after mapping both designs to the same
cells.

### I4a Fit diagonal GSK and one-step estimates

[S13-I4a](https://github.com/axiotypic/axiotypic-dotnet/issues/1049) · CategoricalWls.Fit, EmpiricalLogits.Fit, GSK
transformation adapter

Solve diagonal Grizzle–Starmer–Koch (GSK) fits with about 32 digits. The existing SVD has 16, which are too few if a
predictor, score or offset is large for its spread, such as a time stamp. Keep the transformation, reference weights,
forced columns, scale and residual meaning explicit. Include empirical logits and one working-response step. Leave
correlated covariance to I4b.

Reproduce drug SSE and its difference, analytic binomial and saturated variances. Fail raw logarithms at zero and
non-positive covariance directions. Expose the approximation used.

### I4b Adapt GSK to shared covariance regression

[S13-I4b](https://github.com/axiotypic/axiotypic-dotnet/issues/1050) · CategoricalWls.Fit with known covariance

Project singular delta covariance into the estimable space, then pass the positive definite system to the shared
whitening path in issue 816. Preserve unit scale and back-transform contrasts. Leave the general solver and its
prerequisites with Regression.

Match a hand-whitened correlated example and diagonal results. Check a redundant probability constraint, a nonestimable
direction and an indefinite covariance. Report the retained rank.

**Phase 2 acceptance.** Same fitted counts under compatible sampling plans, correctly different covariance and
likelihood. Verify GSK, strata, paired samples and interval edge cases.

## Phase 3

**[Fit from margins and handle zero cells](https://github.com/axiotypic/axiotypic-dotnet/issues/1028)**

Implement iterative proportional fitting (IPF) and support analysis independently of the regular IRLS path. Join them
once each passes small independent examples.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| Z1 · Fit from generating margins | CAT · M | T3 | C09, C11, C12, C15 |
| Z2 · Support the matrix form | CAT · M | Z1 | C09, C12, C35 |
| Z3 · Identify the support of the MLE | CAT · M | T2 | C12, C31, C32 |
| Z4 · Refit and report a boundary model | CAT · M | Z2, Z3, I3 | C29, C30, C31, C32 |

### Z1 Fit from generating margins

[S13-Z1](https://github.com/axiotypic/axiotypic-dotnet/issues/1045) · MarginProblem.Create, Ipf.Fit, SweepDiagnostics

Check support, overlapping margins, totals, offsets and initial log-linear form. Cycle multiplicative margin updates in
stable arithmetic. Test global errors after each full sweep. Allow sufficient totals without raw cells. Distinguish
incompatible, unresolved and empty slices.

Match IRLS on all supported positive examples. Reproduce a manual first sweep. Return means but suppress unsupported
goodness of fit for margins alone. A forced stop returns last errors and no successful fit.

Use a proposed default of 10,000 complete sweeps. Check all target margins after each sweep and preserve errors on a
capped stop.

### Z2 Support the matrix form

[S13-Z2](https://github.com/axiotypic/axiotypic-dotnet/issues/1051) · SufficientStatistics.Create, MatrixIpf.Fit

Accept X and Xᵀn with optional offset. Implement the book’s column updates for indicator designs. For signed or
nonbinary columns add a separately named coordinate solve with bracketing, slope checks and a log-domain step. Report
which method ran.

Match grouped margin cycling on dummy columns and IRLS on scored columns. Check column rescaling, redundant constraints,
inconsistent targets, nonpositive ratios and infeasible starts.

### Z3 Identify the support of the MLE

[S13-Z3](https://github.com/axiotypic/axiotypic-dotnet/issues/1046) · internal IFeasibilitySolver, SupportAnalysis.Find

Keep IFeasibilitySolver internal to Categorical. Screen zero margins, then use a bounded managed feasibility solver to
find primal witnesses and dual exclusions under Xᵀm = t on legal cells. Verify certificates independently in original
units, including a separate infeasibility certificate. Use small rational references. HiGHS is an optional independent
check. A runtime LP dependency requires a separate decision.

Match exhaustive tiny examples plus known continuous witnesses. Never infer an exclusion from slow convergence, a small
estimate or integer enumeration alone. Return Indeterminate if either certificate cannot be checked.

Test initial ceilings of 256 legal cells, 128 independent constraints and 100,000 pivots for the entire request. Check
the positive-margin opposite-corner example and require Indeterminate for unverifiable signs or certificates.

### Z4 Refit and report a boundary model

[S13-Z4](https://github.com/axiotypic/axiotypic-dotnet/issues/1052) · LogLinear.Fit with BoundaryPolicy.Extend,
ExtendedTableFit, SplitCategories

Opt in to support reduction, recompute rank and estimability on the face, refit by either solver, restore forced zeros
with distinct metadata. Keep nominal and face df. Add nested-category recoding and partition utilities.

Handle structural, sampling and extended zeros in the same input. Compare chapter 8 ranks and likelihood partitions.
Block ordinary χ² and finite coefficients for divergent directions. No automatic half-counts or penalization.

Only an explicit boundary policy may use a certified face. Preserve the separate Regular, Extended and Failure cases and
leave the margin-only result separate. Keep structural and forced zeros distinct in memory without adding file tags.

**Phase 3 acceptance.** Both solvers agree in the interior. Infeasible, boundary and unresolved inputs have different
results. The fitted face and structural mask remain distinct.

## Phase 4

**[Extend GLMs and binary regression](https://github.com/axiotypic/axiotypic-dotnet/issues/1029)**

Reuse the weighted factorization, then add links, scale propagation and binary analysis tools. Most work can start
alongside table inference.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| L1 · Introduce extended GLM contracts | MOD, REG · M | A1 | C04, C07, C14, C33 |
| L2 · Add links and positive continuous responses | REG · M | L1 | C19, C33 |
| L3 · Propagate scale through inference | REG · M | L2 | C03, C34 |
| L4 · Evaluate binary fits and subsets | REG · M | I4a, L1 | C07, C13, C37 |
| L5 · Invert a fitted curve | REG · S | L2 | C19 |

### L1 Introduce extended GLM contracts

[S13-L1](https://github.com/axiotypic/axiotypic-dotnet/issues/1053) · GlmSpec, MeanLink, VarianceLaw,
ObservationWeights, ExtendedGlmResult, Glm.Fit

Use a separate specification over the existing design, response adapters and offsets. Separate trials, frequency and
precision weights. Use a common internal working-response calculation and rank-aware factorization. Delegate unchanged
canonical cases.

Pin legacy likelihoods, predictions, diagnostics, failures, saved round trips and centered/scaled fits. Verify integer
frequency weights against replication and analytic precision weights against whitening.

Keep the closed Response and RegressionFit hierarchies, Family, Link and FitResult unchanged. Compile existing named
calls in both languages. Test consumers that import the Causal regression namespace.

### L2 Add links and positive continuous responses

[S13-L2](https://github.com/axiotypic/axiotypic-dotnet/issues/1054) · MeanLink.Probit, Cloglog, NegativeReciprocal,
GlmSpec.Gamma, Exponential, Quasi

Implement stable inverse, derivative, variance, unit deviance and likelihood contributions. Use domain-preserving step
control and explicit invalid-prediction errors. Add a validated in-memory custom link and variance path with explicit
capabilities.

Check derivatives in the tails, probit and cloglog against independent fits, weighted Gaussian parity and gamma analytic
means under identity, log and negative inverse. Verify exponential at dispersion one.

### L3 Propagate scale through inference

[S13-L3](https://github.com/axiotypic/axiotypic-dotnet/issues/1055) · Dispersion.Fixed, Pearson, Deviance,
ScaledInference.Compare

Return unit and scaled covariance, standard errors, contrast and prediction intervals, scaled statistics and appropriate
normal, t, χ² or F reference. Use the same full-model dispersion for nested estimated-scale tests. Flag dubious
asymptotics.

Check Poisson and grouped binomial examples with independent residual calculations. Reject nonpositive df, incompatible
scales, unsupported likelihood criteria and degenerate reference laws.

### L4 Evaluate binary fits and subsets

[S13-L4](https://github.com/axiotypic/axiotypic-dotnet/issues/1060) · LogitDiagnostics, Calibration.FixedBins,
CaseDeletion, SubsetSearch

Support grouped and individual prediction, association measures, fixed bins and midpoint or fitted expectations,
leverage, standardized residuals, coefficient and prediction changes, one-step and exact deletion. Rank subsets by
exact, score or working-response criteria with forced terms. Add Leaps and Bounds pruning for the fixed weighted
subproblem, checked against enumeration.

Reproduce the distinction between one-step and refitted coefficients. Handle ties, empty bins, h = 1, separation on
deletion and sparse replication. Keep the row schema and record unsuccessful candidates.

### L5 Invert a fitted curve

[S13-L5](https://github.com/axiotypic/axiotypic-dotnet/issues/1062) · InverseResponse.Estimate, Delta, Fieller,
ConfidenceSet

Solve for a target on the transformed dose scale. Expose first-order uncertainty on either scale and invert the joint
contrast test. Preserve interval unions, half-lines, all, empty and unidentified results. Transform every endpoint back
monotonically.

Reproduce the grouped dose fit and both 99% intervals. Validate roots by direct test inversion and probe near-zero
slope, linear and constant inequalities, out-of-range targets and extrapolation.

**Phase 4 acceptance.** The established three models retain their results. New links pass reference fits and domain
tests. Dose intervals, subset approximations and quasi tests are independently checked.

## Phase 5

**[Fit nominal, ordinal and retrospective responses](https://github.com/axiotypic/axiotypic-dotnet/issues/1030)**

Use a saturated profile margin as the reference construction for a direct multinomial likelihood. Build sequential,
cumulative and retrospective models with explicit sampling conventions.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| M1 · Fit one joint nominal likelihood | MOD, CAT · M | I3 | C15, C31, C37 |
| M2 · Make each response comparison explicit | CAT · M | M1 | C16 |
| M3 · Fit ordered cumulative logits | CAT · M | M1 | C17 |
| M4 · Discriminate and allocate from retrospective samples | CAT · M | M1 | C18 |

### M1 Fit one joint nominal likelihood

[S13-M1](https://github.com/axiotypic/axiotypic-dotnet/issues/1064) · CategoricalResponseSpec, MultinomialLogit.Fit,
CategoryFit.Predict, LogOdds

Bind existing multinomial rows to labeled profiles. Implement reference or constrained symmetric coding, class-specific
designs, softmax, joint score, block information, covariance and prediction. Use profiled Poisson as an independent
comparison route, including continuous predictors.

Check all Table 4.7 rows, all 24 profile totals and changing the reference. Verify K = 2 against grouped logistic,
missing classes, zero trials, separation, sparse profiles and large logits.

Wrap the existing MultinomialResponse with ordered labels and profile rows. Do not add a Response subtype. Check every
category count and row total before conversion to int.

### M2 Make each response comparison explicit

[S13-M2](https://github.com/axiotypic/axiotypic-dotnet/issues/1066) · AdjacentLogit, ContinuationRatio.Fit,
BinaryComparison.Pool, OneVsRest

Distinguish adjacent contrasts of a joint fit, shared-slope adjacent models, pooled categories, discarded categories and
binary refits. Construct sequential risk sets in an explicit order and reconstruct joint probabilities. Expose separate
binary results for independent one-vs-rest fits.

Reproduce the opinion recodings. Check the product of sequential likelihoods including constants and the sum of stage
deviances. Do not normalize unrelated binary fits into a joint likelihood.

### M3 Fit ordered cumulative logits

[S13-M3](https://github.com/axiotypic/axiotypic-dotnet/issues/1068) · CumulativeLogit.Fit, OrdinalConstraints,
Thresholds

Implement ordered thresholds and proportional odds by stable differences of cumulative probabilities. Remove the
redundant intercept. Also allow separate cumulative summaries and constrained nonparallel slopes on a declared
prediction domain with crossing checks.

Confirm increasing cumulative probabilities, positive masses, grouped equivalence, K = 2 reduction and covariance under
reparameterization. Reject invalid orders, unsupported extrapolation and empty categories.

### M4 Discriminate and allocate from retrospective samples

[S13-M4](https://github.com/axiotypic/axiotypic-dotnet/issues/1069) · RetrospectiveLogit.Fit, ProfileLikelihood,
Allocate, PopulationContrast

Provide observed-profile extended likelihood and conditional partial likelihood with sampling corrections, class
log-density ratio contrasts and their covariance. Adjust for class totals and external priors. Predict new profiles
without estimating their common nuisance intercept.

Compare both routes on their common estimands, including three classes, shifted class priors, known sampling fractions
and design extrapolation. Reject absent classes and recovery of population intercepts from uncalibrated samples.

**Phase 5 acceptance.** All 15 opinion models, risk-set identities, ordinal likelihood and prior-sensitive
classification pass. Failure to identify a class or threshold is visible.

## Phase 6

**[Interpret graphs, select models and inspect influence](https://github.com/axiotypic/axiotypic-dotnet/issues/1031)**

Start structural graph work after the term algebra. Add selection only when models can be compared safely. Reuse the
same cell identities for diagnostic output.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| G1 · Recognize graphical structures | CAT · M | T2 | C08, C20 |
| G2 · Fit factorizations and recursive models | CAT · M | G1, Z4 | C20, C21 |
| G3 · Build reproducible selection paths | CAT · M | I3, Z4 | C22, C23 |
| G4 · Search sets of adequate models | CAT · M | G1, G3 | C24 |
| G5 · Measure cell influence | CAT · M | I3, Z4 | C25 |

### G1 Recognize graphical structures

[S13-G1](https://github.com/axiotypic/axiotypic-dotnet/issues/1070) · ModelGraph.Analyze, Separates, PerfectOrder,
CollapsePlan

Compare maximal generators to maximal cliques, find the smallest containing graph, test chordality, return a perfect
order or witness, and count repeated separators. Implement chapter 5 collapsibility criteria for the specific effects
and sampling plan requested.

Distinguish a triangle of pairs from a triple, a chordless cycle from its completion, disconnected components and
conservative unknown answers. Cover Simpson reversals.

### G2 Fit factorizations and recursive models

[S13-G2](https://github.com/axiotypic/axiotypic-dotnet/issues/1071) · Decomposable.Fit, RecursiveSpec.Create,
StageFit.Combine

Apply clique products with separator multiplicities on valid support. Check offset factorization. From explicit stage
definitions fit conditionals and reconstruct joint probabilities and df. Use a separate optional consumer for
Axiotypic.Causal.Dag. Preserve joint response blocks and explicit table sampling.

Reproduce closed-form counts and the three-stage mouse deviance. Validate normalized probabilities, compatible df and
stage order. Return ineligibility for invalid support or offsets, cycles or inconsistent denominators.

### G3 Build reproducible selection paths

[S13-G3](https://github.com/axiotypic/axiotypic-dotnet/issues/1075) · CandidateSet, Selection.Stepwise, AllOfOrder,
TestLast, SearchTrace

Generate hierarchical neighbors, marginal, partial, all-order and contrast-defined last-entered tests. Allow forward,
backward, alternating, fixed starts, forced terms, entry and removal cutoffs, AIC or Cₚ rules. Cache by experiment and
canonical term set.

Compare paths with hand-enumerated small hierarchies and chapter 6. Record candidate df, statistic, reason, tie break,
exclusion and stopping reason. Detect cycles, aliases, ineligible tests and budget exhaustion.

Charge rejected candidates and cache storage against the search budget. Test a default of 10,000 candidate models and
overrides on small examples.

### G4 Search sets of adequate models

[S13-G4](https://github.com/axiotypic/axiotypic-dotnet/issues/1076) · Selection.Aitkin, GraphBackward.Wermuth,
GraphBackward.EdwardsKreiner

Implement order-dependent cutoffs, branches, minimality and deduplication. Keep graphical eligibility and
decomposability separate. Expose threshold tables, user-specified corrections and distinct edge reconsideration rules.

Match the minimal adequate set and intermediate edge decisions. Assert output invariance to traversing equivalent
branches. Label truncated results incomplete and selected-model inference exploratory.

### G5 Measure cell influence

[S13-G5](https://github.com/axiotypic/axiotypic-dotnet/issues/1077) · TableDiagnostics.From, CellOutlier, DeleteCell,
DiagnosticSeries

Return residuals, conditional adjustments, leverage, one-step Cook measures, changes in parameters and fitted counts,
and indicator-model outlier tests. Distinguish deleting an observation from changing support or conditioning.

Verify leverage trace, influential cell, one-step changes against exact refits and the conditional variance. Mark
leverage one, saturated fits, unidentified contrasts, invalid fixed totals and boundary cells.

**Phase 6 acceptance.** Reproduce the opinion-table search paths and minimal model set, the mouse factorization and the
influential cell. Every declined move has an explanation.

## Phase 7

**[Fit quantitative and unknown scores](https://github.com/axiotypic/axiotypic-dotnet/issues/1032)**

Start with linear score designs. Follow with two-stage screens, then nonlinear likelihood and checks of which intervals
or tests are justified.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| S1 · Use known and structured scores | CAT · M | I3 | C16, C26 |
| S2 · Screen unknown scores | CAT · M | S1, M1 | C27, C28 |
| S3 · Optimize nonlinear association | CAT · M | S2, Z4 | C27, C28 |
| S4 · Fit paired comparisons | CAT · S | L1, Z4 | C30 |

### S1 Use known and structured scores

[S13-S1](https://github.com/axiotypic/axiotypic-dotnet/issues/1078) · ScoreTerms.LinearByLinear, SlopesByLevel,
Polynomial, Layered

Support row, column, product, trend and layer-specific score columns with unordered main effects and explicit
identifying constraints. Test pooling without losing replicated profiles.

Reproduce the cholesterol example, its nested alternatives, opinion-age trend and higher-dimensional reductions.
Reversing a score reverses appropriate coefficients and preserves the fit.

### S2 Screen unknown scores

[S13-S2](https://github.com/axiotypic/axiotypic-dotnet/issues/1079) · AssociationScreen.TwoStage, NonadditivityTest

Fit the specified additive null, freeze generated log-mean or logit regressors and build Mandel row, column and Tukey
square terms. Expose tests against the null and exploratory residual deviances separately.

Reproduce three improvements in the visitation example and three logit screens in Rosenberg. Prevent treating a
generated-design residual as a joint ML likelihood-ratio test.

### S3 Optimize nonlinear association

[S13-S3](https://github.com/axiotypic/axiotypic-dotnet/issues/1080) · AssociationModel.Fit, ScoreConstraints,
StartDiagnostics

Implement joint Poisson and logit Mandel and Tukey forms, including constrained row-column scores. Remove affine and
sign freedoms, support ordered scores, seed from two-stage and alternative starts. Use analytic gradients and existing
optimization with an identified tangent space.

Verify likelihoods and gradients, several starts, null degeneracies, weak identification, permutation and scale
invariance. Return local convergence diagnostics, only justified intervals and a separate result for boundary
constraints.

### S4 Fit paired comparisons

[S13-S4](https://github.com/axiotypic/axiotypic-dotnet/issues/1081) · PairedComparison.BradleyTerry,
SplitCategories.PairWinner

Build signed item differences, a reference or sum constraint, and the equivalent legal pair-by-winner table. Check
comparison connectivity and directed win paths. Preserve ties as an explicit unsupported response in the binary model.

Verify odds, rank and likelihood agreement on connected data. Detect disjoint contests, undefeated groups and swapped
winner labels.

**Phase 7 acceptance.** The two-stage and joint likelihood columns in chapter 7 are independently reproduced. Equivalent
score conventions give identical predictions.

## Phase 8

**[Compute exact laws and correspondence maps](https://github.com/axiotypic/axiotypic-dotnet/issues/1033)**

Two independent workstreams can start early. Neither needs a model selector, nonlinear scores or a Bayesian sampler.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| X1 · Compute simple exact tests | NUM · M | I1 | C06, C46 |
| X2 · Enumerate conditional table laws | CAT · M | T2, X1 | C46, C47 |
| X3 · Compare nested models exactly | CAT · M | X2, I3 | C48 |
| V1 · Return residual SVD and CA coordinates | CAT · M | T1 | C49 |
| V2 · Build complete indicators and MCA | CAT · S | V1 | C50 |

### X1 Compute simple exact tests

[S13-X1](https://github.com/axiotypic/axiotypic-dotnet/issues/1056) · HypergeometricDistribution, FisherExact.Test,
McNemar.Exact

Implement fixed 2 × 2 margins by recurrence and a paired discordant binomial tail. Name one-sided, doubled-tail and
probability-order tests. Include ties and report both support and observed mass.

Match knee and paired examples and tiny rational enumeration. Check table transposition, swapped events, extreme
margins, zero discordance and numerical tails.

### X2 Enumerate conditional table laws

[S13-X2](https://github.com/axiotypic/axiotypic-dotnet/issues/1057) · ConditionalProblem, EnumerationBudget,
ExactConditional.Test

Start with two-way margins, then blocks and general integer sufficient statistics. Include fixed totals and support
constraints. Recursively prune by residual constraints and feasible bounds. Accumulate normalized log weights and
statistic tails online.

Verify 12, 9 and 28 tables. Compare frequencies with a separate brute-force loop and X1. Require a finite support proof.
Honor state, byte and cancellation budgets and return no exact p-value on truncation.

Use a default of 1,000,000 visited states, including rejected or pruned nodes. Check the byte budget separately and
distinguish cancellation from an incomplete search.

### X3 Compare nested models exactly

[S13-X3](https://github.com/axiotypic/axiotypic-dotnet/issues/1058) · ExactConditional.Compare,
ConditionalDistribution.GroupBy

Validate nested sufficient spaces. Condition on the smaller statistic, group by the larger statistic and sum
probabilities before applying the declared ordering. Permit rational contrasts with checked integer conversion and known
offsets.

Reproduce the six BC weights and both extreme tails. Reject approximate equality on arbitrary floating statistics.
Distinguish table and aggregated tails, enforce ties and check a unique feasible state.

### V1 Return residual SVD and CA coordinates

[S13-V1](https://github.com/axiotypic/axiotypic-dotnet/issues/1059) · ResidualMap.Fit, CorrespondenceAnalysis.Fit,
Coordinates

Use existing SVD with independent centering and scaling. Return singular values, masses, standard and principal
coordinates, contributions, squared cosines, rank and retained inertia. Provide explicit zero-mass handling and label
mapping.

Validate reconstruction, distances, barycenters and omitted axes. Check repeated singular values via subspaces. Reject
impossible-cell masks for ordinary independence CA.

### V2 Build complete indicators and MCA

[S13-V2](https://github.com/axiotypic/axiotypic-dotnet/issues/1061) · MultipleCorrespondenceAnalysis.Fit,
CompleteIndicator

Encode exactly one level per factor without treatment contrasts. Support integer frequencies, repeated profiles,
category and individual coordinates, missing-level policy and optional cross-products.

Match the small indicator example and full inertia. Verify compressed and expanded rows agree. Demonstrate the
limitation of relying on pairwise margins.

**Phase 8 acceptance.** All small conditional distributions normalize and return explicit resource failures. Residual,
CA and MCA coordinates reconstruct the required geometry.

## Phase 9

**[Reproduce Bayesian inference and diagnostics](https://github.com/axiotypic/axiotypic-dotnet/issues/1035)**

Reuse the current sampler, precision estimates and predictive diagnostics. Derive the book’s priors, KL changes and
reference integrals. Integrate the three-link comparison through issue 822.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| B1 · Elicit probability priors | BAY · M | A1 | C40, C42, C44 |
| B2 · Support three links and posterior functionals | BAY · M | B1 | C07, C40, C41, C42 |
| B3 · Verify alternative integration in the examples | BAY, VAL · M | B2 | C43, C44 |
| B4 · Check estimative and predictive sensitivity | BAY · M | B2 | C41, C42, C44 |
| B5 · Compare link evidence | BAY · S | B3, B4, [822](https://github.com/axiotypic/axiotypic-dotnet/issues/822) | C43 |
| B6 · Package the random-effect workflow | BAY · S | A1 | C03, C45 |

### B1 Elicit probability priors

[S13-B1](https://github.com/axiotypic/axiotypic-dotnet/issues/1063) · ProfileProbabilityPrior.Create, BetaElicitation,
InducedPrior

Choose linearly independent profiles, fit two beta quantiles or approximate three under an explicit loss, solve for
coefficients on the link scale. Include the Jacobian for a coefficient density. Implement fractional prior contributions
as a log kernel. Keep observations integral.

Check profile rank, elicited probabilities, transformed log density and gradients. Cross-check the augmented logit mode
and Hessian against direct optimization. Refuse invalid parameters or silent loss of rank.

Use numerical shape pairs or BetaDistribution for fixed elicitation. Construct Bayesian expressions in the Bayesian
adapter. Require no dependency on Categorical or Regression.

### B2 Support three links and posterior functionals

[S13-B2](https://github.com/axiotypic/axiotypic-dotnet/issues/1065) · Existing Binomial(Expr), VariableDraws precision
and prediction APIs plus stable link functions

Add only missing differentiable link primitives with stable log probabilities and tail derivatives. Use existing
Binomial, pointwise likelihood and predictive simulation where accurate. Test graph inversion at probability anchors.
Report invalid derived draws and keep original chain order for quantile precision.

Test gradients and tails independently. Recover O-ring full and deletion fits, credible summaries and LD25. Check
simulations against analytic Bernoulli moments and draws on both links and response scales.

### B3 Verify alternative integration in the examples

[S13-B3](https://github.com/axiotypic/axiotypic-dotnet/issues/1067) · Example-local curvature, split-t weights,
quadrature and precision checks

Follow issue 591. Keep the local Gaussian and Laplace calculation in a worked reference, with NUTS as the supported
inference path. Construct split-t importance proposals along curvature directions. Check normalizing constants, weight
concentration, repeated-run precision and pilot size. Distinguish flat-prior kernel sensitivity from proper-prior
evidence. No new general sampler or public Laplace API.

Normalize a known conjugate example. Reconcile O-ring integrals, NUTS and importance estimates. Check symmetry, overlap,
unstable weights, nonpositive curvature, failed precision and refusal of improper evidence.

### B4 Check estimative and predictive sensitivity

[S13-B4](https://github.com/axiotypic/axiotypic-dotnet/issues/1072) · PredictiveScore.Influence, Model.LeaveOut,
PredictiveCheck plus KL and prior-predictive summaries

Use selected leave-one-out units for full deletion paths, including unflagged cases. Rebuild learned transformations.
Reuse checked refits for flagged predictive scores and preserve failures. Derive both posterior KL directions,
predictive divergences, Box’s prior predictive probabilities and prior-profile perturbations. Keep grouped or
time-ordered refits as separate extensions.

Check case 18 and identical rows, compare direct refits with stable weights, validate discrete ties and record Monte
Carlo error. Qualify trauma separately, including partial prior specifications.

### B5 Compare link evidence

[S13-B5](https://github.com/axiotypic/axiotypic-dotnet/issues/1073) · O-ring link-evidence adapter and deletion example
using the contract in issue 822

Supply matched proper probability priors and normalized per-draw joint likelihoods to issue 822. Use its alignment,
uncertainty and weight checks. Compute link ratios and all deletion contrasts, comparing against independent quadrature.
Separate evidence from predictive model scores and downstream model averaging.

Reproduce full and omit-18 ratios and ratio identities. Expose high variance, missing constants, different event
definitions and invalid priors. Keep predictive WAIC and LOO separate.

### B6 Package the random-effect workflow

[S13-B6](https://github.com/axiotypic/axiotypic-dotnet/issues/1074) · Existing Model graph plus rate and predictive
example

Use existing Poisson, gamma precision and normal latent effects, trial exposure and centered quadratic age. Provide a
worked recipe for a known individual and a new individual including integration over the latent effect. Compare distinct
count mixtures explicitly.

Reproduce the hunter summaries with centered and noncentered parameterizations. Check units, precision conversion, zero
counts, positive trips and analytic marginal means. Keep a frequentist mixed fit separate.

**Phase 9 acceptance.** Reconcile deterministic integration with sampled O-ring summaries. Qualify the hunter analysis
and verify trauma diagnostics separately on a documented input.

## Phase 10

**[Qualify and release the complete workflow](https://github.com/axiotypic/axiotypic-dotnet/issues/1036)**

Review the mathematical assumptions, join language samples and visual outputs, qualify packages, then audit each method
and worked example separately.

| Task | Scope and size | Needs | Worked checks |
| --- | --- | --- | --- |
| Q1a · Deliver calibration, influence and correspondence examples | VAL, PLOT · M | G5, L4, V2, B4 | C05, C25, C41, C49, C50 |
| Q1b · Check residual quantiles and dose curves in Plot | VAL, PLOT · S | G5, L5, [1015](https://github.com/axiotypic/axiotypic-dotnet/issues/1015), [1016](https://github.com/axiotypic/axiotypic-dotnet/issues/1016) | C19, C25 |
| Q2 · Review the statistical claims | VAL · M | G2, G4, G5, I4b, L3, L5, M2, M3, M4, S3, S4, X3, V2, B5, B6 | C38, C39 |
| Q3 · Qualify categorical packages and example coverage | INT, VAL · S | Q1a, Q1b, Q2 | All cases |

### Q1a Deliver calibration, influence and correspondence examples

[S13-Q1a](https://github.com/axiotypic/axiotypic-dotnet/issues/1082) · Mark.BoxPlot, BayesPlots, labeled coordinates and
Content consumers

Use Mark.BoxPlot, BayesPlots, existing marks and Content integrations for calibration, influence, sensitivity and
equal-axis correspondence diagrams. Provide the numerical series alongside each figure.

Check exported coordinates before SVG, labels, empty values, separate groups, axis ratio and accessible tables. Avoid
interpreting row-to-column distances in correspondence analysis.

### Q1b Check residual quantiles and dose curves in Plot

[S13-Q1b](https://github.com/axiotypic/axiotypic-dotnet/issues/1083) · Q–Q and fixed-grid function examples

Use the existing one-sample quantile layer from #1015 for standardized residuals with original cell labels. Use
Mark.Function or Plots.Function from #1016 with the same explicit domain and sample count for both dose curves. Leave
generic rendering to Plot.

Compare C25 midpoint ranks and tied cell identities to independent quantiles. Check the C19 grid, endpoints,
probabilities and labels before rendering both curves.

### Q2 Review the statistical claims

[S13-Q2](https://github.com/axiotypic/axiotypic-dotnet/issues/1084) · Shared validation conventions, book-specific
assumptions, fixtures and consumer examples

Attach the book examples to existing reference, replay and calibration conventions. Check assumptions in chapters 9–12
and extend the proposed shared regression invariants where applicable. Reuse the existing single-fit precision
calculations. Keep registration of new replication estimands and redaction rules in their owning issues.

A reviewer can regenerate each eligible reference, trace any discrepancy and tell which examples were independently
replicated. No theoretical claim is certified by simulation alone.

### Q3 Qualify categorical packages and example coverage

[S13-Q3](https://github.com/axiotypic/axiotypic-dotnet/issues/1085) · Package smoke tests, capability register, release
notes

Run package, compatibility, examples, full suite and performance gates. Audit all method and case IDs. Preserve previous
package consumers and saved formats. Hand release scope and outstanding evidence to the integrator.

Require a green method gate for each advertised capability. List unverified examples individually. Claim full
worked-example replication only if all named reference gates are green.

Compare the released baseline and the immediate predecessor. Run unchanged C# and F# consumer binaries against the new
graph, then rebuild and rerun. Check manifests, trimming, browser consumers, current migration exceptions and absence of
new persistence tags. Require separate publication approval.

**Phase 10 acceptance.** No unowned method, unexplained discrepancy, untested public path or silent fallback. Publish a
scoped capability statement wherever an example still lacks admissible data.

## Review and release

Keep proposed names out of the shipped baselines until release. Record changes to reviewed public APIs in the unshipped
files. Compile and run ordinary C# and F# package consumers with warnings as errors. Test both the existing saved models
and the rejection of future tags. Follow the [saved file rules](saved-files.md) for any subsequent format proposal.

Run fast family tests during development. Mark long simulations, external comparisons and large enumerations separately.
Before release run the solution build, tests, lint and package smoke checks. Compare time, allocations, peak memory and
cancellation on small dense tables, sparse high-rank problems and capped enumerations. Use Release JIT for the repeated
baseline. Record platform, seed, rank tolerance and solver controls. Check numerical agreement before accepting a speed
change.

For each public claim require a trace from the entry point to a method and a passing reference check. Report worked
examples separately. Require a statistical review of the assumptions and a distinct package review before publication.
