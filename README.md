# axiotypic-dotnet

Open-source .NET libraries for C# and F#. Their subjects include statistics and numerical work, measurements, validated
value types, language and country codes, and command-line tools.

The libraries have not reached version 1.0.0, so a new release can change an API. The
[release notes](https://github.com/axiotypic/axiotypic-dotnet/releases) describe each breaking change.

## Install a package

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), and a project that targets `net11.0` or
later. The packages are on a public feed on feedz.io, not on nuget.org. The feed needs no sign-in.

In your project's directory, create a `nuget.config`, add the feed to it and add a package:

```shell
dotnet new nugetconfig
dotnet nuget add source https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json --name axiotypic --configfile nuget.config
dotnet add package Axiotypic.Statistics
```

If you already have a `nuget.config`, skip the first command and give the path of your file in the second.

This program prints the mean and standard deviation of one sample, and its correlation with another:

```csharp
using Axiotypic.Statistics;

double[] before = [12.1, 11.4, 13.0, 12.6, 11.9];
double[] after = [13.2, 12.0, 13.9, 13.1, 12.7];

Console.WriteLine(before.Mean());                           // 12.2
Console.WriteLine(before.StandardDeviation());              // 0.6204836822995426
Console.WriteLine(Stats.PearsonCorrelation(before, after)); // 0.9410934867759008
```

`Stats` holds these methods, so `Stats.Mean(before)` is the same as `before.Mean()`.

All packages share one version. If you use several, give them all the same version. Only the latest release is supported.
The [versioning policy](docs/versioning.md) says what a new version can change. It also shows a
[`NuGet.config`](docs/versioning.md#use-the-feed) that takes only Axiotypic packages from this feed, so that no other
package can come from it.

### Packages with new names

After version 0.24.0, series and data frames, statistics, and machine learning have packages and namespaces with names of
their own. The guides here use the new names. If you use version 0.24.0 or earlier, read the names on the left instead.

| Up to version 0.24.0 | Later versions |
| --- | --- |
| `Axiotypic.Numerics` | `Axiotypic.DataFrames` for series and data frames, `Axiotypic.Statistics` for statistics, tests and distributions, and `Axiotypic.Numerics` for the rest |
| `Axiotypic.Numerics.FSharp` | `Axiotypic.DataFrames.FSharp` for data frames, and `Axiotypic.Statistics.FSharp` for units of measure |
| `Axiotypic.Modeling` | `Axiotypic.Statistics.Modeling` |
| `Axiotypic.Numerics.Regression` | `Axiotypic.Statistics.Regression` |
| `Axiotypic.Numerics.GaussianProcesses` | `Axiotypic.Statistics.GaussianProcesses` |
| `Axiotypic.Bayesian` | `Axiotypic.Statistics.Bayesian` |
| `Axiotypic.Bayesian.FSharp` | `Axiotypic.Statistics.Bayesian.FSharp` |
| `Axiotypic.Learning` | `Axiotypic.MachineLearning` |
| `Axiotypic.Learning.GaussianProcesses` | `Axiotypic.MachineLearning.GaussianProcesses` |

To move a project, replace each package on the left with those on the right that you use. Then change the namespaces in
the same way. The formats of saved files did not change, so files from the old packages still load.

## Use a package in a browser app

If an app targets .NET 11 and runs in the browser, such as a Blazor WebAssembly app, add this property to the app's
project file:

```xml
<PropertyGroup>
  <UseMonoRuntime>false</UseMonoRuntime>
</PropertyGroup>
```

**Without the property, an app that uses `Axiotypic.Numerics` does not build, and gives the error `AXNU0001`.** The same
is true if another package brings in Numerics. .NET 11 runs these apps on the Mono runtime by default, and a fault there
makes comparisons return wrong values. In a test app, every call to `series.GreaterThan(50)` on `double` values gave a
wrong answer after the first 512 calls.

**Versions up to 0.22.0 do not stop the build.** An app that uses one of them without the property can get the wrong
values, with no error.

The property selects the CoreCLR runtime, which gave the right answer each time. The packages are not supported on Mono.
.NET 12 removes Mono for the browser, so an app that targets .NET 12 will not need the property.

CI runs small programs on CoreCLR in Node.js. They use the Causal, Causal.Modeling, Causal.Plot, Causal.Regression,
Content, DataFrames, DataFrames.Csv, DataFrames.FSharp, DataFrames.Import, DataFrames.Spss, Drawing, Drawing.Raster,
Drawing.Text, MachineLearning, MachineLearning.Bayesian, MachineLearning.Explainability,
MachineLearning.Explainability.Plot, MachineLearning.GaussianProcesses, MachineLearning.Modeling, Measurements,
Numerics, Observations, Plot, Plot.FSharp, Plot.Raster, Statistics, Statistics.Bayesian, Statistics.FSharp,
Statistics.GaussianProcesses, Statistics.Modeling, Statistics.Regression, Typography, Typography.Fonts.DejaVuSans and
Typography.Fonts.NotoSansMath packages. The other packages are not tested for the browser.
Microsoft [planned an early
preview](https://github.com/dotnet/runtime/issues/121511) of CoreCLR in the browser for .NET 11, so test your app well
before you release it.

## Families

Each directory holds a family of related libraries. Each link opens a guide. A library marked "in development" has no
package yet, but you can build it from source.

| Directory | Family |
| --- | --- |
| `bayesian/` | [Bayesian inference](bayesian/src/Axiotypic.Statistics.Bayesian/README.md), [F# computation expressions](bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md), [figures](bayesian/src/Axiotypic.Statistics.Bayesian.Plot/README.md) and [how to move from NetMC](bayesian/Move-from-NetMC.md) |
| `causal/` | [Causal graphs and conditional independence](causal/src/Axiotypic.Causal/README.md), [graph diagrams](causal/src/Axiotypic.Causal.Plot/README.md), [regression checks](causal/src/Axiotypic.Causal.Modeling/README.md), [frequentist estimates](causal/src/Axiotypic.Causal.Regression/README.md) and [Bayesian estimates](causal/src/Axiotypic.Causal.Bayesian/README.md) |
| `collections/` | [Value-equality collections and pooled array builders](collections/src/Axiotypic.Collections/README.md) |
| `commandline/` | [Errors, cancellation, exit codes and results for command-line tools](commandline/src/Axiotypic.CommandLine/README.md), and [finding, running and stopping other programs](commandline/src/Axiotypic.Processes/README.md) |
| `content/` | [Values that describe themselves, written as text, Markdown or HTML](content/src/Axiotypic.Content/README.md) |
| `core/` | [Instants, three-valued logic, missing values, ranges, ASCII and binary values, and repeatable hashes](core/src/Axiotypic.Core/README.md) |
| `cosmos/` | [Azure Cosmos DB change feed processor with retries and quarantine](cosmos/src/Axiotypic.Cosmos.ChangeFeed/README.md) and [session tokens carried between processes](cosmos/src/Axiotypic.Cosmos.SessionTokens/README.md) |
| `drawing/` | [2D pictures and SVG](drawing/src/Axiotypic.Drawing/README.md), [text outlines](drawing/src/Axiotypic.Drawing.Text/README.md) and [pixels and PNG](drawing/src/Axiotypic.Drawing.Raster/README.md) |
| `globalization/` | [Language tags, ISO language, country and currency codes, and money](globalization/src/Axiotypic.Globalization/README.md), [EF Core value converters for the tags and codes](globalization/src/Axiotypic.Globalization.EntityFrameworkCore/README.md) and [OpenAPI schemas](globalization/src/Axiotypic.Globalization.OpenApi/README.md) |
| `language/` | [Linguistic annotations, Universal Dependencies, CoNLL-U and JSON](language/src/Axiotypic.Language.Annotations/README.md) and [EF Core value converters for them](language/src/Axiotypic.Language.Annotations.EntityFrameworkCore/README.md) |
| `learning/` | [Regression, classification with two or more classes, k-means clusters, word counts and cross-validation](learning/src/Axiotypic.MachineLearning/README.md), [exact Gaussian process regression](learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md), [SHAP explanations](learning/src/Axiotypic.MachineLearning.Explainability/README.md), [feature plans and saved ridge predictors for named columns](learning/src/Axiotypic.MachineLearning.Modeling/README.md), [SHAP explanations across posterior draws](learning/src/Axiotypic.MachineLearning.Bayesian/README.md) and [SHAP figures](learning/src/Axiotypic.MachineLearning.Explainability.Plot/README.md). [Decision trees](learning/src/Axiotypic.MachineLearning.Trees/README.md) are in development. The [ML.NET](learning/src/Axiotypic.MachineLearning.MLNet/README.md) and [ONNX](learning/src/Axiotypic.MachineLearning.Onnx/README.md) trials are available from source only |
| `localization/` | [Typed methods for .restext files](localization/src/Axiotypic.Localization.Generators/README.md) and [resource lookup by culture](localization/src/Axiotypic.Localization.Resources/README.md) |
| [`measurements/`](measurements/README.md) | [Variable definitions, measurement scales, domains and catalogs](measurements/src/Axiotypic.Measurements/README.md), [observations, missing results and batches](measurements/src/Axiotypic.Observations/README.md) and [projections to series and data frames](measurements/src/Axiotypic.Measurements.Numerics/README.md) |
| `numerics/` | [Linear algebra, optimization, integration, signal processing and random numbers](numerics/src/Axiotypic.Numerics/README.md), [labeled series and data frames](numerics/src/Axiotypic.DataFrames/README.md) and [their F# functions](numerics/src/Axiotypic.DataFrames.FSharp/README.md), [data frames from records, databases and fixed-width files](numerics/src/Axiotypic.DataFrames.Import/README.md), exchange with [Apache Arrow](numerics/src/Axiotypic.DataFrames.Arrow/README.md), [CSV](numerics/src/Axiotypic.DataFrames.Csv/README.md) and [SPSS files](numerics/src/Axiotypic.DataFrames.Spss/README.md), [statistics, tests and distributions](numerics/src/Axiotypic.Statistics/README.md) and [their F# functions](numerics/src/Axiotypic.Statistics.FSharp/README.md). Topic guides cover [tensor reductions](numerics/Tensor-reductions.md), [dense linear algebra](numerics/Linear-algebra.md), [sparse matrices](numerics/Sparse-matrices.md), [least squares](numerics/Least-squares.md), [Gaussian conditioning](numerics/Gaussian-conditioning.md), [interpolation](numerics/Interpolation.md), [integration](numerics/Integration.md), [differential equations](numerics/Differential-equations.md), [Fourier transforms and signal processing](numerics/Signal-processing.md), [resampling](numerics/Statistical-resampling.md) and [optimization](numerics/Optimization.md). [Design matrices and formulas](numerics/src/Axiotypic.Statistics.Modeling/README.md), [regression models](numerics/src/Axiotypic.Statistics.Regression/README.md) and [Gaussian process kernels](numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md). [Reverse-mode differentiation](numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md), [categorical models](numerics/src/Axiotypic.Statistics.Categorical/README.md), [simple forecasts and tests on past data](numerics/src/Axiotypic.Statistics.Forecasting/README.md) and [scores for the answers to a test](numerics/src/Axiotypic.Statistics.ItemResponse/README.md) (in development, no packages yet) |
| `openapi/` | [All three OpenAPI adapters for ASP.NET Core](openapi/src/Axiotypic.OpenApi/README.md) and the [shared schema transformer](openapi/src/Axiotypic.OpenApi.Core/README.md) |
| `outcomes/` | [Operation outcomes as C# unions](outcomes/src/Axiotypic.Outcomes/README.md), [notifications and diagnostic codes](outcomes/src/Axiotypic.Notifications/README.md) and [OpenAPI schemas](outcomes/src/Axiotypic.Notifications.OpenApi/README.md) |
| `plot/` | [Statistical figures](plot/src/Axiotypic.Plot/README.md), [PNG and bitmap export](plot/src/Axiotypic.Plot.Raster/README.md) and [F# functions for composing figures](plot/src/Axiotypic.Plot.FSharp/README.md) |
| `sql/` | [Reviewed SQL Server DACPAC deployment](sql/src/Axiotypic.Sql.Deployment/README.md), [a command-line tool for it](sql/src/Axiotypic.Sql.Deployment.Tool/README.md) and [tests that an EF Core model matches a SQL project](sql/src/Axiotypic.Sql.EntityFrameworkCore.Testing/README.md) |
| `typography/` | [Font reading, text shaping and line layout](typography/src/Axiotypic.Typography/README.md), [the DejaVu Sans font](typography/src/Axiotypic.Typography.Fonts.DejaVuSans/README.md) and [the Noto Sans Math font](typography/src/Axiotypic.Typography.Fonts.NotoSansMath/README.md) |
| `values/` | [Value types and quantities](values/src/Axiotypic.Values/README.md), [F# units of measure](values/src/Axiotypic.Values.FSharp/README.md), [abstractions](values/src/Axiotypic.Values.Abstractions/README.md), [source generators](values/src/Axiotypic.Values.Generators/README.md), [EF Core value converters](values/src/Axiotypic.Values.EntityFrameworkCore/README.md) and [OpenAPI schemas](values/src/Axiotypic.Values.OpenApi/README.md) |

## Get help

To report a bug or ask a question, [open an issue](https://github.com/axiotypic/axiotypic-dotnet/issues/new/choose). To
report a security problem, follow the [security policy](SECURITY.md) and do not open an issue.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

## Contributing

To format C#, run `dotnet run --file eng/Format.cs --`. The script builds the source generators and F# dependencies in
Debug before it runs `dotnet format` on the C# projects. Without the generators, the formatter can mistake generated
methods for missing ones and add methods that throw `NotImplementedException`.

The [contributor guide](CONTRIBUTING.md) takes you from an idea to a merged pull request, and holds the commands and
rules. The [documentation index](docs/README.md) lists the plans for each area and the guides for people who work on the
libraries.

## License

This repository is licensed under the [MIT License](LICENSE).
