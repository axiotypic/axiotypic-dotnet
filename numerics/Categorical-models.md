# Contracts for categorical models

This design proposal for [S13-A0](https://github.com/axiotypic/axiotypic-dotnet/issues/1037) reviews the
[original design and worked checks](https://github.com/axiotypic/axiotypic-dotnet/pull/1087). For the current APIs and
examples, see [count tables](../site/guides/modeling/tabulate-counts.qmd),
[log-linear models](src/Axiotypic.Statistics.Categorical/README.md) and
[weighted regression](../site/guides/regression/weight-the-rows.qmd).

## Recommendation

Use a new `Axiotypic.Statistics.Categorical` library for table fitting and inference. Keep ordered cells and the
symbolic model in `Axiotypic.Statistics.Modeling.Tables`, a namespace in the existing Modeling assembly. Compile the
numerical basis in Categorical. A caller should be able to specify a table without loading a fitter, and to fit one
without installing Plot or Bayesian.

Start with ordinary Poisson counts and one or more fixed totals. Delegate the regular fit to Regression. Preserve the
existing closed response and result types, including their failure behavior. Return a separate table result that knows
which totals are fixed. Defer saved table fits and external solver dependencies. Package publication needs a separate
review.

## Evidence from current callers

Run the [C# consumer](test/Axiotypic.Statistics.Regression.Tests/LogLinearConsumerTests.cs) and [F#
consumer](test/Axiotypic.Statistics.Regression.FSharp.Tests/LogLinearConsumerTests.fs). Both use current project
references. The C# caller uses the default treatment coding and the F# caller uses sum coding. They exercise the same
public entry points through different design matrices.

Use a synthetic two by two by two table in A, B, C order, with C varying fastest. For the four AB profiles take the
following two means per row. The event is the second C level.

| A | B | Means for C | Observations | Fixed total | Event probability |
| --- | --- | --- | --- | --- | --- |
| 0 | 0 | 12, 6 | 13, 5 | 18 | 1/3 |
| 0 | 1 | 10, 10 | 9, 11 | 20 | 1/2 |
| 1 | 0 | 8, 12 | 7, 13 | 20 | 3/5 |
| 1 | 1 | 6, 18 | 7, 17 | 24 | 3/4 |

The odds are `0.5 × 3^A × 2^B`. With the AB margin saturated, the means lie in the all-pairs model. The observations
change each mean by one with alternating signs. Summing along any axis cancels the changes. Every required margin
agrees, so the means solve the Poisson score equations. This supplies an independent answer even if the two regression
routines share code. Use absolute tolerances of 10⁻⁸ for counts and 10⁻⁹ for probabilities and deviance differences.

Each binary axis corresponds to a bit in the flat index. Pairing indices that differ in one bit checks the four entries
of the opposite margin. Check all twelve totals exactly against the integer reference and require each fitted total to
differ by at most 10⁻⁹ times the observed total. The fitted-value tolerances above are tighter on this example than the
combined bound of 10⁻¹⁰ plus 10⁻⁸ times the reference magnitude.

Compute deviance directly from the observed and fitted cells as twice the sum of `n log(n/μ)`. It is 0.884623855219. The
maximized Poisson log likelihood minus the grouped log likelihood is −9.722133015011. It equals the sum of `N log(N) − N
− log(N!)` for the four fixed totals. Check this difference to 10⁻⁹. A routine that silently substitutes the same
likelihood for both experiments fails this check.

| Observation | Consequence for the design |
| --- | --- |
| Poisson has rank seven on eight cells. Grouped logistic has rank three on four profiles. Both have one residual degree of freedom and the same deviance. | Compare fitted probabilities and deviance. Recompute the likelihood and information for the declared sampling scheme. |
| A grouped response can contain zero trials. The current binomial fitter throws `ArgumentException` for that specification. | Keep an explicit map of empty fixed strata. Remove them before fitting, retain their reported totals and leave their probabilities undefined. |
| With zero in opposite corners and one elsewhere, all pair margins are positive. The Poisson fit reports `Separated`. | Positive margins alone cannot establish a finite maximum. The sum of the opposite corner indicators is `1 − A − B − C + AB + AC + BC`. Its total must be zero, which forces both corner means to vanish. |
| A reloaded Poisson fit has no training rows or fit record. It rejects rows built with the original schema object. | Transform new rows through the reloaded schema. Keep cell identities, conditioning and computational provenance outside the saved Regression object. |

These are tests of the current contract. The injury example C09 in
[S13](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) needs a separate approved input and reviewed reference.
Passing a synthetic test alone cannot qualify it.

## Package boundaries

| Owner | Put here | Keep outside |
| --- | --- | --- |
| `Axiotypic.Numerics` and `Axiotypic.Statistics` | General-purpose numerical kernels in the first. Finite count distributions, moments and small rectangular statistics in the second. | References to Modeling, table specifications, graph rules and solver-specific outcomes. |
| `Axiotypic.Statistics.Modeling.Tables` | Immutable axes, checked table shape, support, sampling, generators, protected terms, term expansion, cell and column identities. Reuse existing frame and coding types. | Numerical rank decisions, convergence controls, p-values and Regression references. |
| `Axiotypic.Statistics.Regression` | Existing canonical fits and a separate extended GLM entry point. Put shared covariance regression and binary curve inversion here. | Knowledge of table generators, masks, IPF, response order or retrospective classification. |
| `Axiotypic.Statistics.Categorical` | Numerical reduction, table and joint category likelihoods, adjusted covariance, IPF, support analysis, exact enumeration, graph search, association scores and correspondence analysis. | Presentation code, posterior samplers and a public general LP solver. |
| `Axiotypic.Statistics.Bayesian` and its F# companion | Differentiable links, elicited priors, posterior checks and evidence consumers. Pass common labels or data through Modeling. | A new dependency on Regression or Categorical. Use test or sample projects to compare engines. |
| Samples and tests | Plot series, Content figures, numerical references and examples that use more than one engine. | Mandatory external runtimes in ordinary tests. |

The [package contract](eng/PackageContract.jsonc) already separates Modeling and Regression. Make the proposed package
depend directly on Modeling, Numerics and Regression. Preserve the existing direction from Regression to Modeling and
from Modeling to Statistics, DataFrames and Numerics. Regression already brings Content. A table fitter in Regression
would expand every Regression consumer’s surface and release obligations. A second package for the table data alone
would add a release boundary before a separate distribution requirement exists.

Keep the first assembly unpublished while testing the contract. Add the solution and filter entries, unshipped baseline
and two test projects with the integrator at T1. Before publication, place it after Regression in the release order,
enumerate actual direct and promoted dependencies, add C# and F# package consumers and check their resolved graphs.
Existing Modeling and Regression consumers must resolve exactly their old graph. Exercise trimming and browser
publication with the same tolerances as the other consumers. Do not add a native dependency or change the common graph
implicitly.

### Resolve the split between T2 and T3

[Modeling terms](src/Axiotypic.Statistics.Modeling/Term.cs) belong to an existing schema. [Design
matrices](src/Axiotypic.Statistics.Modeling/DesignMatrix.cs) have an internal constructor.
[DesignRank](src/Axiotypic.Statistics.Regression/DesignRank.cs) belongs to Regression. Putting all three responsibilities
into `LogLinearSpec.Compile` in Modeling would invert a dependency.

1. T2 in Modeling computes the hierarchical closure, protected margin terms, coding and stable column recipes. Return
   the full candidate design and mappings to original axes and cells. Expand genuine higher-order products explicitly.
   Never reinterpret a pairwise `Interaction` or parse concatenated labels.
2. T3 in Categorical calls `DesignRank.Find` at a declared tolerance and records independent and aliased columns.
   Project hypotheses using the same basis. A public column recipe must let the consumer build that basis without a
   friend assembly. For the first implementation use `DesignMatrixBuilder.Intercept` and named `Continuous<double>`
   columns for precomputed products, preserving the table recipes for prediction. Check the resulting column space and
   memory use.
3. Reuse the exact basis, row order and offset when fitting and comparing. A generated numerical column is an
   implementation detail. Expose the originating generator, coding, level order and estimability of a requested effect.
   `FitEstimable` can check contrasts but cannot supply the ordinary table likelihood or fitted means.

### Public names and existing types

| Draft name | Existing meaning or conflict | Decision |
| --- | --- | --- |
| `Axis` | `Axiotypic.Plot.Axis` | `TableAxis` with ordinal identity and declared levels. A displayed label can change without changing a key. |
| `Term.Of` and `Generators.Maximal` | `Axiotypic.Statistics.Modeling.Term` identifies a term in one schema. | `Generator.Of` and `GeneratorSet.Maximal` over table axes. Treat duplicates and order canonically. |
| `FitOptions.Irls` | `Axiotypic.MachineLearning.FitOptions` exists. Regression has `CountFitOptions`. | `LogLinearOptions` with a `Counts` property of type `CountFitOptions`. Select the regular solver by entry point. |
| `ModelComparison.Nested` | `Axiotypic.Statistics.Bayesian.ModelComparison` already has different semantics. | `TableComparison.Nested` over two fitted models. Make any refit explicit. |
| `GlmResult` | `Axiotypic.Causal.Regression.GlmResult` existed up to version 0.27.0. It is now `LogisticFitResult`. | `ExtendedGlmResult` in Regression, with explicitly available inference and dispersion. |
| `LinearHypothesis`, `Contrast` | Modeling already expresses linear functions and nonzero targets. | Reuse them when bound to the actual basis. Translate table effects through a checked map. |
| `Beta[]` | Bayesian `Beta` takes expression inputs. Numerics has `BetaDistribution`. | For fixed elicitation accept numeric shape pairs or `BetaDistribution`. Construct expressions inside the Bayesian adapter. |

The first five draft names can be ambiguous for consumers importing multiple namespaces. This is a source compatibility
risk even with a purely additive assembly. Compile a consumer that imports the relevant pairs without aliases before
finalizing the names.

## Entry point sketches

These are call sketches for review. Use the same .NET types from both languages. The compiled tests linked above are the
equivalent calls available today.

### C# table consumer

```csharp
// a, b and c are ordered TableAxis values. Observations and offsets use the same flat order.
var cells = CountTable.Create(new[] { a, b, c }, observations);
var pairs = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
var spec = LogLinearSpec.Create(cells, pairs, SamplingPlan.FixedBy(a, b));
var options = new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 1e-13 } };
var result = LogLinear.Fit(spec, options, cancellationToken);
if (result is TableFitResult.Regular success)
{
    var probabilities = success.Fit.ConditionalProbabilities(c);
    // Sum over c for each ab. Retain both labeled levels, including the event.
}
```

### F# table consumer

```fsharp
let cells = CountTable.Create([| a; b; c |], observations)
let pairs =
    GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c))

let spec = LogLinearSpec.Create(cells, pairs, SamplingPlan.FixedBy(a, b))
let options = LogLinearOptions(Counts = CountFitOptions(RankTolerance = Nullable 1e-13))

match LogLinear.Fit(spec, options, cancellationToken) with
| :? TableFitResult.Regular as success -> Ok (success.Fit.ConditionalProbabilities(c))
| other -> Error other
```

### Input and result contracts

- Use one typed input shape per factory. `CountTable.Create(TableAxis[] axes, long[] counts, CellMask? support = null)`
  copies dense data. Use separate named factories for observation aggregation and keyed cell counts. Duplicate
  observations add. Duplicate already aggregated keys are errors. Define the last axis as fastest varying. Missing
  values, possible zeros, impossible cells and empty fixed strata have different semantics.
- Validate distinct axes and level keys, explicit level order, checked products, length equality, nonnegative counts and
  zero at forbidden cells. Own a snapshot of the input. A display label is insufficient as an identity. Reject an
  ambiguous key comparer. Preserve the permutation and original indices when projecting or restoring cells.
- Place offsets on `LogLinearSpec`, in the full table order. A log exposure must be finite after transformation. Zero
  exposure requires a structural decision before fitting. Subset offsets and counts with the same cell map. A `long`
  total can exceed the count accepted by a downstream operation. Check every conversion to the `int` counts used by
  Regression and each total used by `MultinomialResponse`. Do not truncate, round or replicate observations.
- Use explicit sampling at creation. Keep `Generator.Of(params TableAxis[] axes)` separate from the ordered axis list. A
  generator is a set. Require at least one axis and canonicalize by table order. Require the complete conditioning
  margin in the model or add it visibly as a protected term. A reduction that removes it must fail.
- Keep model construction synchronous. Use one `LogLinear.Fit(LogLinearSpec spec, LogLinearOptions options,
  CancellationToken cancellationToken)` plus a forwarding convenience overload. Use stable parameter names. Avoid
  competing array, span and enumerable overloads with default arguments. Exercise named arguments in C# and F#. Leave
  `FitOptions.Irls` out of the user contract.
- Use a distinct closed reference hierarchy `TableFitResult` with nested `Regular`, `Extended` and `Failure` cases.
  Reserve a separate margin-only result. Define the cases before publishing to avoid breaking exhaustive matches. Use
  sealed payloads, no nullable success and no implicit conversion to a fitted object. Include a fallback arm for F#
  callers. An extended result carries the witness, face rank and maps. Only an explicit policy can produce one.
- `TableFit` owns axes, original order, active and structural masks, fixed totals, offset, generator closure, basis
  maps, observed counts, fitted means, parameter count, diagnostics and recorded controls. Return immutable labeled
  values. `ConditionalProbabilities(c)` divides within each complementary profile and retains level order. Require an
  event key to extract one probability. This operation alone never changes the fitted experiment.
- Keep construction mistakes as named argument exceptions. Report a valid experiment that cannot be solved through a
  typed failure with its cause, phase, iteration or bound and relevant cell or column. Reserve
  `OperationCanceledException` with the caller token for cancellation. Recheck the token between expansion,
  decomposition, fitting and reconstruction. Return no partial success on interruption.

### Preserve the meaning of the solver result

Use `GeneralizedLinearModel.FitPoisson(spec, options, token)` with `CountFitOptions`. This returns
`RecordedFit<PoissonFit>`. Read `Result.Value` and `Record`. The overload with an iteration count returns
`FitResult<PoissonFit>` and does not provide that record. Calling `GetFitOrThrow` inside the adapter would lose a
structured reason for failure. Keep the simple throwing convenience in callers that explicitly want it.

| Regression outcome | What the adapter should return |
| --- | --- |
| `PoissonFit` | Check rank, equation residuals, finite means, known support and the declared sampling conditions. Restore cells in original order. |
| `MissingData` | Report the source columns and cells. Never silently drop a cell or impute a zero. |
| `RankDeficient` | Record the tolerance and alias map. Stop if the supposedly independent basis fails. No automatic change of model. |
| `Separated` | Report loss of a finite maximum. The existence of a direction does not identify the entire face. Require a certificate before extension. |
| `NotConverged` | Expose the stopping reason and last diagnostic. This is insufficient evidence for a boundary or an empty feasible set. |
| Empty or unexpected result | Treat as an internal contract violation. A default union value cannot stand for an empty but successful table. |

Never derive a new type from the closed `Response` or `RegressionFit` hierarchies. Keep `FitResult<TFit>` intact. Route
the three original combinations through their existing factories. A new `GlmSpec` must carry its own link and variance
descriptors, offset, trials, frequency weights, precision weights and dispersion. A quasi-likelihood result should
explicitly mark likelihood-based comparisons unavailable.

## Sampling and inference

| Sampling choice | Required design space | Check before reporting |
| --- | --- | --- |
| Independent Poisson | Intercept and requested terms for the first release | Use the full normalized count likelihood. The total is random. |
| One multinomial total | Include the intercept, condition on a positive grand total | Use the multinomial constant. The sum of the fitted counts has variance zero. |
| Product multinomial | Include an indicator space spanning all positive fixed strata | Normalize by stratum, include a constant per stratum and give every fixed total zero variance. Exclude empty strata from information. |
| Overlapping margins or arbitrary linear restrictions on counts | An explicit sufficient statistic and support | Use a separate conditional problem. Do not treat overlapping totals as independent multinomial samples. |

For `m` active cells after removing empty strata, fitted design rank `r` and rank `q` of the independent conditioned
totals, the regular parameter count is `r − q` and residual degrees of freedom are `m − r`. Use `q = 0` for Poisson.
Check that the nuisance space is actually contained in the design. For the example above the product-multinomial
experiment has `q = 4`. Conditioning for inference changes neither the fitted counts nor the residual degrees of freedom
in this compatible model.

Form the likelihood of each fixed stratum using its normalized fitted probabilities. Subtract the stratum block `μμᵀ/N`
from the fitted-count covariance of the compatible Poisson model. For log means the block is `11ᵀ/N`. Test by
multiplying the adjusted covariance by the fixed-total directions. Do the calculation through an estimable basis and
supply requested contrasts or blocks on demand. Keep the ordinary Poisson record for diagnostics, outside the reported
conditional inference.

Require identical observed cells, support, zero policy, offsets, conditioning, coding maps to the same cell order and
response interpretation for a nested comparison. Check actual column-space inclusion. Use existing
`LikelihoodRatioTest.Compare`, `ScoreTest.Compare` and `RegressionSpec.Without` only where their design and response
identity checks hold. Compare the ranks of the spaces. A nested Pearson statistic uses the fitted mean changes with
reduced means in the denominator. Subtracting two residual Pearson statistics is a different calculation.

### Consequences for subsequent APIs

| Area | Recommendation and compatibility check |
| --- | --- |
| Finite laws and simple tests | Follow the existing `BinomialDistribution` naming pattern for a proposed `MultinomialDistribution` and `HypergeometricDistribution`. Reuse `ContingencyTableStatistics` and `ChiSquaredTest.Independence`. Its default requests continuity correction. Specify the correction explicitly for the reference case. |
| Nominal, ordered and retrospective fits | `Response.Multinomial` returns a `MultinomialResponse` outside the `Response` hierarchy. Wrap it with class labels, order and common profile design. Require a joint likelihood, reference-class invariance and the two-class reduction. Keep external class priors separate from observed class totals. |
| Scores, selection and graphs | Operate on canonical generators and the same experiment identity. Keep a trace of thresholds, aliases, inadmissible moves and budgets. Graph structure alone supplies no causal direction. Distinguish generated scores from joint maximum likelihood. |
| Weighted fits | Solve diagonal transformed responses with about 32 digits. The existing SVD has 16. Rounding could then hide the difference between two models, or give a large chi-squared to an effect of zero. Project singular constraints before calling [known-covariance regression](https://github.com/axiotypic/axiotypic-dotnet/issues/816). Preserve unit scale and keep a general whitening implementation out of Categorical. |
| IPF and exact tests | A margins-only fit can identify means without observed residuals or absolute likelihood constants. Keep full-cell diagnostics unavailable. Aggregate exact states by the requested statistic before ordering tails. A capped search has no exact p-value. |
| Bayesian work | Put prior elicitation and differentiable link primitives in Bayesian. Use recorded chain order, current quantile precision and genuine deletion refits. Leave normalized evidence to [the shared contract](https://github.com/axiotypic/axiotypic-dotnet/issues/822). Follow the [Laplace decision](https://github.com/axiotypic/axiotypic-dotnet/issues/591) for the worked calculation. |
| Correspondence and graphics | Return coordinates, masses, original keys and inertias. Test reconstruction up to sign or rotations. Use existing Plot quantiles and the [grid contract](https://github.com/axiotypic/axiotypic-dotnet/issues/1016) in consumers. No plotting reference in a numerical result. |

## Resource limits and support

### Start with bounded dense fits

Adopt the following candidate defaults for the first implementation. These are review limits for predictable failure and
small examples. They are not measured capacity claims. Calibrate them on supported targets before publishing. Use
per-operation immutable settings, allow lower budgets and require an explicit change to raise a default. A caller cannot
override representability or platform limits.

| Resource | Proposed default | Enforce before |
| --- | --- | --- |
| Full dense layout | 1,048,576 cells, including masked positions | Allocating counts, masks or index maps. Multiply dimensions in checked 64-bit arithmetic. |
| Symbolic expansion | 4,096 distinct terms and 1,024 candidate columns before alias removal | Expanding a powerset or allocating the design. Count products with a bounded traversal and stop at the first excess. |
| Dense numerical work | 256 MiB estimated live buffers per operation | Each large allocation, including the unreduced design and the largest simultaneous solver workspace. |
| Regular solver | Existing `CountFitOptions` defaults of 50 iterations and 10⁻⁹ tolerance. Explicit rank tolerance 10⁻¹³ for the first consumer. | Starting the solver. Store requested and effective settings separately. |
| IPF | 10,000 full sweeps | Each sweep. Check every target at the end of a sweep. Preserve the maximum scaled error on failure. |
| Exact laws and model search | 1,000,000 visited states or 10,000 candidate models, respectively | Visiting the next node, including rejected or pruned nodes. Charge cache storage to the same byte budget. |
| First support solver | 256 legal cells, 128 independent constraints and 100,000 pivots across the whole request | Factorization and each pivot, including the initial feasibility solve and per-cell checks. |

For `m` active rows and `p` retained columns, [CountSolver](src/Axiotypic.Statistics.Regression/CountSolver.cs) allocates
three dense `m × p` buffers and a `p × p` rotation. Even with the candidate design reused as the retained design, these
four row-by-column arrays and the rotation cost at least `8 × (4mp + p²)` bytes together. At 65,536 rows and 128 columns
the lower bound is 268,566,528 bytes. It already exceeds 256 MiB. Checking just the cell count would miss this.

In addition, account for the candidate and compact designs when both are live, row vectors, rank work, index maps,
factorization and requested outputs. Check intermediate products, array length and byte sums before converting to `int`.
Avoid an automatic `m × m` covariance matrix. If a safe bound is unavailable, decline that route. This controls
estimated storage owned by the operation. It cannot guarantee process memory or catch every runtime allocation failure.

Test exactly at, below and above each bound with tiny configured limits. Include overflow before any allocation, a
sparse mask on a huge logical shape, rank reduction after expansion, cancellation before entry and during an iteration,
and release of rented storage on failure. A resource failure must name the limit and requested amount. Keep the last
residual or partial trace for diagnosis. Never label an incomplete search exact.

### Choose a solver by the certificate it can supply

For Z3 first remove structural zeros. Check consistency and empty margins. With `A = Xᵀ` and `t = An`, find a
nonnegative real vector `m` satisfying `Am = t`. For every disputed cell maximize `mᵢ` over that set. Treat
contradictory target margins as infeasible only with a verifiable contradiction. If raw observations are available and
valid, they already provide a feasible vector and witness every positive observed cell.

- A feasible vector with positive component `i` certifies possible support there.
- A dual vector with `Aᵀy ≥ eᵢ` and `tᵀy = 0` certifies a forced zero. An infeasibility certificate instead has `Aᵀy ≥
  0` and `tᵀy < 0`.
- Verify witnesses independently in original units. Use exact rational checks on small integer cases. With uncertain
  signs, insufficient precision or an unverified certificate, return `Indeterminate`. A small fitted value, a slow
  iteration or an integer-only enumeration cannot establish exclusion.

| Option | Benefit | Cost and decision |
| --- | --- | --- |
| Screen zeros and run IPF only | Small, auditable first check | Misses the opposite-corner example. Suitable as a screen only. |
| Internal bounded managed feasibility solver | Can retain original row identities, deterministic pivot order and testable witnesses. No extra distribution contract. | Requires degeneracy, scaling, redundant constraint and cycling tests. Prototype behind an internal interface in Categorical. Keep a small independent rational reference. |
| [HiGHS](https://github.com/ERGO-Code/HiGHS) | An MIT-licensed independent LP implementation for cross-checks. | The [C# interface](https://ergo-code.github.io/HiGHS/dev/interfaces/csharp/) requires native libraries. Use it in optional reference work first. Review redistributable files, transitive licenses, supported runtimes, trimming, browser use, cancellation and certificate access before proposing any adapter. |

No external package is required for the regular path. Keep production LP support conditional on witness verification.
Compare the prototype and independent references on small interiors, multiple forced zeros, redundant constraints,
rescaled columns and infeasible targets. A solver disagreement blocks automatic support reduction. Recompute rank on the
certified face, report nominal and face dimensions separately and suppress ordinary chi-squared claims for nonregular
fits.

## Compatibility and file formats

[The Family decision](https://github.com/axiotypic/axiotypic-dotnet/issues/49) keeps `Gaussian`, `Binomial` and
`Poisson`. Retain `Identity`, `Logit` and `Log` in `Link` and the current restrictions on valid pairs. Adding a new enum
member can change exhaustive callers, tag readers and likelihood comparison. Keep extensions outside the closed types.
Preserve constructors, optional parameter defaults, parameter names, nullability, ordering and ordinary failure values.
Avoid overloads that make existing `null`, `default` or F# array calls ambiguous.

### Existing breaks to distinguish from this proposal

The [Numerics contract](eng/PackageContract.jsonc) uses v0.27.0 as its package comparison baseline. The following are
migration points of v0.25.0. Keep them out of the compatibility claim for the table work.

| Existing migration | Caller consequence |
| --- | --- |
| [Modeling](src/Axiotypic.Statistics.Modeling/README.md) | The package was `Axiotypic.Modeling` in v0.24.0. Analysis plan types moved to `Axiotypic.Statistics.Modeling.Plans`. Update imports and fully qualified names and rebuild affected binaries. |
| [Numerics](https://github.com/axiotypic/axiotypic-dotnet/releases/tag/v0.25.0) | Series and data frames moved to `Axiotypic.DataFrames`, and statistics, tests and distributions to `Axiotypic.Statistics`. Use `Stats` for the moved span statistics and checked sums, `Axiotypic.Numerics.LinearAlgebra` for matrix types and `Axiotypic.Numerics.RandomNumbers` for random streams. |
| [Regression](src/Axiotypic.Statistics.Regression/README.md) | The package was `Axiotypic.Numerics.Regression` in v0.24.0. The `Streams` properties on pairs bootstrap, parametric bootstrap tests and permutation tests now reference the moved `PhiloxStreamRange` type. Recompile clients using those signatures. |
| [Bayesian](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) | The package was `Axiotypic.Bayesian` in v0.24.0. Some summary return types and random source signatures changed. Use the current `SummaryTable` and random source types. Recompile consumers. |
| [Plot](https://github.com/axiotypic/axiotypic-dotnet/releases/tag/v0.25.0) | Figure consumers should use `Figure` or `PlotLayout` for `WriteSvg`. Update callers of `PlotSvg` before comparing graphics. |

The two consumer tests establish current source behavior. They do not prove that previously compiled binaries bind to
future assemblies. Before any public change compare the new package with the released baseline and a build of its
immediate predecessor. Compile a C# and F# consumer once against the predecessor, run the unchanged binaries with the
new package graph, then rebuild and rerun. Check values, public member resolution, trimmed publication and dependency
manifests separately. Treat a new suppression as a separate compatibility decision. Only a release changes the shipped
API file.

### Defer new saved tags

Keep the first table specifications, fits, controls, witnesses and diagnostics in memory. A saved Poisson regression
cannot recover the original table, profile totals, mask, label comparer or mapping from a reduced basis. Do not write a
table through `RegressionFit.Save` or overload an existing family tag. An explicit export of an underlying regression
describes that regression alone.

A subsequent proposal must follow the [saved file rules](../docs/saved-files.md). Name the format owner, define a
version and size limits, specify the training-data policy, distinguish structural from forced zeros and preserve axis
order, key semantics, offsets, generator closure, sampling and coefficient mapping. Require old readers to reject
unknown formats or tags without guessing. Validate lengths and products before allocating, then rebind prediction data
to the loaded schema.

| Acceptance check | Existing evidence to rerun |
| --- | --- |
| Old and current schemas, comparers, missing and unknown levels | [Saved schema tests](test/Axiotypic.Statistics.Modeling.Tests/SavedSchemaTests.cs) |
| Plan versions, column order and unknown fields | [Saved plan tests](test/Axiotypic.Statistics.Modeling.Tests/SavedPlanTests.cs) |
| Version-one Poisson and Gaussian files, refusal of unknown `gamma` family, `probit` link and `rate` offset | [Saved fit tests](test/Axiotypic.Statistics.Regression.Tests/SavedFitTests.cs). Require `UnknownType` for those tags and `InvalidValue` for a known incompatible pair. |
| Versioned mixed fits and refusal of unsupported methods | [Saved mixed fit tests](test/Axiotypic.Statistics.Regression.Tests/SavedMixedFitTests.cs) |
| Distinct training and reloaded schemas, no original rows or record, original predictions from correctly transformed rows | [C# table consumer](test/Axiotypic.Statistics.Regression.Tests/LogLinearConsumerTests.cs) |

## Implementation checks

1. **Statistical models.** Confirm the neutral table namespace, numerical rank ownership, conditioning rules and
   separate result cases. Check that the C# and F# signatures preserve existing callers.
2. **Bayesian.** Confirm that probability priors and likelihood extensions stay within Bayesian and that the evidence
   and diagnostic interfaces require no new dependency on the table fitter.
3. **Validation.** Approve the analytic synthetic reference and separate input review for C09. Require checked labels,
   tail conventions, independent numerical targets and deliberate counterexamples before claiming reproduction.
4. **Integrator.** Review the proposed dependency direction, bounds, package registration and compatibility gates. Keep
   external LP and persistence decisions separate. Agree on measurements before treating a proposed limit as a supported
   capacity.
