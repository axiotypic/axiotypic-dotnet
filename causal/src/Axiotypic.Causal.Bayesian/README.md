# Estimate a probability difference with Bayesian logistic regression

What would happen to the chance of passing if every student received tutoring compared with none?
In this [synthetic study][reference] of 200 students,
prior attainment affects both tutoring and passing. The formula lets the effect of tutoring vary by prior attainment.

`Axiotypic.Causal.Bayesian` fits the Bernoulli observation from a [checked comparison][modeling].

```shell
dotnet add package Axiotypic.Causal.Bayesian
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

Sampling is slow in the browser. A test program that fits this study took about four minutes in Node.js, against two
seconds as an ordinary program on the same computer. CI does not test this package in the browser.

[Run the BayesianTutoring sample][sample] in C# or F# to see the estimates and sampling diagnostics.

## C#

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;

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
var comparison = plan.Compare(treated: 1, control: 0);
var result = comparison.SampleLogistic(prior: new Normal(0, 2), options: new NutsOptions(8128));
Console.WriteLine(result);
var posterior = result.Posterior;
Console.WriteLine($"Divergences  {posterior.Divergences}  Depth limit hits  {posterior.MaximumDepthHits}");
Console.WriteLine(posterior.CheckSampling());
```

## F\#

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames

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
let normal = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let result = comparison.SampleLogistic(prior = normal, options = NutsOptions(8128UL))
printfn "%O" result
let posterior = result.Posterior
printfn "Divergences  %d  Depth limit hits  %d" posterior.Divergences posterior.MaximumDepthHits
printfn "%O" (posterior.CheckSampling())
```

## Read the draws

Each coefficient, including the intercept, has an independent normal prior with mean 0 and standard deviation 2.
The example uses four chains with 500 warmup iterations and 1,000 retained draws each. For each joint draw of
`beta`, the model predicts twice for every student, keeping prior attainment fixed. It records three quantities.

| Posterior variable | Value in one draw |
| --- | --- |
| `control` | Average probability of passing without tutoring |
| `treated` | Average probability of passing with tutoring |
| `difference` | Average of the paired changes, treated minus control |

`Summary` gives the posterior means in that order. The difference row also carries the central 95% credible interval.
Its level is fixed, and its limits [interpolate between sorted draws][intervals] (`Linear`). The posterior mean
difference is about 0.128, or 12.8 percentage points. Using the mean coefficients in a single prediction would change
the estimate because the inverse link is nonlinear. Use `difference` for the change. The model computes it from the
treatment and interaction terms before averaging over students, so a small change can survive even when the two
probabilities round to the same value.

For another level or kind of interval, summarize the draws of `difference`. That summary also records how its limits
were chosen. At 95% they are those of the difference row, up to rounding.

```csharp
var row = posterior["difference"].Summary(level: 0.9);
Console.WriteLine($"{row.IntervalKind} {row.IntervalLevel:P0} interval {row.Lower:F3} to {row.Upper:F3}");
```

```fsharp
let row = posterior["difference"].Summary(level = 0.9)
printfn "%O %O interval %.3f to %.3f" row.IntervalKind row.IntervalLevel row.Lower row.Upper
```

Use `Posterior.GetDraw(chain, draw)` to inspect coefficients and predictions together. Check `SamplerDiagnostics`
for divergences and trajectories reaching the depth limit. Check the rank-normalized R-hat and effective sample
size of `Posterior["difference"].Summary()` before interpreting the result. The seed fixes the streams, though
rounding can change draws across processors.

## Tell the checks apart

Three questions have separate answers. A yes to one says nothing about the next.

| Question | Where to look | If the answer is no |
| --- | --- | --- |
| Did the observation pass its checks? | `OutcomeBinding.TryGetPlan` | There is no plan, so there is nothing to sample. `Report` and `DataReport` say why. |
| Are there posterior draws? | `SampleLogistic` returned | It threw an exception instead. `Posterior` is never null. |
| Did the sampling check pass? | `Posterior.CheckSampling().Passed` | The draws and `Summary` are still there. Read `Findings` and `Unavailable` in the check before you use them. |

`SampleLogistic` throws `OperationCanceledException` if you cancel it, `ArgumentException` if the outcome, prior or settings
are invalid, and `InvalidOperationException` if the model cannot compile or sampling cannot start.

This function handles an observation that did not pass its checks, draws that did not pass the sampling check and draws
that did. To run it, keep the first example up to and including the line that declares `recipe`, and replace the rest
with this code. The rest calls `RequirePlan()`, which throws if the observation did not pass.

```csharp
Console.WriteLine(Describe(question.AdjustFor(s).BindOutcome(recipe, students), new NutsOptions(8128)));

static string Describe(OutcomeBinding binding, NutsOptions options)
{
    if (!binding.TryGetPlan(out var plan))
    {
        return $"Not sampled.\n{binding.Report}\n{binding.DataReport}";
    }

    var result = plan.Compare(treated: 1, control: 0).SampleLogistic(new Normal(0, 2), options);
    var check = result.Posterior.CheckSampling();
    return check.Passed ? $"{result}" : $"Read the sampling check first.\n{check}\n{result}";
}
```

```fsharp
let normal = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)

let describe (binding: OutcomeBinding) options =
    match binding.TryGetPlan() with
    | true, NonNull plan ->
        let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
        let result = comparison.SampleLogistic(normal, options)
        let check = result.Posterior.CheckSampling()
        if check.Passed then $"{result}" else $"Read the sampling check first.\n{check}\n{result}"
    | _ -> $"Not sampled.\n{binding.Report}\n{binding.DataReport}"

printfn "%s" (describe (question.AdjustFor([| s |]).BindOutcome(recipe, students)) (NutsOptions(8128UL)))
```

## Cancel a comparison

Pass a `CancellationToken` to `SampleLogistic` to stop sampling or the calculation of the estimates. After sampling,
the call checks the token before and during the summary of the paired difference, before each probability mean
and before returning the result. A sort or a mean already in progress can finish. If the call observes cancellation,
it throws `OperationCanceledException` with your token. You get no partial estimates or posterior draws.

## Add a predictor

The fit uses only the predictors in the formula that was checked. To add one, put it in the formula, then bind, check
and compare again. The binding accepts [only discrete inputs][inputs] beside the treatment. Each combination of their
values needs students with tutoring and students without.

Suppose that the year of study, coded 0 or 1, also affects tutoring and passing. Add these lines to the first example.
A graph never changes once it is built, so they build a second graph and ask a new question. The `year` values are
made up.

```csharp
var year = builder.Observed("year");
var widerQuestion = builder.Arrow(year, t).Arrow(year, y).Build().TotalEffect(t, y);
students.Add(Series.Create(rows.Select((_, i) => i % 2).ToArray(), name: "year"));
var wider = Formula.Bernoulli("passed").On(Formula.Intercept + terms + Formula.Continuous<int>("year"));
var adjusted = widerQuestion.AdjustFor(s, year).BindOutcome(wider, students).RequirePlan().Compare(treated: 1, control: 0);
var adjustedResult = adjusted.SampleLogistic(new Normal(0, 2), new NutsOptions(8128));
```

```fsharp
let year = builder.Observed "year"
let widerQuestion = builder.Arrow(year, t).Arrow(year, y).Build().TotalEffect(t, y)
students.Add(Series.Create(rows |> Array.mapi (fun i _ -> i % 2), name = "year"))
let wider = Formula.Bernoulli("passed").On(Formula.Intercept + terms + Formula.Continuous<int>("year"))
let adjusted =
    widerQuestion.AdjustFor([| s; year |]).BindOutcome(wider, students).RequirePlan()
        .Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
let adjustedResult = adjusted.SampleLogistic(normal, NutsOptions(8128UL))
```

A model of your own can use a predictor whose sources the check cannot read. Record it with
`comparison.Plan.Report.WithUnverifiedInput("extra")`. This returns a new report with the result `Unverified` and the
code `UnverifiedInput`. It samples nothing and takes no token. The comparison keeps its original check, and
`SampleLogistic` still fits the checked formula without the predictor.

## Upgrade from 0.27.0 or earlier

`SampleLogistic` no longer has an `additionalPredictor` parameter. Any non-null value for it used to stop sampling and
return an unverified report, even with a canceled token. Without one, or with `null`, the call sampled. Recompile every
project that calls `SampleLogistic`. A program compiled against 0.27.0 throws `MissingMethodException`, even if it never
passed a predictor.

| Old code | Change |
| --- | --- |
| `SampleLogistic(prior, options)`, with or without `cancellationToken: token` | Recompile it. |
| `SampleLogistic(prior, options, null)` or `SampleLogistic(prior, options, null, token)` | Remove `null`. The call samples as before. |
| `SampleLogistic(prior, options, additionalPredictor: x)`, to use `x` in the fit | It never did. [Add the predictor](#add-a-predictor) to the formula. |
| `SampleLogistic(prior, options, additionalPredictor: x).Report`, to get an unverified report | Call `comparison.Plan.Report.WithUnverifiedInput("x")`. If `x` can be null, do this only when it is not. When it is null, call `SampleLogistic(prior, options)`. |
| A branch for a null `Posterior` or an empty `Summary` | Remove it. A call that returns always has both. With nullness checks on, F# warns about the null case (FS3261). |

If the token is already canceled, `SampleLogistic` makes only two checks first. It throws `ArgumentNullException` if the
comparison, prior or options are null, and `ArgumentException` if the outcome is not Bernoulli. Otherwise it throws
`OperationCanceledException`, even if the settings are invalid or the prior does not fit the design.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[inputs]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md#compare-two-treatment-levels
[intervals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#compare-intervals-from-different-operations
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md
[reference]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/test/Axiotypic.Causal.Bayesian.Tests/ReferenceValues/README.md
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/BayesianTutoring/README.md
