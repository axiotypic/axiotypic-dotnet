# axiotypic-dotnet

Open-source .NET libraries for C# and F#. Most are for statistics and numerical work. Others cover measurements,
validated value types, language and country codes, and command-line tools.

The [list of libraries](docs/libraries.md) links to the guide for each one. The
[documentation site](https://axiotypic.github.io/axiotypic-dotnet/) is a prototype. It explains some of the methods and
has an API reference for some of the libraries.

The libraries have not reached version 1.0.0, so a new release can change an API. The
[release notes](https://github.com/axiotypic/axiotypic-dotnet/releases) describe each breaking change.

## Example: does tutoring raise test scores?

A school has records of who had tutoring and how they scored. Can the records answer the question? If not, how many
students does a trial need, and what do its results say? The three parts below make one C# program.

### 1. Draw the assumptions

More motivated students may choose tutoring and also score higher. The school never measured motivation. A causal graph
states these assumptions, with an arrow from each cause to its effect:

```mermaid
flowchart LR
    v0["motivation (not measured)"]:::latent
    v1["tutoring"]
    v2["score"]
    v0 --> v2
    v0 --> v1
    v1 --> v2
    classDef latent stroke-dasharray: 5 5
```

```csharp
using Axiotypic.Causal;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

var graph = new DagBuilder();
var motivation = graph.Latent("motivation");
var tutoring = graph.Observed("tutoring");
var score = graph.Observed("score");

// In a trial, chance decides who gets tutoring, so motivation does not affect it. In the records, it may.
var trial = graph.Arrow(motivation, score).Arrow(tutoring, score).Build();
var records = graph.Arrow(motivation, tutoring).Build();

Console.WriteLine(records.TotalEffect(tutoring, score).HasAdjustmentSet()); // False
Console.WriteLine(trial.TotalEffect(tutoring, score).HasAdjustmentSet());   // True
```

If the graph is right, adjusting for the variables in the records cannot separate the effect of tutoring from that of
motivation. A trial can.

### 2. Choose the size of the trial

Scores have a standard deviation of about 10 points. **Power** is the chance that the trial finds a gain of a given
size. **Assurance** allows for doubt about that size. It is the chance that there is a gain and the trial finds it.

```csharp
var test = PlannedTTest.TwoSample(standardDeviation: 10, AlternativeHypothesis.Greater, level: 0.025);
Console.WriteLine(test.FindSize(target: 0.8, effect: 5).Size); // 64 in each group, if the gain is exactly 5 points.

// We expect a gain of about 5 points, but it could well be 2 or 8.
var belief = new NormalDistribution(mean: 5, standardDeviation: 3);
Console.WriteLine($"{test.GetProbabilityOfSuccess(64, belief):F2}"); // 0.67, the assurance with 64 in each group.
Console.WriteLine(test.FindSize(target: 0.8, belief).Size);          // 148 in each group, for an assurance of 80%.
```

Both targets of 80% are for a one-sided t-test. To plan for a decision from a Bayesian model, like the one below,
[simulate the study](bayesian/samples/StudyPlanning/README.md).

### 3. Estimate the gain

No trial has taken place, so the program makes up scores in which tutoring adds 4 points. A Bayesian model combines them
with a **prior**, which says what is plausible before the data. Here a loss is as likely as a gain.

```csharp
var random = new Philox(seed: 1);
double[] usual = new NormalDistribution(mean: 50, standardDeviation: 10).Sample(148, random);
double[] tutored = new NormalDistribution(mean: 54, standardDeviation: 10).Sample(148, random);

var model = new Model();
var average = model.Parameter("average", new Normal(50, 20));
var gain = model.Parameter("gain", new Normal(0, 5));
var noise = model.Parameter("noise", new HalfNormal(20));
model.Observe("usual", new Normal(average, noise), usual);
model.Observe("tutored", new Normal(average + gain, noise), tutored);

var fit = model.Sample(new NutsOptions(1)); // 1 is the seed of the random numbers.
Console.WriteLine(fit.CheckSampling().Passed); // True. Check this before you read the estimates.

var points = fit["gain"];
Console.WriteLine($"{points.Quantile(0.025):F1} to {points.Quantile(0.975):F1}"); // 1.5 to 5.9
```

In one run, the estimated 95% credible interval for the gain was 1.5 to 5.9 points. Given the model and these scores, the
gain has a 95% chance of being in the interval. The last digits can vary by processor.

The [TutoringTrial sample](causal/samples/TutoringTrial/README.md) has this program in C# and F#.

### Go further

- [Check a causal graph](causal/src/Axiotypic.Causal/README.md), or
  [estimate an effect from records](causal/samples/BayesianTutoring/README.md) when the common cause was measured.
- [Plan a study](numerics/src/Axiotypic.Statistics/README.md#power-and-sample-size) with t-tests, two proportions or
  simulation.
- [Build and check a Bayesian model](bayesian/src/Axiotypic.Statistics.Bayesian/README.md).
- [Draw figures](plot/src/Axiotypic.Plot/README.md) of data, [causal graphs](causal/src/Axiotypic.Causal.Plot/README.md)
  and [Bayesian fits](bayesian/src/Axiotypic.Statistics.Bayesian.Plot/README.md).

These guides have examples in F# too.

## Install a package

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), and a project that targets `net11.0` or
later. The packages are on a public feed on feedz.io, not on nuget.org. The feed needs no sign-in.

In your project's directory, create a `nuget.config`, add the feed to it and add the packages. These two run the example:

```shell
dotnet new nugetconfig
dotnet nuget add source https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json --name axiotypic --configfile nuget.config
dotnet add package Axiotypic.Causal
dotnet add package Axiotypic.Statistics.Bayesian
```

If you already have a `nuget.config`, skip the first command and give the path of your file in the second.

- **Use one version.** Give every Axiotypic package the same version. Only the latest release is supported.
- **Limit the feed.** [These settings](docs/versioning.md#use-the-feed) let only Axiotypic packages come from it.
- **Upgrade from version 0.24.0 or earlier.** Some packages have [new names](docs/versioning.md#packages-with-new-names).

## Use a package in a browser app

If an app targets .NET 11 and runs in the browser, such as a Blazor WebAssembly app, add this property to the app's
project file:

```xml
<PropertyGroup>
  <UseMonoRuntime>false</UseMonoRuntime>
</PropertyGroup>
```

**Without it, an app that uses `Axiotypic.Numerics` does not build, and gives the error `AXNU0001`.** In versions up to
0.22.0 it builds, but can return wrong values. [Browser apps](docs/browser-apps.md) gives the reason and lists the
packages that we test there.

## Find a library

| Subject | Start with |
| --- | --- |
| Data and statistics | [Data frames](numerics/src/Axiotypic.DataFrames/README.md), [statistics](numerics/src/Axiotypic.Statistics/README.md), [regression](numerics/src/Axiotypic.Statistics.Regression/README.md), [Bayesian models](bayesian/src/Axiotypic.Statistics.Bayesian/README.md), [causal graphs](causal/src/Axiotypic.Causal/README.md), [machine learning](learning/src/Axiotypic.MachineLearning/README.md), [measurements](measurements/README.md) and [numerical methods](numerics/src/Axiotypic.Numerics/README.md) |
| Figures and reports | [Plots](plot/src/Axiotypic.Plot/README.md), [drawing](drawing/src/Axiotypic.Drawing/README.md), [fonts and text layout](typography/src/Axiotypic.Typography/README.md) and [text, Markdown and HTML output](content/src/Axiotypic.Content/README.md) |
| Values and language | [Value types and quantities](values/src/Axiotypic.Values/README.md), [language, country and currency codes](globalization/src/Axiotypic.Globalization/README.md), [localized text](localization/src/Axiotypic.Localization.Generators/README.md), [linguistic annotations](language/src/Axiotypic.Language.Annotations/README.md), [collections](collections/src/Axiotypic.Collections/README.md) and [core types](core/src/Axiotypic.Core/README.md) |
| Applications and services | [Command-line tools](commandline/src/Axiotypic.CommandLine/README.md), [operation outcomes](outcomes/src/Axiotypic.Outcomes/README.md), [OpenAPI schemas](openapi/src/Axiotypic.OpenApi/README.md), [Azure Cosmos DB](cosmos/src/Axiotypic.Cosmos.ChangeFeed/README.md) and [SQL Server deployment](sql/src/Axiotypic.Sql.Deployment/README.md) |

The [full list](docs/libraries.md) has every package and the libraries in development.

## Get help

To report a bug or ask a question, [open an issue](https://github.com/axiotypic/axiotypic-dotnet/issues/new/choose). To
report a security problem, follow the [security policy](SECURITY.md) and do not open an issue.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

To make a change, follow the [contributor guide](CONTRIBUTING.md). The [documentation index](docs/README.md) lists the
plans and the guides for people who work on the libraries.

## License

This repository is licensed under the [MIT License](LICENSE).
