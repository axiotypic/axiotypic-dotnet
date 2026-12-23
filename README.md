# axiotypic-dotnet

General-purpose .NET libraries.

## Families

| Directory | Family |
| --- | --- |
| `bayesian/` | [Bayesian inference](bayesian/src/Axiotypic.Bayesian/README.md) (in development, no package yet) |
| `collections/` | [Value-equality collections and pooled array builders](collections/src/Axiotypic.Collections/README.md) |
| `commandline/` | [Errors, cancellation, exit codes and results for command-line tools](commandline/src/Axiotypic.CommandLine/README.md), and [finding, running and stopping other programs](commandline/src/Axiotypic.Processes/README.md) |
| `core/` | [Instants, three-valued logic, missing values, ranges, ASCII and binary values, and repeatable hashes](core/src/Axiotypic.Core/README.md) |
| `cosmos/` | [Azure Cosmos DB change feed processor with retries and quarantine](cosmos/src/Axiotypic.Cosmos.ChangeFeed/README.md) |
| `drawing/` | [2D pictures and SVG](drawing/src/Axiotypic.Drawing/README.md) (in development, no package yet) |
| `globalization/` | [Language tags, ISO language, country and currency codes, and money](globalization/src/Axiotypic.Globalization/README.md) |
| `globalization-efcore/` | [EF Core value converters for language tags and ISO codes](globalization-efcore/src/Axiotypic.Globalization.EntityFrameworkCore/README.md) |
| `language/` | [Linguistic annotations, Universal Dependencies, CoNLL-U and JSON](language/src/Axiotypic.Language.Annotations/README.md) |
| `language-efcore/` | [EF Core value converters for linguistic annotations](language-efcore/src/Axiotypic.Language.Annotations.EntityFrameworkCore/README.md) |
| `learning/` | [Dense regression, standardization and cross-validation](learning/src/Axiotypic.Learning/README.md) (in releases after 0.20.0). [Exact Gaussian processes](docs/gaussian-processes.md) (in development, no package yet) |
| `localization/` | [Typed methods for .restext files](localization/src/Axiotypic.Localization.Generators/README.md) and [resource lookup by culture](localization/src/Axiotypic.Localization.Resources/README.md) |
| [`measurements/`](measurements/README.md) | [Variable definitions, measurement scales, domains and catalogs](measurements/src/Axiotypic.Measurements/README.md), [observations, missing results and batches](measurements/src/Axiotypic.Observations/README.md) and [projections to Numerics](measurements/src/Axiotypic.Measurements.Numerics/README.md) |
| `numerics/` | [Labeled series, data frames and statistics](numerics/src/Axiotypic.Numerics/README.md), [F# measured reductions](numerics/src/Axiotypic.Numerics.FSharp/README.md), [tensor reductions](numerics/Tensor-reductions.md), [dense linear algebra](numerics/Linear-algebra.md), [least squares](numerics/Least-squares.md), [interpolation](numerics/Interpolation.md), [integration](numerics/Integration.md), [differential equations](numerics/Differential-equations.md), [Fourier transforms and signal processing](numerics/Signal-processing.md), [resampling](numerics/Statistical-resampling.md) and [optimization](numerics/Optimization.md). [Design matrices and formulas](numerics/src/Axiotypic.Modeling/README.md), [regression models](numerics/src/Axiotypic.Numerics.Regression/README.md) and [Gaussian process kernels](numerics/src/Axiotypic.Numerics.GaussianProcesses/README.md) (in releases after 0.20.0). [Reverse-mode differentiation](numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) (in development, no package yet) |
| `openapi/` | [OpenAPI schemas for value types in ASP.NET Core](openapi/src/Axiotypic.OpenApi/README.md) |
| `outcomes/` | [Operation outcomes as C# unions](outcomes/src/Axiotypic.Outcomes/README.md), [notifications and diagnostic codes](outcomes/src/Axiotypic.Notifications/README.md) |
| `plot/` | [Statistical figures](plot/src/Axiotypic.Plot/README.md) and [F# functions for composing them](plot/src/Axiotypic.Plot.FSharp/README.md) (in development, no package yet) |
| `sql/` | [Reviewed SQL Server DACPAC deployment](sql/src/Axiotypic.Sql.Deployment/README.md), [a command-line tool for it](sql/src/Axiotypic.Sql.Deployment.Tool/README.md) and [tests that an EF Core model matches a SQL project](sql/src/Axiotypic.Sql.EntityFrameworkCore.Testing/README.md) |
| `typography/` | [Font reading, text shaping and line layout](typography/src/Axiotypic.Typography/README.md) and [the DejaVu Sans font](typography/src/Axiotypic.Typography.Fonts.DejaVuSans/README.md) (in development, no package yet) |
| `values/` | [Value types and quantities](values/src/Axiotypic.Values/README.md), [F# units of measure](values/src/Axiotypic.Values.FSharp/README.md), [abstractions](values/src/Axiotypic.Values.Abstractions/README.md) and [source generators](values/src/Axiotypic.Values.Generators/README.md) |
| `values-efcore/` | [EF Core value converters for value types and quantities](values-efcore/src/Axiotypic.Values.EntityFrameworkCore/README.md) |

### Layout of a family

```text
<family>/
  src/<project>/
  test/<project>.Tests/
  benchmarks/<project>.Benchmarks/
  <family>.slnf
```

- **Build properties.** Every project takes the root `Directory.Build.props`, including the shared version. A family
  that needs settings of its own adds a `Directory.Build.props` that imports the root one with `GetPathOfFileAbove`.
  It never sets a version.
- **Target frameworks.** Libraries target `$(LibraryTargetFrameworks)` by default. Source generators target `netstandard2.0`
  and link the code they share from `eng/generators`.
- **Tests.** Projects named `*.Tests` are test projects. `Directory.Build.targets` sets them up with xUnit v3
  on Microsoft.Testing.Platform.
- **Benchmarks.** Optional `*.Benchmarks` projects use BenchmarkDotNet. CI builds them without running them.
- **Versions and releases.** All families share one version and release together. See [releases](#releases).
- **CI.** Pull requests and pushes to `main` build and test the whole solution on Ubuntu and Windows
  (x64 and Arm64), and [check spelling and lint](#check-spelling-and-lint). The code analyzers run
  once, on Ubuntu Arm64. The other builds also run F# scripts from `docs/`. The [full checks](.github/workflows/full.yml)
  add the tests that need a SQL Server and the packages of every family. They run each night and before a release.

## Design proposals

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) divides the work into streams and tasks,
and shows what is ready, blocked or finished. The [workplan](docs/workplan.md) gives the reasons for the order and the
rules that the streams share.

| Area | Start with | Then |
| --- | --- | --- |
| Statistical models | [Common API for regression and Bayesian models](docs/statistical-modelling.md) and [F# guide](docs/statistical-modelling-fsharp.md) | [Remaining work and the NetMC migration](docs/statistical-modelling-plan.md), Bayesian models in [C#](docs/bayesian-csharp-api.md) and [F#](docs/bayesian-fsharp-api.md), [hierarchical formulas](docs/hierarchical-formulas.md), [correlated effects](docs/bayesian-correlated-effects.md) and [multiple slopes](docs/multiple-varying-slopes.md) |
| Machine learning | [Plan](docs/machine-learning-plan.md) | [C# and F# API](docs/machine-learning-api.md), [CPU execution, ML.NET and ONNX](docs/machine-learning-execution.md) and [Gaussian processes](docs/gaussian-processes.md) |
| Forecasting and financial planning | [Plan](docs/forecasting-plan.md) | |
| Validation | [Datasets and reference software](docs/numerical-validation.md) | |
| Drawing and typography | [Plan for both families](docs/drawing-typography-plan.md) | [Drawing](docs/drawing.md), [typography](docs/typography.md), [typography production plan](docs/typography-production-plan.md), [shaping work](docs/typography-shaping-work.md) and [owning the forked source](docs/typography-upstream.md) |
| Typography experiments | [Managed readers, Unicode and shapers](docs/typography-evaluation.md) | [Shaping and reader comparison](docs/typography-shaping-comparison.md), [hybrid prototype](docs/typography-hybrid/README.md) and [Skia and HarfBuzz review](docs/typography-skia-review.md) |
| Plotting | [Plan](docs/plotting-plan.md) | [C# and F# API](docs/plotting-api.md), [rendering and WinUI](docs/plotting-rendering.md), [contract signatures](docs/plotting-contracts/README.md) and [the pull requests for all three families](docs/plotting-implementation-plan.md) |
| Documentation site | [Plan](docs/documentation-site.md) | |

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

To check one family, substitute its solution filter in both commands, for example `numerics/numerics.slnf`.

### Run the fast tests while you work

This builds a family without the code analyzers and runs only its fast tests:

```shell
dotnet test --solution numerics/numerics.slnf -p:RunAnalyzers=false --filter-not-trait "Tier=*"
```

Before you commit, run the two commands above. They include the analyzers, which report style errors and changes to the
public API, and the tests that this leaves out.

A test is fast unless it has one of these marks:

| Mark | Meaning |
| --- | --- |
| `[Trait("Tier", "Slow")]` | Runs inside the test process, but takes more than about two seconds when the whole solution is tested |
| `[Trait("Tier", "Functional")]` | Needs a server or starts another program |
| `[Trait("Tier", "Acceptance")]` | Runs only on request, to decide whether a release is fit to ship |

- **What to mark.** Mark a method, or a class when most of its tests qualify. Add up the cases of a theory. Do not mark
  a test that is slow only when it runs first, because the next test would then pay for the same startup.
- **Finding slow tests.** Add `--show-slowest-tests 20` to a test command.
- **One group.** Use `--filter-trait "Tier=Functional"`. Acceptance tests also need `--explicit on`.
- **CI.** Pull requests ignore the marks and run every test except the acceptance tests and those that need a SQL Server.
  The full checks add the ones that need a SQL Server, and so does a pull request that changes the SQL deployment code.

### Tests that need a SQL Server

The deployment tests in `sql/` that need a SQL Server are skipped unless `AXIOTYPIC_SQL_TESTS_CONNECTION` holds a
connection string. Use a local server and a login that may create databases. The tests also need `sqlpackage` on the
path. They create databases whose names start with `axiotypic-sql-test-` and drop each one. The
[SQL Server workflow](.github/workflows/sql-server.yml) runs them all, and shows how to start a server in a container.

### Public API baselines

Each published C# library lists its public API in two files beside its project. The build fails when the code and
the lists differ, so every API change shows in the pull request.

- `PublicAPI.Shipped.txt` lists the API of the last release.
- `PublicAPI.Unshipped.txt` lists the changes since then.

To add an API, write the code, then record it. The build may fail with RS0016 until you run the second command, which
needs the source generators that the first one builds in the default Debug configuration. Without them, it leaves out
generated members. If several libraries changed, repeat both commands until the build succeeds.

```shell
dotnet build Axiotypic.slnx
dotnet format analyzers Axiotypic.slnx --diagnostics RS0016 --include-generated
```

To remove a shipped API, copy its line to `PublicAPI.Unshipped.txt` and put `*REMOVED*` in front of it. A new name,
type or nullability is a removal and an addition, and so is a renamed parameter. These changes can break callers, so
explain them in the pull request. To remove an API that has not shipped, delete its line.

F# libraries declare their public API in signature files, and source generators have none.

A library in development, with `IsPackable` set to `false`, needs no lists. To review its API before the first release,
draft them:

1. Set `TrackPublicApi` and `RequireDocumentation` to `true` in the project. The build then checks the API and its
   documentation as it would for a package.
2. Add both files with the single line `#nullable enable`, then record the API as above.

Everything stays in `PublicAPI.Unshipped.txt`. A release leaves that list alone until `IsPackable` is `true`. Remove
both properties when you publish the library.

### Check spelling and lint

The .NET build checks C#, including its formatting, and compiles F#. Separate tools check the spelling of
documentation, scripts and workflows and the formatting of F#, and lint Markdown, Python, R, YAML and PowerShell.
Install [Node.js](https://nodejs.org/) 22.18 or later, [pnpm](https://pnpm.io/), [uv](https://docs.astral.sh/uv/) and
PowerShell 7.4 or later, then run:

```shell
pnpm install
pnpm lint
```

`pnpm lint` runs every check. To run one, name it:

| Command | Tool | Settings |
| --- | --- | --- |
| `pnpm lint:spelling` | [CSpell](https://cspell.org/) | `cspell.config.yaml` |
| `pnpm lint:markdown` | [markdownlint](https://github.com/DavidAnson/markdownlint-cli2) | `.markdownlint-cli2.yaml` |
| `pnpm lint:fsharp` | [Fantomas](https://fsprojects.github.io/fantomas/), pinned in `dotnet-tools.json` | `.editorconfig` and `.fantomasignore` |
| `pnpm lint:python` | [Ruff](https://docs.astral.sh/ruff/) | `pyproject.toml` |
| `pnpm lint:r` | [Jarl](https://jarl.etiennebacher.com/), which needs no R installation | The defaults |
| `pnpm lint:yaml` | [yamllint](https://yamllint.readthedocs.io/) | `.yamllint.yaml` |
| `pnpm lint:powershell` | [PSScriptAnalyzer](https://github.com/PowerShell/PSScriptAnalyzer) | `PSScriptAnalyzerSettings.psd1` |

Add `--fix` to the Markdown, Python and R commands to correct what the tool can. To format F#, run
`dotnet fantomas .` after `pnpm lint:fsharp` or `dotnet tool restore` has installed it. Use US English in
documentation, comments and names. Put a correct word that the dictionaries lack in the `words` list in
`cspell.config.yaml`.

### Write a script

Write a new script in C#, and not in PowerShell. Choose between two places:

- **A task on packages or releases** is a command of
  [`eng/src/Axiotypic.Engineering`](eng/src/Axiotypic.Engineering/Program.cs), an ordinary console project. Its commands
  share code and tests. To list them, run `dotnet run --project eng/src/Axiotypic.Engineering`. The command that
  publishes holds a secret, so the project references no packages.
- **A script that shares no code with those commands** is a
  [file-based app](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps). The SDK that `global.json` names builds
  the file and runs it. The [check of the plotting examples](docs/plotting-contracts/Check.cs) is one to copy.

Run a file-based app with this command:

```shell
dotnet run --file path/to/Script.cs -- <arguments>
```

When you write one, follow these rules:

- **Logic in a second file.** Keep the script short. Put the rest in a file that it names with `#:include`, and compile
  that file into `eng/test/Axiotypic.Engineering.Tests` to test it. The SDK then keeps the built script and rebuilds it
  when either file changes. With `#:project`, or a wildcard in `#:include`, it does more work on every run.
- **`--` before the arguments.** Without it, a script that is already built takes longer to start.
- **`#:property IsPackable=false`.** Otherwise the script gets the settings of a published library.
- **Paths.** Find the script's own directory with `AppContext.GetData("EntryPointFileDirectoryPath")`. CI changes the
  value of `[CallerFilePath]`.
- **Secrets.** Build the script in an earlier step that has no secret. Then give the secret to
  `dotnet run --no-build --file`, so that no build can read it.

The SDK builds a file-based app with the same rules as the rest of the C#, but only when it runs. The solution holds the
files that the tests compile, and not the app itself. To format the app, run `dotnet format path/to/Script.cs`.

### Validate packages

Use the .NET SDK and a checkout with release tags. The command checks one family's packages: it compares their public
APIs with a baseline release, checks their contents, and restores them from a local NuGet feed into standalone programs
that it then runs. It needs no package credentials. [Measurements](measurements/eng/README.md) is one family that has
these checks. To add another family, follow the [guide](eng/packages/README.md#add-a-family).

```shell
git fetch origin --tags
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages measurements
```

### Update the Python reference values

Numerics tests compare results with values recorded from NumPy, SciPy, pandas, mpmath and NIST. The tests read JSON
files, so building and testing need no Python. To add a case or move to newer Python packages, follow the
[reference values guide](numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md). It lists what each script
writes and the uv commands to run.

### Run benchmarks

Run the Numerics benchmarks in Release mode from the repository root.
See [decimal series measurements](numerics/benchmarks/Decimal-series.md) for the cost of boxed cells and F# copies.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*"
```

Use a narrower filter such as `"*Sum*"` or `"*SeriesValue*"` to select benchmarks. Add `--job Dry` for
a quick check that the selected cases run. BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results/`.

See the measurements for [distances and clustering](numerics/benchmarks/Clustering-performance.md),
[tensor reductions](numerics/benchmarks/Tensor-reductions-performance.md),
[dense linear algebra](numerics/benchmarks/Linear-algebra-performance.md),
[matrix products and batched solves](numerics/benchmarks/Dense-operations-performance.md),
[least squares and regression](numerics/benchmarks/Least-squares-performance.md),
[Learning pipelines and Gaussian processes](learning/benchmarks/Learning-performance.md),
[SVD, symmetric eigenproblems and minimum-norm solves](numerics/benchmarks/Spectral-performance.md),
[interpolation and smoothing](numerics/benchmarks/Interpolation-performance.md),
[statistical resampling](numerics/benchmarks/Statistical-resampling-performance.md),
[optimization and root finding](numerics/benchmarks/Optimization-performance.md),
[batch losses and gradients](numerics/benchmarks/Losses-performance.md),
[reverse-mode differentiation](numerics/benchmarks/Differentiation-performance.md),
[SGD and Adam updates](numerics/benchmarks/Stochastic-optimizers-performance.md),
[numerical integration](numerics/benchmarks/Integration-performance.md),
[differential equations](numerics/benchmarks/Differential-equations-performance.md),
[missing values](numerics/benchmarks/NA-performance.md) and
[Fourier transforms and signal processing](numerics/benchmarks/Signal-processing-performance.md).

## Packages

Every package is on a public feed on feedz.io that needs no sign-in:

```text
https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json
```

All packages share one version. Reference every Axiotypic package at the same version. To add the feed to a
`NuGet.config` and keep the versions together, see [use the feed](docs/versioning.md#use-the-feed).

## Releases

The [versioning policy](docs/versioning.md) sets out how the shared version changes and how pre-releases work.
To release, follow [publish a release](docs/versioning.md#publish-a-release):

1. Set `AxiotypicVersion` in [`eng/Version.props`](eng/Version.props). Run
   `dotnet run --project eng/src/Axiotypic.Engineering -- ship-api` to move every published library's API changes to its
   [shipped list](#public-api-baselines). Merge both changes to `main`.
2. Tag the merge commit `v<version>` and push the tag.

`publish.yml` checks that the tag is on `main`, matches the version, advances past every earlier release and has
no unshipped API changes. It runs the [full checks](.github/workflows/full.yml), which also
[validate the packages](#validate-packages) of each family that has a package contract, and the
[long calibration](docs/numerical-validation.md#what-the-committed-check-does). When everything passes, it pushes every
package to feedz.io in dependency order and creates a GitHub release. A manual run from `main` rehearses all of this
without pushing.

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** NuGet vulnerability advisories remain warnings. See
  [analyzer settings](eng/analyzers.globalconfig) for rule severities. Public library APIs need XML documentation.
- **The build checks the code style.** [.editorconfig](.editorconfig) sets formatting, file headers and code-style
  preferences. To apply them to C#, run `dotnet build Axiotypic.slnx` in the default Debug configuration, then
  `dotnet format Axiotypic.slnx`. Without the source generators that the build makes, `dotnet format` adds methods
  that throw `NotImplementedException`. To format F#, run `dotnet tool restore`, then `dotnet fantomas .`.
  `pnpm lint` checks the formatting of F# and everything that is not C# or F#.
- **Package versions are central,** in `Directory.Packages.props`. The .NET tools' versions are in
  `dotnet-tools.json`.
- **Coding standards.** [This page](docs/coding-standards.md) covers what the build and the linters cannot check, such as
  limits on input, tests that can fail and evidence for speed.
- **`main` is protected.** Every change needs a pull request and passing checks: the five builds in
  [`ci.yml`](.github/workflows/ci.yml), and [`lint.yml`](.github/workflows/lint.yml). Merge with a squash or a merge
  commit. Rebase merges are not allowed. No one can bypass this. A GitHub ruleset lists the checks by name, and a
  build's name includes its runner. If a change renames a check, an administrator must update the ruleset before it
  can merge.
- **Prose does not start a build.** If a change touches only Markdown and `cspell.config.yaml`, CI skips the five
  builds, and GitHub counts them as passed. Lint still runs. It also compiles the examples on the plotting pages.

## Contributing

To take a task from an issue to a merged pull request, follow the [contributor guide](CONTRIBUTING.md). To report a
security problem, follow the [security policy](SECURITY.md).

## License

This repository is licensed under the [MIT License](LICENSE).
