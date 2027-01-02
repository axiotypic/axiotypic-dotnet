# Libraries

Each link opens the guide for one library. Most guides have examples in C# and F#. To add a package, follow the
[installation guide](../README.md#install-a-package). Two marks show a library that has no package yet. You can build
either kind from source.

- **Next release:** the library gets its first package in the release after 0.27.0.
- **In development:** no release is set.

The names leave out the `Axiotypic.` prefix that every package has. The headings name the directory of each family.

The [documentation site](https://axiotypic.github.io/axiotypic-dotnet/) is a prototype. It explains some of the methods
and has an API reference for some of the libraries.

## Data and statistics

### `numerics/`

| Library | Contents |
| --- | --- |
| [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md) | Labeled series and data frames, with [functions for F#](../numerics/src/Axiotypic.DataFrames.FSharp/README.md) |
| [DataFrames.Import](../numerics/src/Axiotypic.DataFrames.Import/README.md) | Data frames from records, databases and fixed-width files |
| [DataFrames.Csv](../numerics/src/Axiotypic.DataFrames.Csv/README.md), [DataFrames.Arrow](../numerics/src/Axiotypic.DataFrames.Arrow/README.md) and [DataFrames.Spss](../numerics/src/Axiotypic.DataFrames.Spss/README.md) | Data frames to and from CSV, Apache Arrow and SPSS files |
| [Statistics](../numerics/src/Axiotypic.Statistics/README.md) | Descriptive statistics, tests, distributions, resampling and study planning, with [functions for F# units of measure](../numerics/src/Axiotypic.Statistics.FSharp/README.md) |
| [Statistics.Modeling](../numerics/src/Axiotypic.Statistics.Modeling/README.md) | Design matrices and formulas |
| [Statistics.Regression](../numerics/src/Axiotypic.Statistics.Regression/README.md) | Regression models |
| [Statistics.GaussianProcesses](../numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md) | Gaussian process kernels |
| [Numerics](../numerics/src/Axiotypic.Numerics/README.md) | Linear algebra, optimization, integration, signal processing and random numbers |
| [Statistics.Categorical](../numerics/src/Axiotypic.Statistics.Categorical/README.md) | Models for tables of counts (in development) |
| [Statistics.Forecasting](../numerics/src/Axiotypic.Statistics.Forecasting/README.md) | Simple forecasts and tests on past data (in development) |
| [Statistics.ItemResponse](../numerics/src/Axiotypic.Statistics.ItemResponse/README.md) | Scores for the answers to a test (in development) |
| [Numerics.AutomaticDifferentiation](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) | Reverse-mode differentiation (in development) |

These guides cover one topic each:

- **Matrices:** [tensor reductions](../numerics/Tensor-reductions.md),
  [dense linear algebra](../numerics/Linear-algebra.md), [sparse matrices](../numerics/Sparse-matrices.md),
  [least squares](../numerics/Least-squares.md) and [Gaussian conditioning](../numerics/Gaussian-conditioning.md)
- **Functions and signals:** [interpolation](../numerics/Interpolation.md), [integration](../numerics/Integration.md),
  [differential equations](../numerics/Differential-equations.md),
  [Fourier transforms and signal processing](../numerics/Signal-processing.md) and
  [optimization](../numerics/Optimization.md)
- **Statistics:** [resampling](../numerics/Statistical-resampling.md)

### `bayesian/`

| Library | Contents |
| --- | --- |
| [Statistics.Bayesian](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) | Bayesian models and inference, with a [table of guides](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#guides) |
| [Statistics.Bayesian.FSharp](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md) | F# computation expressions |
| [Statistics.Bayesian.Plot](../bayesian/src/Axiotypic.Statistics.Bayesian.Plot/README.md) | Figures of fits and predictions |

To replace NetMC, see [how to move from it](../bayesian/Move-from-NetMC.md).

### `causal/`

| Library | Contents |
| --- | --- |
| [Causal](../causal/src/Axiotypic.Causal/README.md) | Causal graphs and conditional independence |
| [Causal.Modeling](../causal/src/Axiotypic.Causal.Modeling/README.md) | Checks of a regression against a graph |
| [Causal.Regression](../causal/src/Axiotypic.Causal.Regression/README.md) | Frequentist estimates |
| [Causal.Bayesian](../causal/src/Axiotypic.Causal.Bayesian/README.md) | Bayesian estimates |
| [Causal.Plot](../causal/src/Axiotypic.Causal.Plot/README.md) | Graph diagrams and plots of estimates |

### `learning/`

| Library | Contents |
| --- | --- |
| [MachineLearning](../learning/src/Axiotypic.MachineLearning/README.md) | Regression, classification with two or more classes, k-means clusters, word counts and cross-validation |
| [MachineLearning.Modeling](../learning/src/Axiotypic.MachineLearning.Modeling/README.md) | Feature plans and saved ridge predictors for named columns |
| [MachineLearning.GaussianProcesses](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md) | Exact Gaussian process regression |
| [MachineLearning.Explainability](../learning/src/Axiotypic.MachineLearning.Explainability/README.md) | SHAP explanations, with [figures](../learning/src/Axiotypic.MachineLearning.Explainability.Plot/README.md) (figures: next release) |
| [MachineLearning.Bayesian](../learning/src/Axiotypic.MachineLearning.Bayesian/README.md) | SHAP explanations across posterior draws (next release) |
| [MachineLearning.Trees](../learning/src/Axiotypic.MachineLearning.Trees/README.md) | Regression trees and boosted trees (in development) |
| [MachineLearning.MLNet](../learning/src/Axiotypic.MachineLearning.MLNet/README.md) and [MachineLearning.Onnx](../learning/src/Axiotypic.MachineLearning.Onnx/README.md) | Trials of ML.NET pipelines and ONNX export (in development) |

### `measurements/`

The [family guide](../measurements/README.md) says which of these to use for each task.

| Library | Contents |
| --- | --- |
| [Measurements](../measurements/src/Axiotypic.Measurements/README.md) | Variable definitions, measurement scales, domains and catalogs |
| [Observations](../measurements/src/Axiotypic.Observations/README.md) | Observations, missing results and batches |
| [Measurements.Numerics](../measurements/src/Axiotypic.Measurements.Numerics/README.md) | Projections to series and data frames |

## Figures and reports

| Directory | Library | Contents |
| --- | --- | --- |
| `plot/` | [Plot](../plot/src/Axiotypic.Plot/README.md) | Statistical figures, with [functions for F#](../plot/src/Axiotypic.Plot.FSharp/README.md) |
| | [Plot.Raster](../plot/src/Axiotypic.Plot.Raster/README.md) | PNG and bitmap export |
| `drawing/` | [Drawing](../drawing/src/Axiotypic.Drawing/README.md) | 2D pictures and SVG |
| | [Drawing.Text](../drawing/src/Axiotypic.Drawing.Text/README.md) | Text outlines |
| | [Drawing.Raster](../drawing/src/Axiotypic.Drawing.Raster/README.md) | Pixels and PNG |
| `typography/` | [Typography](../typography/src/Axiotypic.Typography/README.md) | Font reading, text shaping and line layout |
| | [Typography.Fonts.DejaVuSans](../typography/src/Axiotypic.Typography.Fonts.DejaVuSans/README.md) | The DejaVu Sans font |
| | [Typography.Fonts.NotoSansMath](../typography/src/Axiotypic.Typography.Fonts.NotoSansMath/README.md) | The Noto Sans Math font |
| `content/` | [Content](../content/src/Axiotypic.Content/README.md) | Values that describe themselves, written as text, Markdown or HTML |

## Values and language

| Directory | Library | Contents |
| --- | --- | --- |
| `values/` | [Values](../values/src/Axiotypic.Values/README.md) | Value types and quantities, with [F# units of measure](../values/src/Axiotypic.Values.FSharp/README.md) |
| | [Values.Abstractions](../values/src/Axiotypic.Values.Abstractions/README.md) | Interfaces and attributes for value types |
| | [Values.Generators](../values/src/Axiotypic.Values.Generators/README.md) | Source generators for value types |
| | [Values.EntityFrameworkCore](../values/src/Axiotypic.Values.EntityFrameworkCore/README.md) | EF Core value converters |
| | [Values.OpenApi](../values/src/Axiotypic.Values.OpenApi/README.md) | OpenAPI schemas |
| `globalization/` | [Globalization](../globalization/src/Axiotypic.Globalization/README.md) | Language tags, ISO language, country and currency codes, and money |
| | [Globalization.EntityFrameworkCore](../globalization/src/Axiotypic.Globalization.EntityFrameworkCore/README.md) | EF Core value converters for the tags and codes |
| | [Globalization.OpenApi](../globalization/src/Axiotypic.Globalization.OpenApi/README.md) | OpenAPI schemas |
| `localization/` | [Localization.Generators](../localization/src/Axiotypic.Localization.Generators/README.md) | Typed methods for .restext files |
| | [Localization.Resources](../localization/src/Axiotypic.Localization.Resources/README.md) | Resource lookup by culture |
| `language/` | [Language.Annotations](../language/src/Axiotypic.Language.Annotations/README.md) | Linguistic annotations, Universal Dependencies, CoNLL-U and JSON |
| | [Language.Annotations.EntityFrameworkCore](../language/src/Axiotypic.Language.Annotations.EntityFrameworkCore/README.md) | EF Core value converters for the annotations |
| `collections/` | [Collections](../collections/src/Axiotypic.Collections/README.md) | Value-equality collections and pooled array builders |
| `core/` | [Core](../core/src/Axiotypic.Core/README.md) | Instants, three-valued logic, missing values, ranges, ASCII and binary values, and repeatable hashes |

## Applications and services

| Directory | Library | Contents |
| --- | --- | --- |
| `commandline/` | [CommandLine](../commandline/src/Axiotypic.CommandLine/README.md) | Errors, cancellation, exit codes and results for command-line tools |
| | [Processes](../commandline/src/Axiotypic.Processes/README.md) | Finding, running and stopping other programs |
| `outcomes/` | [Outcomes](../outcomes/src/Axiotypic.Outcomes/README.md) | Operation outcomes as C# unions |
| | [Notifications](../outcomes/src/Axiotypic.Notifications/README.md) | Notifications and diagnostic codes |
| | [Notifications.OpenApi](../outcomes/src/Axiotypic.Notifications.OpenApi/README.md) | OpenAPI schemas |
| `openapi/` | [OpenApi](../openapi/src/Axiotypic.OpenApi/README.md) | All three OpenAPI adapters for ASP.NET Core |
| | [OpenApi.Core](../openapi/src/Axiotypic.OpenApi.Core/README.md) | The shared schema transformer |
| `cosmos/` | [Cosmos.ChangeFeed](../cosmos/src/Axiotypic.Cosmos.ChangeFeed/README.md) | Azure Cosmos DB change feed processor with retries and quarantine |
| | [Cosmos.SessionTokens](../cosmos/src/Axiotypic.Cosmos.SessionTokens/README.md) | Session tokens carried between processes |
| `sql/` | [Sql.Deployment](../sql/src/Axiotypic.Sql.Deployment/README.md) | Reviewed SQL Server DACPAC deployment |
| | [Sql.Deployment.Tool](../sql/src/Axiotypic.Sql.Deployment.Tool/README.md) | A command-line tool for the same deployment |
| | [Sql.EntityFrameworkCore.Testing](../sql/src/Axiotypic.Sql.EntityFrameworkCore.Testing/README.md) | Tests that an EF Core model matches a SQL project |
