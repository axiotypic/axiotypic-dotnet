# axiotypic-dotnet

General-purpose .NET libraries.

## Families

| Directory | Family |
| --- | --- |
| `collections/` | [Value-equality collections and pooled array builders](collections/src/Axiotypic.Collections/README.md) |
| `localization/` | [Typed methods for .restext files](localization/src/Axiotypic.Localization.Generators/README.md) and [resource lookup by culture](localization/src/Axiotypic.Localization.Resources/README.md) |
| `numerics/` | [Ranges](numerics/src/Axiotypic.Numerics.Ranges/README.md), [labelled series, data frames and statistics](numerics/src/Axiotypic.Numerics/README.md) |
| `outcomes/` | [Operation outcomes as C# unions](outcomes/src/Axiotypic.Outcomes/README.md), [notifications and diagnostic codes](outcomes/src/Axiotypic.Notifications/README.md) |
| `values/` | [Primitives](values/src/Axiotypic.Values.Primitives/README.md), [value types](values/src/Axiotypic.Values/README.md), [abstractions](values/src/Axiotypic.Values.Abstractions/README.md) and [source generators](values/src/Axiotypic.Values.Generators/readme.md) |

### Layout of a family

```text
<family>/
  src/<project>/
  test/<project>.Tests/
  benchmarks/<project>.Benchmarks/
  <family>.slnf
  Directory.Build.props
```

- **Build properties.** The family's `Directory.Build.props` imports the root one with `GetPathOfFileAbove`
  and sets the family's version.
- **Target frameworks.** Libraries target `$(LibraryTargetFrameworks)` by default. Source generators target `netstandard2.0`.
- **Tests.** Projects named `*.Tests` are test projects. `Directory.Build.targets` sets them up with xUnit v3
  on Microsoft.Testing.Platform.
- **Benchmarks.** Optional `*.Benchmarks` projects use BenchmarkDotNet. CI builds them without running them.
- **Release tags** take the form `<family>/v<version>`. See [releases](#releases).
- **CI.** Pull requests and pushes to `main` build and test the whole solution on Ubuntu and Windows
  (x64 and Arm64). Releases run on Ubuntu 26.04 (Arm64) and use the tagged family's solution filter.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

To check one family, substitute its solution filter in both commands, for example `numerics/numerics.slnf`.

### Update the Python reference values

Numerics tests compare results with recorded NumPy, SciPy and pandas values, and the distributions with values
calculated by mpmath to at least 50 digits. The tests read JSON files, so building and testing need no Python. To add
a case or move to newer Python packages, install [uv](https://docs.astral.sh/uv/), edit a script or `pyproject.toml`,
and run:

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv lock
uv run --locked generate.py
uv run --locked distributions.py
```

`coefficients.py` derives the constants that the distributions use, and writes `DistributionCoefficients.cs`. Run it
only to change a fit.

uv installs the Python version and packages that the project names. Commit `uv.lock` and the JSON files with
the change, and check any value that moved.

### Run benchmarks

Run the Numerics benchmarks in Release mode from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*"
```

Use a narrower filter such as `"*Sum*"` or `"*SeriesValue*"` to select benchmarks. Add `--job Dry` for
a quick check that the selected cases run. BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results/`.

## Releases

1. Set the family's `Version` in its `Directory.Build.props`, and merge that change to `main`.
2. Tag the merge commit `<family>/v<version>` and push the tag.

`publish.yml` checks that the tag is on `main` and matches the family's version, builds and tests the
family, and pushes the family's own packages to the repository owner's GitHub Packages feed. A package
that depends on another family needs that family's version on the feed first. Release Collections,
then Values, then Numerics. Localization and Outcomes each stand alone. A rerun skips versions already on the feed.

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** NuGet vulnerability advisories remain warnings. See
  [analyzer settings](eng/analyzers.globalconfig) for rule severities. Public library APIs need XML documentation.
- **Package versions are central,** in `Directory.Packages.props`.

## License

This repository is licensed under the [MIT License](LICENSE).
