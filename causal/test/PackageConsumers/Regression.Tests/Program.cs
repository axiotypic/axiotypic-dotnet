// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

const double Normal975 = 1.959963984540054;

// The four groups have proportions 4/20, 32/80, 56/80 and 16/20. The fractions follow from those counts, and R agrees.
var comparison = TutoringStudy.Compare();
var tutoring = comparison.FitLogistic();
var error = Math.Sqrt(173.0 / 32000);
tutoring.Fit.GetFitOrThrow();
Labels(tutoring.Summary, "All 200 training rows, equally weighted");
Near(9.0 / 20, tutoring.Summary[0].Value, 1e-12);
Near(3.0 / 5, tutoring.Summary[1].Value, 1e-12);
Near(3.0 / 20, tutoring.Summary[2].Value, 1e-12);
Near(error, tutoring.StandardError, 1e-12);
Check(tutoring.Summary[2].Interval == EffectInterval.Confidence, "The difference has a confidence interval.");
Check(tutoring.Summary[2].Uncertainty is { Level: 0.95 }, "The row must carry the level of its interval.");
Near(0.15 - Normal975 * error, tutoring.Summary[2].Lower, 1e-12);
Near(0.15 + Normal975 * error, tutoring.Summary[2].Upper, 1e-12);

// The original entry point gives the same estimate, and a canceled token stops the new one.
Check(comparison.FitGlm().StandardError == tutoring.StandardError, "Both entry points fit the same model.");
var canceled = new CancellationToken(canceled: true);
try
{
    comparison.FitLogistic(canceled);
    throw new InvalidOperationException("The fit must stop.");
}
catch (OperationCanceledException stopped)
{
    Check(stopped.CancellationToken == canceled, "The exception holds the caller's token.");
    Console.WriteLine("Stopped a canceled fit");
}

// Twelve scores. The means of the four groups are 40, 50, 70 and 66, and lm in R gives the same interval.
var builder = new DagBuilder();
var t = builder.AddObservedVariable("tutoring");
var s = builder.AddObservedVariable("prior");
var y = builder.AddObservedVariable("score");
builder.AddArrow(s, t);
builder.AddArrow(s, y);
builder.AddArrow(t, y);
var question = builder.Build().TotalEffect(t, y);
DataFrame students = [
    Series.Create([0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1], name: "prior"),
    Series.Create([0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 1, 1], name: "tutoring"),
    Series.Create([38.0, 42, 46, 54, 48, 52, 49, 51, 67, 73, 64, 68], name: "score")
];
var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
var recipe = Formula.Gaussian("score").On(Formula.Intercept + terms);
var scores = question.AdjustFor(s).BindOutcome(recipe, students).RequirePlan().Compare(treated: 1, control: 0).FitGaussian();
var fit = scores.Fit.GetFitOrThrow();
Labels(scores.Summary, "All 12 training rows, equally weighted");
Check(fit.DegreesOfFreedom == 8, "Twelve rows less four coefficients.");
Near(76, fit.ResidualSumOfSquares, 1e-10);
Near(50, scores.Summary[0].Value, 1e-10);
Near(166.0 / 3, scores.Summary[1].Value, 1e-10);
Near(16.0 / 3, scores.Summary[2].Value, 1e-10);
Near(Math.Sqrt(209.0 / 54), scores.StandardError, 1e-10);
Near(0.7966721569958164, scores.Summary[2].Lower, 1e-10);
Near(9.86999450967081, scores.Summary[2].Upper, 1e-10);

// Everyone here has high prior attainment, so that column equals the intercept. The fit reports it.
DataFrame constant = [
    Series.Create([1, 1, 1, 1], name: "prior"),
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([-2.0, -3, 7, 8], name: "score")
];
var additive = Formula.Gaussian("score").On(
    Formula.Intercept + Formula.Continuous<int>("tutoring") + Formula.Continuous<int>("prior"));
var deficient = question.AdjustFor(s).BindOutcome(additive, constant).RequirePlan().Compare(1, 0).FitGaussian();
Check(deficient.Fit.Value is RankDeficient, "The two columns must not both have a coefficient.");
Check(deficient.Summary.Count == 0 && deficient.StandardError is null, "A failed fit has no estimates.");
Console.WriteLine("Refused a rank deficient fit");

static void Labels(IReadOnlyList<EffectRow> rows, string target)
{
    Check(rows.Count == 3, "Two predictions and their difference.");
    foreach (var row in rows)
    {
        Check(row.Treated == "tutoring = 1" && row.Control == "tutoring = 0" && row.Target == target, row.Target);
    }

    Console.WriteLine(target);
}

static void Near(double expected, double? actual, double tolerance)
{
    // A missing value and NaN both fail this comparison.
    Check(Math.Abs(actual.GetValueOrDefault(double.NaN) - expected) <= tolerance, $"Expected {expected:R}, got {actual:R}.");
    Console.WriteLine(actual!.Value.ToString("F6", CultureInfo.InvariantCulture));
}

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
