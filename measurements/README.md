# Measurements

The Measurements family defines variables, records observations and projects them into series and data frames. All three
packages target .NET 11 and, like every Axiotypic package, share [one version](../docs/versioning.md).

| Task | Package references |
| --- | --- |
| Define variables, scales, domains, codebooks and units | [Axiotypic.Measurements](src/Axiotypic.Measurements/README.md) |
| Record values and missing responses or exchange batches and datasets | [Axiotypic.Observations](src/Axiotypic.Observations/README.md) |
| Analyze an existing survey column or array | [Axiotypic.Measurements.Numerics](src/Axiotypic.Measurements.Numerics/README.md) |
| Project recorded observations into series and frames | `Axiotypic.Observations` and `Axiotypic.Measurements.Numerics` |

Recording and analysis both bring in the definitions package. Recording works without DataFrames. Analyzing existing
columns works without the recording package. The same .NET APIs serve C# and F#.

Before combining observations, check the case and attempt keys in the original batches.
[`CreateCompleteCases`](samples/CompleteCases/README.md) matches rows by source position. Keep the original batches
to recover context and missing reasons from the source indices.

## Install

[Add the Axiotypic feed](../docs/versioning.md#use-the-feed) on feedz.io to your NuGet configuration, alongside
nuget.org. To record observations and project them into data frames, run these commands from your project directory.

```shell
dotnet package add Axiotypic.Observations
dotnet package add Axiotypic.Measurements.Numerics
```

For definitions alone, run `dotnet package add Axiotypic.Measurements`. Keep every Axiotypic package you reference,
including Values, DataFrames, Statistics and Numerics, at the same version. For F# units of measure, add
[Axiotypic.Values.FSharp](../values/src/Axiotypic.Values.FSharp/README.md) for quantity bindings and
[Axiotypic.Statistics.FSharp](../numerics/src/Axiotypic.Statistics.FSharp/README.md) for measured reductions.

## Upgrade from 0.3.0

Measurements 0.3.0, on GitHub Packages, was the family's last release with a version of its own. From 0.19.0 every
Axiotypic package shares one version and comes from feedz.io.

1. Change the feed from GitHub Packages to feedz.io.
2. Update every Axiotypic package you reference to the same version, 0.19.0 or later.
3. Read the [release notes](https://github.com/axiotypic/axiotypic-dotnet/releases) for changes since 0.3.0.

Before each release, the [package checks](eng/README.md) compare the public APIs of all three packages with a baseline
release and read its version 1 exchange fixtures. Existing catalogs, batches and datasets need no migration. Package
versions and variable revisions are independent. Keep the same definition ID when upgrading the library alone.

## Guides

The documentation site has guides with examples in C# and F#. The examples are programs in [samples](samples).

| Guide | Example |
| --- | --- |
| [Define variables](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/define-variables.html) | [Survey](samples/Survey/README.md) |
| [Record observations](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/record-observations.html) | [Recording](samples/Recording/README.md) |
| [Select observations](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/select-observations.html) | [Durations](samples/Durations/README.md) |
| [Summarize a column](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/summarize-columns.html) | [Summaries](samples/Summaries/README.md) |
| [Combine variables](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/combine-variables.html) | [CompleteCases](samples/CompleteCases/README.md) |
| [Exchange definitions and observations](https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/exchange-data.html) | [Exchange](samples/Exchange/README.md) |

For a program that uses the packages, see the [F# consumer](test/PackageConsumers/Analysis.FSharp.Tests/Program.fs)
that records seconds, stores minutes and computes the mean of the observed durations in seconds.
