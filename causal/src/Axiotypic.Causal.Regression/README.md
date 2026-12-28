# Estimate a probability difference with logistic regression

`Axiotypic.Causal.Regression` fits a [checked outcome comparison](../Axiotypic.Causal.Modeling/README.md).
It is in development and has no package yet.

How much would the chance of passing change if all 200 students received tutoring compared with none?
In this [synthetic example](../../test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md),
prior attainment affects both tutoring and passing. The model lets the effect of tutoring vary with prior attainment.

| Prior attainment | Passed without tutoring | Passed with tutoring |
| --- | ---: | ---: |
| Lower | 4 of 20 | 32 of 80 |
| Higher | 56 of 80 | 16 of 20 |

Most tutored students have lower prior attainment. Most students without tutoring have higher prior attainment.
`FitGlm` predicts each student's probability of passing twice, keeping prior attainment fixed. It averages the
paired differences across all 200 students. The treatment coefficient alone describes a conditional log odds ratio.

[Run the TutoringEffect sample](../../samples/TutoringEffect/README.md) in C# or F# to check the estimate and its interval.

## C#

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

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
var result = plan.Compare(treated: 1, control: 0).FitGlm();

foreach (var row in result.Summary)
{
    Console.WriteLine($"{row.Measure}  {row.Value:F2}");
}
if (result.StandardError is double error)
{
    Console.WriteLine($"Standard error  {error:F7}");
}
else
{
    Console.WriteLine(result.Fit.Value);
}
```

## F\#

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Modeling
open Axiotypic.Numerics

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
let result = comparison.FitGlm()

for row in result.Summary do
    printfn "%O  %.2f" row.Measure row.Value

if result.StandardError.HasValue then
    printfn "Standard error  %.7f" result.StandardError.Value
else
    printfn "%O" result.Fit.Value
```

## Read the estimate

The control probability is 0.45 and the treated probability is 0.60. The difference is **15 percentage points**.
Each prior attainment group contributes 100 students, so the two changes, 0.20 and 0.10, get equal weight.

`StandardError` is 0.0735272. The difference row carries a 95% confidence interval of about [0.0059, 0.2941]
in `Lower` and `Upper`. The normal approximation assumes independent students and fixed target weights.
Its limits can extend beyond the range of possible differences.

For probability `p` and design row `x`, the derivative is `p(1 - p) x`. The
[delta method](../../../docs/causal-modeling.md#uncertainty-in-the-two-fits) averages the paired differences of these
derivatives. Using that average in `Contrast.Linear` accounts for covariance between predictions. The contrast gives
the standard error. The probability difference gives the center of the interval.

## Inspect a failed fit

A passing graph check cannot guarantee a finite fit. For example, if every tutored student passes and every other
student fails, the fitter can report `Separated`. Inspect `result.Fit.Value` for the fitted `BinomialFit` or the
fitter's diagnostic. On failure, `Summary` is empty and `StandardError` is null. The original check and adjustment
formula remain available through `result.Comparison.Plan.Report`.
