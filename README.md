# axiotypic-dotnet

Open-source .NET libraries for C# and F#. Each link opens a list of libraries, with a guide for each one:

- **[Data and statistics](docs/libraries.md#data-and-statistics):** data frames, statistics, regression, Bayesian models,
  causal graphs, machine learning, measurements and numerical methods
- **[Figures and reports](docs/libraries.md#figures-and-reports):** plots, drawing, fonts, and text, Markdown and HTML
  output
- **[Values and language](docs/libraries.md#values-and-language):** value types and quantities, language, country and
  currency codes, localized text, linguistic annotations and collections
- **[Applications and services](docs/libraries.md#applications-and-services):** command-line tools, operation outcomes,
  OpenAPI schemas, Azure Cosmos DB and SQL Server deployment

Until version 1.0.0, a new release can change an API. The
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
var motivation = graph.AddLatentVariable("motivation");
var tutoring = graph.AddObservedVariable("tutoring");
var score = graph.AddObservedVariable("score");

// In a trial, chance decides who gets tutoring, so motivation does not affect it. In the records, it may.
graph.AddArrow(motivation, score);
graph.AddArrow(tutoring, score);
var trial = graph.Build();
graph.AddArrow(motivation, tutoring);
var records = graph.Build();

Console.WriteLine(records.TotalEffect(tutoring, score).HasAdjustmentSet()); // False
Console.WriteLine(trial.TotalEffect(tutoring, score).HasAdjustmentSet());   // True
```

If the graph is right, adjusting for the variables in the records cannot separate the effect of tutoring from that of
motivation. A trial can.

### 2. Choose the size of the trial

**Power** is the chance that the trial finds a gain of a given size. **Assurance** allows for doubt about that size. It
is the chance that there is a gain and the trial finds it.

```csharp
var test = PlannedTTest.TwoSample(standardDeviation: 10, AlternativeHypothesis.Greater, level: 0.025);
Console.WriteLine(test.FindSize(target: 0.8, effect: 5).Size); // 64 in each group, if the gain is exactly 5 points.

// We expect a gain of about 5 points, but it could well be 2 or 8.
var belief = new NormalDistribution(mean: 5, standardDeviation: 3);
Console.WriteLine($"{test.GetProbabilityOfSuccess(64, belief):F2}"); // 0.67, the assurance with 64 in each group.
Console.WriteLine(test.FindSize(target: 0.8, belief).Size);          // 148 in each group, for an assurance of 80%.
```

These sizes are for a one-sided t-test. For a decision from a Bayesian model,
[simulate the study](bayesian/samples/StudyPlanning/README.md).

### 3. Estimate the gain

No trial has taken place, so the program makes up scores in which tutoring adds 4 points. A Bayesian model combines them
with a **prior**, which says what is plausible before the data.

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

Given the model and these scores, the gain has a 95% chance of being between about 1.5 and 5.9 points.

The [TutoringTrial sample](causal/samples/TutoringTrial/README.md) has this program in C# and F#. To go further, read how
to [check a causal graph](causal/src/Axiotypic.Causal/README.md),
[plan a study](numerics/src/Axiotypic.Statistics/README.md#power-and-sample-size),
[build a Bayesian model](bayesian/src/Axiotypic.Statistics.Bayesian/README.md) or
[draw figures](plot/src/Axiotypic.Plot/README.md).

## Install a package

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), and a project that targets `net11.0` or
later. The packages are on a public feed, not on nuget.org. In your project's directory, add the feed and the packages.
These two run the example:

```shell
dotnet new nugetconfig
dotnet nuget add source https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json --name axiotypic --configfile nuget.config
dotnet add package Axiotypic.Causal
dotnet add package Axiotypic.Statistics.Bayesian
```

If you already have a `nuget.config`, skip the first command and give the path of your file in the second.

Give every Axiotypic package the same version. The versioning guide shows how to
[limit the feed to these packages](docs/versioning.md#use-the-feed), and lists the
[names that changed](docs/versioning.md#packages-with-new-names) after version 0.24.0.

## Use a package in a browser app

If an app targets .NET 11 and runs in the browser, add `<UseMonoRuntime>false</UseMonoRuntime>` to a `PropertyGroup` in
its project file. Without it, the build can stop with the error `AXNU0001`. [Browser apps](docs/browser-apps.md) gives
the reason and lists the packages that we test there.

## Get help

To report a bug or ask a question, [open an issue](https://github.com/axiotypic/axiotypic-dotnet/issues/new/choose). To
report a security problem, follow the [security policy](SECURITY.md) and do not open an issue.

## Build and test

The [contributor guide](CONTRIBUTING.md#build-and-test) has the commands, and the steps to make a change. The
[documentation index](docs/README.md) lists the plans and other guides.

## License

This repository is licensed under the [MIT License](LICENSE).
