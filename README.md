# axiotypic-dotnet

General-purpose .NET libraries.

## Families

| Directory | Family |
| --- | --- |
| `bayesian/` | [Bayesian inference](bayesian/src/Axiotypic.Bayesian/README.md) (in development, no package yet) |
| `collections/` | [Value-equality collections and pooled array builders](collections/src/Axiotypic.Collections/README.md) |
| `globalization/` | [Language tags and ISO language and country codes](globalization/src/Axiotypic.Globalization/README.md) |
| `language/` | [Linguistic annotations, Universal Dependencies, CoNLL-U and JSON](language/src/Axiotypic.Language.Annotations/README.md) |
| `language-efcore/` | [EF Core value converters for linguistic annotations](language-efcore/src/Axiotypic.Language.Annotations.EntityFrameworkCore/README.md) |
| `localization/` | [Typed methods for .restext files](localization/src/Axiotypic.Localization.Generators/README.md) and [resource lookup by culture](localization/src/Axiotypic.Localization.Resources/README.md) |
| [`measurements/`](measurements/README.md) | [Variable definitions, measurement scales, domains and catalogs](measurements/src/Axiotypic.Measurements/README.md), [observations, missing results and batches](measurements/src/Axiotypic.Observations/README.md) and [projections to Numerics](measurements/src/Axiotypic.Measurements.Numerics/README.md) |
| `numerics/` | [Ranges](numerics/src/Axiotypic.Numerics.Ranges/README.md), [labeled series, data frames and statistics](numerics/src/Axiotypic.Numerics/README.md), [F# measured reductions](numerics/src/Axiotypic.Numerics.FSharp/README.md), [tensor reductions](numerics/Tensor-reductions.md), [dense linear algebra](numerics/Linear-algebra.md), [least squares](numerics/Least-squares.md), [interpolation](numerics/Interpolation.md), [integration](numerics/Integration.md), [Fourier transforms and signal processing](numerics/Signal-processing.md), [resampling](numerics/Statistical-resampling.md) and [optimization](numerics/Optimization.md); [design matrices and formulas](numerics/src/Axiotypic.Modelling/README.md) and [regression models](numerics/src/Axiotypic.Numerics.Regression/README.md) (in development, no packages yet) |
| `outcomes/` | [Operation outcomes as C# unions](outcomes/src/Axiotypic.Outcomes/README.md), [notifications and diagnostic codes](outcomes/src/Axiotypic.Notifications/README.md) |
| `values/` | [Primitives](values/src/Axiotypic.Values.Primitives/README.md), [value types and quantities](values/src/Axiotypic.Values/README.md), [F# units of measure](values/src/Axiotypic.Values.FSharp/README.md), [abstractions](values/src/Axiotypic.Values.Abstractions/README.md) and [source generators](values/src/Axiotypic.Values.Generators/README.md) |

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
  (x64 and Arm64), and [check spelling and lint](#check-spelling-and-lint). Releases build and test the whole
  solution on Ubuntu 26.04 (Arm64), and pack and publish on Ubuntu 26.04 (x64).

## Design proposals

The [statistical modeling proposal](docs/statistical-modelling.md) describes how regression and Bayesian models
share design matrices, terms, contrasts and responses. The [F# guide](docs/statistical-modelling-fsharp.md)
shows how to use the builder and formulas. The Bayesian API pages use the same hierarchical model
to compare [C# methods and delegates](docs/bayesian-csharp-api.md) with
[F# computation expressions](docs/bayesian-fsharp-api.md).
The [hierarchical formulas](docs/hierarchical-formulas.md)
express varying intercepts and slopes in both languages. The
[multiple-slope example](docs/multiple-varying-slopes.md) includes a runnable LKJ reference.
The [implementation plan](docs/statistical-modelling-plan.md) sets out the remaining work and the NetMC migration.

The [machine learning plan](docs/machine-learning-plan.md) builds on this work. It covers C# and F# APIs,
CPU execution, Gaussian processes, neural training and integration with ML.NET and ONNX.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

To check one family, substitute its solution filter in both commands, for example `numerics/numerics.slnf`.

### Public API baselines

Each published C# library lists its public API in two files beside its project. The build fails when the code and
the lists differ, so every API change shows in the pull request.

- `PublicAPI.Shipped.txt` lists the API of the last release.
- `PublicAPI.Unshipped.txt` lists the changes since then.

To add an API, write the code, then record it. The build may fail with RS0016 until you run the second command, which
needs the source generators that the first one builds. If several libraries changed, repeat both commands until the
build succeeds.

```shell
dotnet build Axiotypic.slnx
dotnet format analyzers Axiotypic.slnx --diagnostics RS0016 --include-generated
```

To remove a shipped API, copy its line to `PublicAPI.Unshipped.txt` and put `*REMOVED*` in front of it. A new name,
type or nullability is a removal and an addition, and so is a renamed parameter. These changes can break callers, so
explain them in the pull request. To remove an API that has not shipped, delete its line.

F# libraries declare their public API in signature files, and source generators have none. A library that is not
published has no lists. Before you publish one, add both files with the single line `#nullable enable`, then record
its API.

### Check spelling and lint

The .NET build checks C#, including its formatting, and compiles F#. Separate tools check the spelling of
documentation, scripts and workflows and the formatting of F#, and lint Markdown, Python, R, YAML and PowerShell.
Install [pnpm](https://pnpm.io/), [uv](https://docs.astral.sh/uv/) and PowerShell 7.4 or later, then run:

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

### Validate packages

Use PowerShell 7.2 or later and a checkout with release tags. The first two scripts test the package and
release rules. The [Measurements checks](measurements/eng/README.md) compare the public APIs of all three
Measurements packages with their baseline release and exercise standalone C# and F# consumers using a local NuGet
feed. None of them needs package credentials.

```powershell
git fetch origin --tags
./eng/packages/Test-PackageChecks.ps1
./eng/packages/Test-PackageRelease.ps1
./measurements/eng/Validate-Packages.ps1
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
[least squares and regression](numerics/benchmarks/Least-squares-performance.md),
[SVD, symmetric eigenproblems and minimum-norm solves](numerics/benchmarks/Spectral-performance.md),
[interpolation and smoothing](numerics/benchmarks/Interpolation-performance.md),
[statistical resampling](numerics/benchmarks/Statistical-resampling-performance.md),
[optimization and root finding](numerics/benchmarks/Optimization-performance.md),
[numerical integration](numerics/benchmarks/Integration-performance.md) and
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

1. Set `AxiotypicVersion` in [`eng/Version.props`](eng/Version.props). Run `./eng/api/Set-ShippedApi.ps1` in
   PowerShell 7.4 or later to move every library's API changes to its [shipped list](#public-api-baselines). Merge
   both changes to `main`.
2. Tag the merge commit `v<version>` and push the tag.

`publish.yml` checks that the tag is on `main`, matches the version, advances past every earlier release and has
no unshipped API changes. It builds and tests the whole solution, packs and validates every package and pushes them
to feedz.io in dependency order. It then creates a GitHub release. A manual run from `main` rehearses all of this
without pushing.

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** NuGet vulnerability advisories remain warnings. See
  [analyzer settings](eng/analyzers.globalconfig) for rule severities. Public library APIs need XML documentation.
- **The build checks the code style.** [.editorconfig](.editorconfig) sets formatting, file headers and code-style
  preferences. Run `dotnet format Axiotypic.slnx` to apply them to C#, and `dotnet fantomas .` to format F#.
  `pnpm lint` checks the formatting of F# and everything that is not C# or F#.
- **Package versions are central,** in `Directory.Packages.props`. The .NET tools' versions are in
  `dotnet-tools.json`.

## License

This repository is licensed under the [MIT License](LICENSE).
