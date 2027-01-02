# Estimate causal differences with regression

`Axiotypic.Causal.Regression` fits a [checked outcome comparison][modeling].
Use logistic regression for a probability or [least squares for an exam score](#estimate-a-difference-in-exam-scores).

```shell
dotnet add package Axiotypic.Causal.Regression
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

How much would the chance of passing change if all 200 students received tutoring compared with none?
In this [synthetic example][reference],
prior attainment affects both tutoring and passing. The model lets the effect of tutoring vary with prior attainment.

| Prior attainment | Passed without tutoring | Passed with tutoring |
| --- | ---: | ---: |
| Lower | 4 of 20 | 32 of 80 |
| Higher | 56 of 80 | 16 of 20 |

Most tutored students have lower prior attainment. Most students without tutoring have higher prior attainment.
`FitLogistic` predicts each student's probability of passing twice, keeping prior attainment fixed. It averages the
paired differences across all 200 students. The treatment coefficient alone describes the log odds ratio
for students with lower prior attainment.

[Run the TutoringEffect sample][sample] in C# or F# to check the estimate and its interval.

## C#

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var builder = new DagBuilder();
var t = builder.Observed("tutoring");
var s = builder.Observed("prior");
var y = builder.Observed("passed");
var question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y);

var rows = new List<(int Prior, int Tutoring, int Passed)>();
foreach (var (prior, tutoring, passes, count) in new[] { (0, 0, 4, 20), (0, 1, 32, 80), (1, 0, 56, 80), (1, 1, 16, 20) })
{
    for (int i = 0; i < count; i++)
    {
        rows.Add((prior, tutoring, i < passes ? 1 : 0));
    }
}

DataFrame students = [
    Series.Create(rows.Select(row => row.Prior).ToArray(), name: "prior"),
    Series.Create(rows.Select(row => row.Tutoring).ToArray(), name: "tutoring"),
    Series.Create(rows.Select(row => row.Passed).ToArray(), name: "passed")
];
var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms);
var plan = question.AdjustFor(s).BindOutcome(recipe, students).RequirePlan();
var result = plan.Compare(treated: 1, control: 0).FitLogistic();
Console.WriteLine(result);
```

## F\#

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

let builder = DagBuilder()
let t = builder.Observed "tutoring"
let s = builder.Observed "prior"
let y = builder.Observed "passed"
let question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y)

let cell prior tutoring passes count = Array.init count (fun i -> prior, tutoring, if i < passes then 1 else 0)
let rows = Array.concat [ cell 0 0 4 20; cell 0 1 32 80; cell 1 0 56 80; cell 1 1 16 20 ]
let prior, tutoring, passed = Array.unzip3 rows
let students = DataFrame()
students.Add(Series.Create(prior, name = "prior"))
students.Add(Series.Create(tutoring, name = "tutoring"))
students.Add(Series.Create(passed, name = "passed"))
let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms)
let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
let result = comparison.FitLogistic()
printfn "%O" result
```

## Read the estimate

The control probability is 0.45 and the treated probability is 0.60. The difference is **15 percentage points**.
Each prior attainment group contributes 100 students, so the two changes, 0.20 and 0.10, get equal weight.

`StandardError` is 0.0735272. The difference row carries a 95% confidence interval of about [0.0059, 0.2941]
in `Lower` and `Upper`. The normal approximation assumes independent students and fixed target weights.
Its limits can extend beyond the range of possible differences.

For probability `p` and design row `x`, the derivative is `p(1 - p) x`. The [delta method][uncertainty] averages the
paired differences of these derivatives. For close treatment levels, the two slopes can round to the same value.
`FitLogistic` uses the paired probability change to retain their difference. Using the average derivative difference in
`Contrast.Linear` accounts for covariance between predictions. The probability difference is the center of the interval.

`FitLogistic` needs a Bernoulli response, with one yes-or-no outcome in each row. It returns a `LogisticFitResult`. To
sample the same comparison with a prior, use `SampleLogistic` in [`Axiotypic.Causal.Bayesian`][bayesian], which returns
a `LogisticSamplingResult`.

## Cancel a fit

Pass a `CancellationToken` to stop a fit that takes too long. These examples request cancellation after 30 seconds. The
call stops at its next check of the token, so it can return later than that.

```csharp
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var limited = plan.Compare(treated: 1, control: 0).FitLogistic(stop.Token);
```

```fsharp
open System
open System.Threading

let fitWithin (limit: TimeSpan) =
    use stop = new CancellationTokenSource(limit)
    comparison.FitLogistic(cancellationToken = stop.Token)

let limited = fitWithin (TimeSpan.FromSeconds 30.)
```

The solver checks the token while it fits the coefficients. `FitLogistic` then checks it every 256 rows while it predicts
both probabilities and averages their differences and derivatives. A factorization in the solver or the calculation of
the standard error can finish before the next check. If the call observes cancellation, it throws
`OperationCanceledException` with your token. You get no partial estimates, and you can fit the same comparison again.

## Inspect a failed fit

A passing graph check cannot guarantee a finite fit. For example, if every tutored student passes and every other
student fails, the fitter can report `Separated`. Printing the result gives the reason for the failure in place of
the table. Inspect `result.Fit.Value` for the fitted `BinomialFit` or the fitter's diagnostic. On failure, `Summary` is
empty and `StandardError` is null. The original check and adjustment formula remain available through
`result.Comparison.Plan.Report`.

## Estimate a difference in exam scores

What would the mean score be if all twelve students had tutoring, compared with none? In this [synthetic
example][scores], eight students have lower prior attainment and four have higher prior attainment. The model lets the
effect of tutoring differ between those groups. Use the same imports as in the probability example.

### Gaussian outcomes in C\#

```csharp
var builder = new DagBuilder();
var t = builder.Observed("tutoring");
var s = builder.Observed("prior");
var y = builder.Observed("score");
var question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y);
DataFrame students = [
    Series.Create([0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1], name: "prior"),
    Series.Create([0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 1, 1], name: "tutoring"),
    Series.Create([38d, 42, 46, 54, 48, 52, 49, 51, 67, 73, 64, 68], name: "score")
];
var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
var recipe = Formula.Gaussian("score").On(Formula.Intercept + terms);
var plan = question.AdjustFor(s).BindOutcome(recipe, students).RequirePlan();
var result = plan.Compare(treated: 1, control: 0).FitGaussian();
Console.WriteLine(result);
```

### Gaussian outcomes in F\#

```fsharp
let builder = DagBuilder()
let t = builder.Observed "tutoring"
let s = builder.Observed "prior"
let y = builder.Observed "score"
let question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y)
let students = DataFrame()
students.Add(Series.Create([| 0; 0; 0; 0; 0; 0; 0; 0; 1; 1; 1; 1 |], name = "prior"))
students.Add(Series.Create([| 0; 0; 1; 1; 1; 1; 1; 1; 0; 0; 1; 1 |], name = "tutoring"))
students.Add(Series.Create([| 38.; 42.; 46.; 54.; 48.; 52.; 49.; 51.; 67.; 73.; 64.; 68. |], name = "score"))
let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
let recipe = Formula.Gaussian("score").On(Formula.Intercept + terms)
let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
let result = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0).FitGaussian()
printfn "%O" result
```

### Read the score difference

`FitGaussian` fits least squares. In the lower group the fitted means are 40 without tutoring and 50 with tutoring.
In the higher group they are 70 and 66. Averaging over the same twelve students gives a control mean of 50 and
a treated mean of 55.33. The change is **5.33 points**, since `(8 × 10 + 4 × (−4)) / 12 = 16/3`.
The causal interpretation depends on the graph and adjustment assumptions.

The standard error is 1.9673 points. The 95% confidence interval runs from 0.7967 to 9.8700 points. It uses
one contrast of the paired designs and a Student t distribution with eight residual degrees of freedom.
The calculation assumes independent Gaussian errors of common variance and fixed target weights.

If there are no residual degrees of freedom, `result.Fit.GetFitOrThrow().HasResidualVariance` is false and the three
point estimates have no standard error or interval. A failed fit, such as a rank-deficient design, gives an
empty summary. Inspect `result.Fit.Value` for the diagnostic and `result.Comparison.Plan.Report` for the graph check.

## Upgrade from 0.28.0 or earlier

`FitGlm` fitted only a logistic regression. Version 0.28.0 added `FitLogistic` for the same calculation. `FitGlm` is now
gone, and the result and the class that holds the method have names that say what they are for. The estimates,
intervals, standard errors and diagnostics did not change.

| Old name | New name |
| --- | --- |
| `comparison.FitGlm()` | `comparison.FitLogistic()` |
| `GlmResult` | `LogisticFitResult` |
| `GlmEstimation` | `LogisticFitEstimation` |

Update every Axiotypic package to the same version, rename as above, then recompile every project that calls `FitGlm` or
`FitLogistic`. This includes a project that stores the result with `var` or `let`. A program compiled against 0.28.0 or
earlier fails when it reaches the call, because the method that it was compiled for is gone. If you also use
`Axiotypic.Causal.Bayesian`, make [its changes][bayesian-upgrade] at the same time.

If you already call `FitLogistic`, most code only needs the recompile:

| Use of `FitLogistic` in 0.28.0 | Change |
| --- | --- |
| `var fit = comparison.FitLogistic();` in C#, or `let fit = comparison.FitLogistic()` in F# | Recompile it. |
| `GlmEstimation.FitLogistic(comparison, token)` | `LogisticFitEstimation.FitLogistic(comparison, token)` |
| `Func<CancellationToken, GlmResult> fit = comparison.FitLogistic;` in C# | `Func<CancellationToken, LogisticFitResult> fit = comparison.FitLogistic;` |
| `let fit: unit -> GlmResult = comparison.FitLogistic` in F# | `let fit: unit -> LogisticFitResult = comparison.FitLogistic` |

To replace `FitGlm`, use the next table. `FitLogistic` has an optional cancellation token. C# does not leave it out when
you pass the method itself, so use a lambda there. F# leaves it out, so there you only change the names.

| Use of `FitGlm` | Old code | New code |
| --- | --- | --- |
| C#, inferred type | `var fit = comparison.FitGlm();` | `var fit = comparison.FitLogistic();` |
| C#, explicit type | `GlmResult fit = comparison.FitGlm();` | `LogisticFitResult fit = comparison.FitLogistic();` |
| C#, static call | `GlmEstimation.FitGlm(comparison)` | `LogisticFitEstimation.FitLogistic(comparison)` |
| C#, method as a delegate | `Func<GlmResult> fit = comparison.FitGlm;` | `Func<LogisticFitResult> fit = () => comparison.FitLogistic();` |
| C#, method as an argument | `comparisons.Select(GlmEstimation.FitGlm)` | `comparisons.Select(c => c.FitLogistic())` |
| F#, inferred type | `let fit = comparison.FitGlm()` | `let fit = comparison.FitLogistic()` |
| F#, explicit type | `let fit: GlmResult = comparison.FitGlm()` | `let fit: LogisticFitResult = comparison.FitLogistic()` |
| F#, static call | `GlmEstimation.FitGlm comparison` | `LogisticFitEstimation.FitLogistic comparison` |
| F#, method as a function | `List.map GlmEstimation.FitGlm comparisons` | `List.map LogisticFitEstimation.FitLogistic comparisons` |

[bayesian]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Bayesian/README.md
[bayesian-upgrade]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Bayesian/README.md#upgrade-from-0280-or-earlier
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md
[reference]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/TutoringEffect/README.md
[scores]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md#gaussian-scores
[uncertainty]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/causal-modeling.md#uncertainty-in-the-two-fits
