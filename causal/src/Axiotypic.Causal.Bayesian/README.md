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
if (result.Posterior is { } posterior)
{
    Console.WriteLine($"Divergences  {posterior.Divergences}  Depth limit hits  {posterior.MaximumDepthHits}");
    Console.WriteLine(posterior.CheckSampling());
}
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
match result.Posterior with
| null -> ()
| posterior ->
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
if (result.Posterior is { } draws)
{
    var row = draws["difference"].Summary(level: 0.9);
    Console.WriteLine($"{row.IntervalKind} {row.IntervalLevel:P0} interval {row.Lower:F3} to {row.Upper:F3}");
}
```

```fsharp
match result.Posterior with
| null -> ()
| draws ->
    let row = draws["difference"].Summary(level = 0.9)
    printfn "%O %O interval %.3f to %.3f" row.IntervalKind row.IntervalLevel row.Lower row.Upper
```

Use `Posterior.GetDraw(chain, draw)` to inspect coefficients and predictions together. Check `SamplerDiagnostics`
for divergences and trajectories reaching the depth limit. Check the rank-normalized R-hat and effective sample
size of `Posterior["difference"].Summary()` before interpreting the result. The seed fixes the streams, though
rounding can change draws across processors.

## Cancel a comparison

Pass a `CancellationToken` to `SampleLogistic` to stop sampling or the calculation of the estimates. After sampling,
the call checks the token before and during the summary of the paired difference, before each probability mean
and before returning the result. A sort or a mean already in progress can finish. If the call observes cancellation,
it throws `OperationCanceledException` with your token. You get no partial estimates or posterior draws.

## Check the observation

The observation uses the plan's exact specification. Supplying an `additionalPredictor` puts its sources outside
that check. `Report.Result` is `Unverified` with diagnostic code `UnverifiedInput`, an empty summary and no posterior or
sampler diagnostics. The original graph check remains available through `Comparison.Plan.Report`. Include the
predictor's sources in the formula and bind it again to check them.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[intervals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#compare-intervals-from-different-operations
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md
[reference]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/test/Axiotypic.Causal.Bayesian.Tests/ReferenceValues/README.md
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/BayesianTutoring/README.md
