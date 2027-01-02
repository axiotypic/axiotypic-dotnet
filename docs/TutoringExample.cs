// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Engineering;

internal sealed record TutoringExample(
    double WithoutTutoring, double WithTutoring, double StandardError, Posterior Posterior)
{
    public double Difference => WithTutoring - WithoutTutoring;

    public static TutoringExample Run(NutsOptions options, CancellationToken cancellationToken = default)
    {
        // Each student supplies one binary outcome. Practice and survey response are outside this regression.
        (int Prior, int Tutoring, int Passed, int Total)[] cells =
        [
            (0, 0, 4, 20), (0, 1, 32, 80),
            (1, 0, 56, 80), (1, 1, 16, 20)
        ];
        var students = (from cell in cells
                        from i in Enumerable.Range(0, cell.Total)
                        select (cell.Prior, cell.Tutoring, Passed: i < cell.Passed ? 1 : 0)).ToArray();
        DataFrame data =
        [
            Series.Create(students.Select(s => s.Prior).ToArray(), name: "prior"),
            Series.Create(students.Select(s => s.Tutoring).ToArray(), name: "tutoring"),
            Series.Create(students.Select(s => s.Passed).ToArray(), name: "passed")
        ];
        var tutoring = Formula.Continuous<int>("tutoring");
        var prior = Formula.Continuous<int>("prior");
        var spec = Formula.Bernoulli("passed").On(Formula.Intercept + tutoring * prior).Bind(data);
        var schema = spec.Design.Schema;
        var inputs = schema.Terms.SelectMany(term => term.Inputs)
            .Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
        if (spec.Response.Name != "passed" || !inputs.SetEquals(["tutoring", "prior"]) ||
            spec.Varying.Count != 0 || spec.Offset is not null)
        {
            throw new InvalidOperationException("Expected passed given tutoring and prior attainment only.");
        }

        // Equal numbers in the two prior attainment groups give each prediction weight 1/2.
        ReadOnlyDataFrame without =
        [
            ReadOnlySeries.Create([0, 0], name: "tutoring"),
            ReadOnlySeries.Create([0, 1], name: "prior")
        ];
        ReadOnlyDataFrame withTutoring =
        [
            ReadOnlySeries.Create([1, 1], name: "tutoring"),
            ReadOnlySeries.Create([0, 1], name: "prior")
        ];
        var off = schema.Transform(without);
        var on = schema.Transform(withTutoring);
        var fit = GeneralizedLinearModel.Fit(spec, cancellationToken).GetFitOrThrow();
        var untreated = fit.PredictMean(off);
        var treated = fit.PredictMean(on);
        var p0 = untreated.Average();
        var p1 = treated.Average();

        // Delta method for fixed target weights. Only the standard error comes from the linear contrast.
        var gradient = new double[schema.ColumnCount];
        for (var i = 0; i < on.RowCount; i++)
        {
            for (var j = 0; j < gradient.Length; j++)
            {
                gradient[j] += (treated[i] * (1 - treated[i]) * on[i, j]
                    - untreated[i] * (1 - untreated[i]) * off[i, j]) / on.RowCount;
            }
        }

        var error = fit.Estimate(Contrast.Linear(schema, gradient))[0].StandardError;

        var model = new Model();
        var beta = model.Coefficients("beta", schema, prior: new Normal(0, 2));
        model.Observe("passed", spec, beta);
        var differences = spec.PredictMean(on, beta) - spec.PredictMean(off, beta);
        model.Deterministic("difference", Functions.Sum(differences) / on.RowCount);
        var posterior = model.Sample(options, cancellationToken: cancellationToken);

        var figure = Figure.Single(Plots.Points([0, 1], [p0, p1])
            .WithX(Axis.Linear().WithTitle("Tutoring"))
            .WithY(Axis.Linear(new Range<double>(0, 1)).WithTitle("Standardized probability of passing")));
        var prepared = figure.Prepare(cancellationToken);
        var layout = prepared.Layout(
            new SizeD(640, 480), new TextStyle(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture, cancellationToken);
        using var svg = new MemoryStream();
        layout.WriteSvg(svg);

        // Four disjoint binomial cells give an independent check on the gradient calculation.
        var expectedError = Math.Sqrt(0.16 / 20 + 0.24 / 80 + 0.21 / 80 + 0.16 / 20) / 2;
        if (prepared.IsEmpty || svg.Length == 0 || !(Math.Abs(p0 - 0.45) <= 1e-8 && Math.Abs(p1 - 0.60) <= 1e-8 &&
            Math.Abs(error - expectedError) <= 1e-8))
        {
            throw new InvalidOperationException("Check the plotted probabilities and their difference's standard error.");
        }

        return new TutoringExample(p0, p1, error, posterior);
    }
}
