// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

public sealed class TutoringTests
{
    // The C2 reference sets both absolute tolerances before the fit. Only marginaleffects differentiates numerically.
    private const double Tolerance = 1e-12;
    private const double NumericalDerivativeTolerance = 1e-9;

    [Fact]
    public void TheProbabilityDifferenceAndItsErrorAgreeWithTheExactFractionsAndRReferences()
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "tutoring.json")));
        var example = file.RootElement.GetProperty("cases")[0];
        var plan = Bind(example.GetProperty("data"));
        var comparison = plan.Compare(treated: 1, control: 0);
        var result = comparison.FitGlm();

        Assert.Same(comparison, result.Comparison);
        var fit = Assert.IsType<BinomialFit>(result.Fit.Value);
        Assert.Same(plan.Specification, fit.Specification);
        Assert.Same(plan.Report, result.Comparison.Plan.Report);
        var rows = result.Summary;
        Assert.Equal([EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference],
            rows.Select(row => row.Measure));
        Assert.Equal(comparison.Predict(fit.Coefficients).Select(row => row.Value), rows.Select(row => row.Value));
        Assert.All(rows, row =>
        {
            Assert.Equal("tutoring = 1", row.Treated);
            Assert.Equal("tutoring = 0", row.Control);
            Assert.Equal("All 200 training rows, equally weighted", row.Target);
        });

        var exact = example.GetProperty("exact");
        Assert.Equal(Fraction(exact, "withoutTutoring"), rows[0].Value, Tolerance);
        Assert.Equal(Fraction(exact, "withTutoring"), rows[1].Value, Tolerance);
        Assert.Equal(Fraction(exact, "difference"), rows[2].Value, Tolerance);
        var error = Math.Sqrt(Fraction(exact, "variance"));
        Assert.Equal(error, result.StandardError!.Value, Tolerance);
        CheckReference(example.GetProperty("glm"), Tolerance);
        CheckReference(example.GetProperty("marginaleffects"), NumericalDerivativeTolerance);

        // Center the normal limits on the risk difference.
        const double Critical = 1.959963984540054;
        Assert.Equal(EffectInterval.None, rows[0].Interval);
        Assert.Equal(EffectInterval.None, rows[1].Interval);
        Assert.Equal(EffectInterval.Confidence, rows[2].Interval);
        Assert.Equal(0.95, rows[2].Uncertainty!.Level);
        Assert.Equal(0.15 - Critical * error, rows[2].Lower!.Value, Tolerance);
        Assert.Equal(0.15 + Critical * error, rows[2].Upper!.Value, Tolerance);

        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(["Measure", "Estimate", "Std. error", "Lower", "Upper"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(["Control probability", "0.45", "", "", ""], table.Rows[0].Select(Text));
        Assert.Equal(["Treated probability", "0.6", "", "", ""], table.Rows[1].Select(Text));
        Assert.Equal(["Probability difference", "0.15", "0.0735272", "0.00588932", "0.294111"], table.Rows[2].Select(Text));
        Assert.Contains("95% confidence interval", result.ToString(), StringComparison.Ordinal);
        static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));

        var reverse = plan.Compare(treated: 0, control: 1).FitGlm();
        Assert.Equal(rows[0].Value, reverse.Summary[1].Value, Tolerance);
        Assert.Equal(rows[1].Value, reverse.Summary[0].Value, Tolerance);
        Assert.Equal(-rows[2].Value, reverse.Summary[2].Value, Tolerance);
        Assert.Equal(result.StandardError.Value, reverse.StandardError!.Value, Tolerance);
        Assert.Equal(-rows[2].Upper!.Value, reverse.Summary[2].Lower!.Value, Tolerance);
        Assert.Equal(-rows[2].Lower!.Value, reverse.Summary[2].Upper!.Value, Tolerance);

        void CheckReference(JsonElement reference, double errorTolerance)
        {
            Assert.Equal(reference.GetProperty("withoutTutoring").GetDouble(), rows[0].Value, Tolerance);
            Assert.Equal(reference.GetProperty("withTutoring").GetDouble(), rows[1].Value, Tolerance);
            Assert.Equal(reference.GetProperty("difference").GetDouble(), rows[2].Value, Tolerance);
            Assert.Equal(reference.GetProperty("standardError").GetDouble(), result.StandardError.Value, errorTolerance);
        }
    }

    private static double Fraction(JsonElement exact, string name)
    {
        var value = exact.GetProperty(name);
        return value.GetProperty("numerator").GetDouble() / value.GetProperty("denominator").GetDouble();
    }

    private static OutcomePlan Bind(JsonElement data)
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, passed);
        var graph = builder.Build();
        var cells = data.GetProperty("total");
        var t = new List<int>();
        var s = new List<int>();
        var y = new List<int>();
        for (int cell = 0; cell < cells.GetArrayLength(); cell++)
        {
            int count = cells[cell].GetInt32();
            int successes = data.GetProperty("passed")[cell].GetInt32();
            for (int row = 0; row < count; row++)
            {
                t.Add(data.GetProperty("tutoring")[cell].GetInt32());
                s.Add(data.GetProperty("prior")[cell].GetInt32());
                y.Add(row < successes ? 1 : 0);
            }
        }

        DataFrame students = [
            Series.Create(t.ToArray(), name: "tutoring"),
            Series.Create(s.ToArray(), name: "prior"),
            Series.Create(y.ToArray(), name: "passed")
        ];
        var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
        var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms);
        return graph.TotalEffect(tutoring, passed).AdjustFor(prior).BindOutcome(recipe, students).RequirePlan();
    }
}
