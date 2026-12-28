# Implementing statistical models in Axiotypic

The [API proposal](statistical-modelling.md) defines the types, examples and statistical conventions. This plan lists
what exists, what remains and the checks that each part must pass. Bayesian work was first done in
[NetMC](https://github.com/frankbuckley/netmc). It is now done here, because
[all migration checks pass](#when-to-switch-development).

## Verify the starting point

Run from the repository root with the SDK in [global.json](../global.json). The [LKJ reference](lkj-reference.fsx)
uses Numerics and Statistics alone, and checks factors, densities and derivatives in the [full build](../.github/workflows/build.yml).

```sh
dotnet build Axiotypic.slnx -c Release
dotnet test --solution Axiotypic.slnx -c Release --no-build
dotnet fsi --warnaserror+ --exec docs/lkj-reference.fsx
dotnet fsi --warnaserror+ --exec docs/design-graph.fsx
```

The [regression samples](../numerics/samples/) run from a clean checkout. The
[sample tests](../numerics/test/Axiotypic.Numerics.Samples.Tests/RegressionSampleTests.cs) compare C# and F#
output with each other and with analytical results or values from R.

The [F# consumer](design-graph.fsx) builds a design from series and checks formulas against the
builder, contrasts, the compiled density, NUTS, a named posterior, prediction and model comparison. The
[F# companion](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md) provides the Bayesian computation expression.

## What exists and what remains

Everything in the middle column runs from source. All four projects are packages. Version 0.22.0 and earlier do not
include Bayesian or its F# companion. Versions up to 0.24.0 use the [old names](../README.md#packages-with-new-names).

| Project | Available | Remaining |
| --- | --- | --- |
| [Modeling](../numerics/src/Axiotypic.Statistics.Modeling/README.md) | Builder, formulas, training schemas, [saved schemas](../numerics/src/Axiotypic.Statistics.Modeling/README.md#save-and-load-a-schema), coding, two-way interactions, Gaussian, Bernoulli, binomial and Poisson responses, tables of multinomial counts, offsets, contrasts, reductions, group indexes, [varying intercepts and slopes](../numerics/src/Axiotypic.Statistics.Modeling/README.md#vary-intercepts-and-slopes-by-group), and [analysis plans](../numerics/src/Axiotypic.Statistics.Modeling/README.md#use-one-plan-in-several-studies) with run records, replication and replay | None |
| [Regression](../numerics/src/Axiotypic.Statistics.Regression/README.md) | Gaussian, logistic and Poisson fits, [mixed-effects fits](../numerics/src/Axiotypic.Statistics.Regression/README.md#fit-a-mixed-effects-model) with dense and sparse Cholesky factorization, small-sample inference, Wald, likelihood ratio and score tests, parametric bootstrap and permutation tests, pairs bootstrap intervals, [estimable contrasts of aliased designs](../numerics/src/Axiotypic.Statistics.Regression/README.md#estimate-contrasts-of-an-aliased-design) and [saved fits](../numerics/src/Axiotypic.Statistics.Regression/README.md#save-and-load-a-fit) | None |
| [Bayesian](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) | Graph with reverse-mode gradients, normal, half-normal, [log-normal and beta priors](../bayesian/Priors.md#use-log-normal-and-beta-priors), the same distributions for [continuous data](../bayesian/Likelihoods.md#fit-continuous-data), a [beta-binomial likelihood](../bayesian/Likelihoods.md#fit-counts-that-vary-more-than-a-binomial), Poisson counts with [any rate](../bayesian/Likelihoods.md#fit-counts-with-any-rate), [hierarchical models](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models) with independent or [correlated effects](bayesian-correlated-effects.md), [shared scopes](bayesian-csharp-api.md#a-shared-scope-for-c-and-f), adaptive NUTS, split diagnostics, named posteriors, prior and posterior prediction including unseen groups, sequential importance updates, [resampling and moves](../bayesian/Updates.md#resample-and-move), PSIS-LOO, WAIC and [saved draws](../bayesian/Saved-draws.md) | Further priors and likelihoods, approximate curves and the [NetMC migration](#netmc-migration) |
| [F# companion](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md) | [Computation expression](statistical-modelling-fsharp.md#bayesian-model), component delegates shared with C#, a test project and [checks against the packed assemblies](../bayesian/eng/README.md) | None |

- An ordinary fit of an aliased design fails as a whole, unless rounding hides the combination from its check.
  `GeneralizedLinearModel.FitEstimable` reports its rank and estimates the contrasts that have one value. It does not
  accept varying blocks.
- `GeneralizedLinearModel.Fit` rejects a specification with varying blocks. Pass it to
  `GeneralizedLinearMixedModel.Fit`.

## Projects and releases

The [categorical models proposal](../numerics/Categorical-models.md) describes a separate table fitter and its
compatibility checks. It leaves the existing response families and saved formats unchanged.

The table describes the intended dependencies. Bayesian references Modeling, Statistics, DataFrames and Numerics.

| Source directory | Owns | Direct dependencies among these projects |
| --- | --- | --- |
| `numerics/src/Axiotypic.Numerics` | Tensors, random streams and solvers | None |
| `numerics/src/Axiotypic.DataFrames` | Series and data frames | Numerics |
| `numerics/src/Axiotypic.Statistics` | Statistics, tests and distributions | DataFrames, Numerics |
| `numerics/src/Axiotypic.Statistics.Modeling` | Terms, schemas, responses, links and contrasts | DataFrames, Numerics, Statistics |
| `numerics/src/Axiotypic.Statistics.Regression` | Fits, covariance, tests and refits | DataFrames, Modeling, Numerics, Statistics |
| `bayesian/src/Axiotypic.Statistics.Bayesian` | Graph, inference, prediction, updates and persistence | DataFrames, Gaussian processes, Modeling, Numerics, Statistics |
| `bayesian/src/Axiotypic.Statistics.Bayesian.FSharp` | Bayesian computation expression | Bayesian, Modeling |

- Keep `LeastSquares` in Numerics, and `LinearRegression.Fit` and `MultipleLinearRegression.Fit` in Statistics.
  Regression adds schema-aware predictions, joint term tests and model comparison. Bayesian differentiates the
  likelihood, specifies priors and represents joint draws.
- Use the [family layout](development.md#layout-of-a-family). Add each project and its `*.Tests` project to
  [the solution](../Axiotypic.slnx) and the appropriate family filter. Include referenced projects in each
  filter. Put shared reference cases in a single set of test assets, with no dependency between the fits.
- Every package shares [one version](versioning.md). The [publisher](../.github/workflows/publish.yml)
  packs every packable project in the solution and checks that each Axiotypic dependency is in the same
  release. Set `IsPackable` to false on unfinished projects. Check the resulting package list before publication.
- Modeling ships before the [Bayesian family](../bayesian/bayesian.slnf). Once Bayesian ships, each release must include
  the matching version of Modeling. A packable Bayesian package therefore needs Modeling to be packable too. Verify
  dependencies from packed packages in a fresh consumer before the release. See
  [release rules](versioning.md#publish-a-release).
- Before the first package of either family, restore the packages in a small consumer and run the shared example
  below without referencing either source tree.

## Shared Gaussian acceptance test

Use an intercept and `x = [−1, 0, 1]` with `y = [1, 4, 4]`. Supply the same design, response and identity link
to both fits. At `x = 2` the prediction row is `[1, 2]`. First check that both give 5 for `β = [1, 2]`.

| Check | Expected result |
| --- | --- |
| Least squares | Intercept 3, slope 1.5, residual sum of squares 1.5, one residual degree of freedom |
| Estimated coefficient covariance | Diagonal entries 0.5 and 0.75, off-diagonal zero |
| Regression prediction at 2 | Fitted mean 6 |
| Independent standard normal priors, known observation variance 1 | Posterior mean `[9/4, 1]` |
| Posterior covariance | Diagonal entries 1/4 and 1/3, off-diagonal zero |
| Bayesian prediction at 2 | Mean 17/4, variance of the mean 19/12, variance of a new observation 31/12 |

The design gives `XᵀX = diag(3, 2)` and `Xᵀy = [9, 3]`. Adding the prior precision gives posterior
precision `diag(4, 3)`. The fits should agree on the definition of the prediction. Their estimates differ
because the prior shrinks both coefficients. Check deterministic calculations directly and sampled moments
against independently set Monte Carlo error bounds.

## NetMC migration

Axiotypic is the main implementation. [NetMC](https://github.com/frankbuckley/netmc) stays available to repeat its
own runs and to check a result. The [guide](../bayesian/Move-from-NetMC.md) gives the replacement for each of its calls,
and says what has none. Develop new features here, and not in both.

### Establish provenance before importing code

NetMC carries the [GNU AGPL v3](https://github.com/frankbuckley/netmc/blob/main/LICENSE).
Axiotypic packages declare [MIT](../LICENSE). The copyright holder of NetMC
[permits](https://github.com/axiotypic/axiotypic-dotnet/issues/52) reuse of its source, tests, samples, saved files
and documentation here under MIT, as decided on 24 December 2026. NetMC itself keeps its license.

The permission cannot cover work that belongs to others. Before copying a file, check whether any of it was adapted
from another project, and follow that project's license. For example, `ParetoSmoothing.cs` says that its steps follow
ArviZ. In the pull request, list the files copied and the NetMC commit they came from. Keep the reference executable
outside the package graph.

The NetMC reference library is pinned at `5859ac41f027f04081db76aabda1aac4aa32887555ee343d5b816071c159c9ca`.
The NetMC baseline commit `c73a1b9884f2` adds the checks and records SDK 11.0.101, sample settings,
platform, timings and expected results in `docs/migration-baseline.md`. The original, weighted, trimmed
and two moved files remain in that repository. The ten-move case deliberately retains poor mixing.
Check that the importer preserves this warning as well as the better mixed 256-move result. Consult the
[NetMC design and checks](https://github.com/frankbuckley/netmc/blob/main/docs/design.md). Update the manifest
as each operation gains a replacement, example and test. Distinguish the baseline from extensions such as
[rank-normalized R-hat and bulk and tail ESS](../bayesian/src/Axiotypic.Statistics.Bayesian/RankDiagnostics.cs), which now
accompany the original-scale diagnostics.

### Remaining Bayesian work

1. **Persistence and updates.** Verify
   [updates](../bayesian/Updates.md) on [imported
   draws](../bayesian/Move-from-NetMC.md#import-a-fit-from-netmc) before migrating saved analyses.
   Report sampler, update and estimate diagnostics separately. Never attach original trajectories to new rows. When
   the weights fail and the update adds parameters, NetMC resamples and moves by itself. It tunes the step size, learns
   the scale of each new parameter and keeps the chains apart, so its moved draws still have R-hat.

   `ResampleAndMove` stays a separate call, as [decided](https://github.com/axiotypic/axiotypic-dotnet/issues/51) on
   24 December 2026, because moves can take much longer than the update. It tunes itself in sweeps before the counted
   ones, then keeps its settings fixed. A step size from the caller turns the tuning off.

   It also keeps the chains apart. Each chain selects from its own weighted draws, and proposes fitted rows only
   from its own source draws, so its moved draws share no ancestor with another chain and R-hat can compare them:

   - R-hat stays undefined for a single chain, and for draws whose source went through `Resample`, which selects
     across all chains.
   - A chain with no valid start is an error that names the chain.
   - The effective sample size stays undefined, because copies of one draw need not be neighbors.
   - A saved file records whether the chains were kept apart. Settle this before the first release.

   R-hat does not replace the other checks. It can miss a poor step size that divergences and the number of distinct
   parents show.
2. **Application examples.** Cover the existing normal, half-normal, log-normal, beta, binomial and beta-binomial
   models, custom densities and the Hilbert space Gaussian process approximation. Convert QuickStart and GrowthCurve.
   Include a [new group](../bayesian/Updates.md#add-a-new-group), a curve reconstructed from
   saved draws and the same examples after reloading a result. Keep each curve's interval and coefficient order with its
   draws, so that an update or a saved file can rebuild it.
3. **Distributions.** Keep numeric distribution functions in Statistics separate from the differentiable
   expressions in Bayesian. As in NetMC, a binomial likelihood accepts [any probability
   expression](../bayesian/Likelihoods.md#fit-counts-with-any-probability). A Poisson likelihood
   accepts [any rate](../bayesian/Likelihoods.md#fit-counts-with-any-rate).

   NetMC also accepts distributions that the caller defines, but only their density and support. It cannot draw
   from them. `AddLogDensity` and `AddLogLikelihood` already cover the density here, so the switch does not wait for
   more. As an extension, let a caller's distribution also give prior draws, simulated outcomes and a pointwise log
   likelihood. Check that a caller's copy of a built-in distribution gives the same density, gradient, draws and LOO
   as the original.

   `Family` in Modeling has only Gaussian, binomial and Poisson. It stays as it is, as
   [decided](https://github.com/axiotypic/axiotypic-dotnet/issues/49) on 23 December 2026, so that Modeling can be
   published. Bayesian describes the distribution of a response itself. `PointwiseLogLikelihood` gives its name and
   whether each term is a probability or a density. A caller's distribution can supply both. `ModelComparison` accepts
   different distributions of the same data, such as binomial and beta-binomial models of the same counts. It refuses to
   compare a probability with a density.
4. **Starting points.** R-hat can say more when the chains start apart. Unless the caller passes `initialPositions`,
   each chain therefore draws each coordinate between −2 and 2, as NetMC does. It tries up to 100 points until the
   density and its gradient are finite. The draws come from the chain's own fit stream, as the
   [random streams](../bayesian/Sampling.md#random-streams) record. A new operation number would
   be permanent, and none is needed, because the start and the warm-up use different words of the stream. Any later
   change to this rule changes the draws for every seed, so make it before the first release.

### Random streams and files

- The baseline uses xoshiro256++ with 64-bit stream identifiers. Numerics offers
  [PCG64-DXSM and Philox](../numerics/src/Axiotypic.Numerics/README.md#random-numbers-and-sampling)
  with 32-bit child indices. NetMC puts the update number in the high 32 bits of its stream identifier.
  Narrowing that identifier would reuse the same stream on successive updates.
- For new fits use a versioned `IRandomSource` scheme with
  [Philox](../numerics/src/Axiotypic.Numerics/RandomNumbers/Philox.cs). Keep the 64-bit user seed in the low word of the
  128-bit seed, the update index in the next 32 bits and a stable operation ID in the high 32 bits. Use the chain number
  as the child index. Assign different IDs to fitting, updating, moving, prior draws and prediction. Reject overflow.
  Record the generator and mapping version. [Version one](../bayesian/Sampling.md#random-streams) lists the operation
  IDs.
  [Reference vectors and parallel replay](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/InferenceStreamsTests.cs)
  check the mapping. Expect matching distributions across generators. Require repeatability within the same recorded
  scheme and numerical environment.
- Import NetMC format 1 explicitly. Preserve draws, seed, update count, raw log weights, move count, sampler
  statistics and curve intervals. Mark absent schema and diagnostic history as unknown. Reject malformed
  lengths, unsupported versions and incompatible metadata. Write new files in a versioned Axiotypic format
  alongside the original. Include schema, axes and stream metadata without the raw training data.
- Preserve the original files and executable for exact legacy replay. Require an explicit choice of a new
  stream scheme to continue an imported fit in Axiotypic. Verify that the next update from a converted file
  matches the same update on the in-memory import with that scheme. Document that a legacy seed alone cannot
  reproduce new draws across different generators.

### When to switch development

Bayesian becomes the main implementation once a fresh consumer can restore the packages, build all three sample
conversions, read the baseline files and pass all migration checks. In particular, a Beta(2, 2) prior updated
by 3/10 then 7/10 must recover Beta(5, 9) then Beta(12, 12). Compare the sequential result to a full refit.
For 20 future trials verify variance 4 for the expected count and 8.8 for a simulated count. The additional
4.8 is the mean conditional variance, `20 × (0.25 − 0.01)`.

Version 0.23.0 met [every condition](../bayesian/Move-from-NetMC.md#what-was-checked). The
[package checks](../bayesian/eng/README.md#the-move-from-netmc) repeat all but the samples for each new version. If one
fails, fix the cause before the release. Record any API break and its replacement in the guide. Whether to archive the
NetMC repository is a separate decision. [Exact Gaussian processes](../bayesian/Curves.md#fit-exact-gaussian-processes)
support latent curves, marginal likelihoods and conditional predictions. The Hilbert space approximation, additional
distributions and alternative inference methods can follow independently.

## First-class F# support

Make F# a first-class language for probabilistic modeling over the same computational graph and
inference engine as C#. Add F# examples and consumer tests alongside the features they exercise. Keep named
functions available for operations that rely on C# extension operators.

1. **Bayesian composition.** The [F# Bayesian computation expression](statistical-modelling-fsharp.md#bayesian-model)
   builds a core model using public graph operations. The tests exercise reusable priors, grouped likelihoods and
   delegates shared with C#. The expression is optional for callers. A separate `glm` expression remains deferred.
2. **Hierarchical models.** [Available from source](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models)
   in the core graph. [C#](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/GroupEffectTests.cs) checks fitted
   group prediction, crossed effects, NUTS, offsets and pointwise likelihoods. [F#](design-graph.fsx)
   checks shared scopes, components and the three school fixtures. The tests exercise the
   [companion API](bayesian-fsharp-api.md#public-surface) with a shared scale and a
   [component passed between languages](bayesian-csharp-api.md#exchange-components-across-languages).
   [Prediction at unseen keys](../bayesian/Groups.md#predict-for-previously-unseen-groups)
   reuses one simulated effect vector per block, new key and joint draw across rows and outcomes.
3. **Hierarchical formulas.** The [graph tests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/HierarchicalTests.cs)
   check the diagonal and correlated formulas against independent scalar calculations. The reusable
   [correlated component](bayesian-correlated-effects.md#c-component) matches all eleven derivatives.
4. **Multiple slopes.** [Graph checks](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/CorrelationPriorTests.cs)
   cover orders 2, 3, 4 and 8, the factor density plus Jacobian and prior marginals. The three-column
   fixture checks the saved correlations and 18 derivatives at three positions. Keep the independent
   [LKJ reference](multiple-varying-slopes.md#run-the-reference). Numerics and Statistics have the standalone
   [factor transform, inverse, density and sampler](multiple-varying-slopes.md#implement-the-lkj-prior).

The [frequentist mixed-effects solver](../numerics/src/Axiotypic.Statistics.Regression/README.md#fit-a-mixed-effects-model)
fits Gaussian ML and REML and binomial and Poisson models by Laplace approximation, or by adaptive quadrature for
one effect per group. It uses the same varying blocks and key order. [Small-sample inference](../numerics/src/Axiotypic.Statistics.Regression/README.md#small-sample-inference)
covers Satterthwaite t and F tests for Gaussian population contrasts, the
[Kenward-Roger adjustment](../numerics/src/Axiotypic.Statistics.Regression/README.md#kenward-roger-adjustment)
for Gaussian REML fits and parametric bootstrap comparisons of nested population terms for all three families.
The general LKJ transform is independent of the NetMC migration.

### Bayesian family layout

The family takes the [shared version](versioning.md). The [companion assembly](statistical-modelling.md#f-assembly) and
core build together. Each has its own package.

```text
bayesian/
  bayesian.slnf
  src/
    Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
    Axiotypic.Statistics.Bayesian.FSharp/Axiotypic.Statistics.Bayesian.FSharp.fsproj
  test/
    Axiotypic.Statistics.Bayesian.Tests/Axiotypic.Statistics.Bayesian.Tests.csproj
    Axiotypic.Statistics.Bayesian.FSharp.Tests/Axiotypic.Statistics.Bayesian.FSharp.Tests.fsproj
```

- The [F# test project](../bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/BayesTests.fs) checks reusable
  components, scope, formula likelihoods, gradients and seeded draws. Keep the core-only script. Test shared formulas
  and regression in the Numerics family. Use a module such as `Axiotypic.Statistics.Bayesian.FSharp.Tests.Composition`
  inside the test project. The test platform already uses the project name as a generated namespace.
- Include both languages in `Axiotypic.slnx` and the applicable family filters. With
  [central package management](../Directory.Packages.props), use the existing central version of
  `FSharp.Core`. Keep F# types out of the core signatures.
- [publish.yml](../.github/workflows/publish.yml) packs every packable project in the solution and pushes
  each package after its dependencies. Verify the expected package IDs in a rehearsal run first.
- Restore the packed libraries in clean consumers. Check that a C# core consumer resolves neither the
  companion nor `FSharp.Core`. An F# consumer referencing the companion should receive the core transitively.
  Build a model with `bayes`, pass it to a C# method accepting the core `Model`, and inspect the result in F#.

## Checks for every release

- Treat builder and formula support as a release requirement for modeling features. Compile C# and F#
  consumers against the same assemblies. Run the [F# checks](statistical-modelling-fsharp.md#compatibility-checks)
  in CI for each affected family. Compare designs, failures and fixed predictions before testing either fit.
- For Bayesian features, test equivalent C# and F# models at fixed parameter values. Compare log densities,
  gradients and parameter order. Include the computation expression.
- Keep reference generators and their versions with the fixtures. Run the .NET tests without Python or R.
  Compare scalar regression against `LinearRegression.Fit`. Use certified results, analytic examples and
  external reference cases alongside cross-package checks. Set numerical tolerances before observing results.
  The [validation plan](numerical-validation.md) lists the datasets and reference software to add.
- Run the [build and tests](../CONTRIBUTING.md#build-and-test) in Release for the solution and affected family filters.
  Validate the public examples against the packed libraries. Keep tests and benchmarks out of the packages.
- Measure time and allocations before and after each numerical change with the
  [benchmark suite](development.md#run-benchmarks). Cover tall and wide designs, repeated predictions,
  likelihood and gradient evaluations, chain exports and repeated refits. Record solver failure counts
  and effective samples per second alongside elapsed time.
