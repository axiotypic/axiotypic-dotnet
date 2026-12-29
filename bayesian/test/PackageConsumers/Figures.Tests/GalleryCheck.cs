// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

/// <summary>
/// Draws the five figures of the gallery and compares their values with the public statistics. Each file must then have
/// the same bytes as the one from the gallery's own program, which fits the models again.
/// </summary>
internal static class GalleryCheck
{
    // The readings in GalleryFigures.cs. If they differ, the files differ too.
    private static readonly double[] Readings =
    [
        -1.5, -2.4, -1.6, -0.4, -1.9, -0.8, -1.4, -2.3, -1.3, -0.7,
        -0.1, -2.0, -1.4, -0.6, -1.8, -0.2, -0.8, -0.1, 0.4, -1.3,
        0.9, -0.3, 0.5, -0.9, -0.5, 0.0, 1.1, 0.1, -0.7, 2.1,
        -0.1, 1.0, -0.8, 0.5, 1.4, 0.3, 1.7, 0.6, 2.2, 0.9,
        1.4, 0.1, 1.6, 2.8, 1.1, 1.9, 0.5, 2.3, 2.1, 1.3,
    ];

    internal static void Run()
    {
        var gallery = RunGallery();
        var (model, fit) = Fit(0.8);
        var predictions = model.CheckPredictions(fit, "reading", 690);
        Passed("rank", Rank(fit), 540);
        Passed("forest", Forest(fit), 1350);
        Passed("compare", Compare(model, fit), 320);
        Passed("densities", Densities(predictions), 540);
        Passed("pit", Pit(predictions), 540);

        void Passed(string name, (Figure Figure, string Title, string[] Texts) result, double height)
        {
            var svg = Svg.Write(result.Figure, 864, height);
            svg.MustSay(result.Title, result.Texts);
            svg.MustEqual(gallery[name]);
            Console.WriteLine($"Passed the gallery, {name}");
        }
    }

    private static Dictionary<string, Svg> RunGallery()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            GalleryFigures.Write(directory.FullName, TextWriter.Null, CancellationToken.None);
            var files = directory.GetFiles();
            if (files.Length != 5)
            {
                throw new InvalidOperationException($"Expected five figures in the gallery, found {files.Length}.");
            }

            return files.ToDictionary(file => Path.GetFileNameWithoutExtension(file.Name),
                file => new Svg(File.ReadAllBytes(file.FullName)), StringComparer.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static (Model Model, Posterior Fit) Fit(double noise)
    {
        var model = new Model();
        var time = Expr.Constant(Enumerable.Range(0, Readings.Length).Select(i => (i - 24.5) / 25).ToArray());
        var center = model.Parameter("center", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2));
        var trend = model.Deterministic("trend", center + (slope * time));
        model.Observe("reading", new Normal(trend, noise), Readings);
        return (model, model.Sample(new NutsOptions(689) { Chains = 4, Warmup = 250, Draws = 250 }));
    }

    private static (Figure, string, string[]) Rank(Posterior fit)
    {
        var slope = fit.Quantities.Single(quantity => quantity.Name == "slope");
        var figure = BayesPlots.Rank([slope]);

        // One generator with the default seed simulates the band and then breaks ties.
        var random = new Philox(0);
        var band = RankBand.Create(4, 250, random);
        var ranks = band.Compare(slope.Draws(), random);
        var points = band.Points.ToArray();
        var panel = figure.Panels.Single();
        Data.MustEqual(panel, "chains", Data.Lines(Enumerable.Range(0, 4).Select(i => (points, ranks.GetCurve(i).ToArray()))));
        Data.MustEqual(panel, "limits", Data.Lines([(points, band.Lower.ToArray()), (points, band.Upper.ToArray())]));
        var outside = Enumerable.Range(0, 4).Count(i => !ranks.IsInside(i));
        return (figure, "Chain ranks",
        [
            "The curves show slope across 4 chains of 250 draws.", $"{outside} of 4 curves leave the 95% band",
            "Pooled rank fraction", "Fraction of chain", "Chains", "Band limits",
        ]);
    }

    private static (Figure, string, string[]) Forest(Posterior fit)
    {
        var trend = fit.Quantities.Where(quantity => quantity.Variable.Name == "trend").ToArray();
        var figure = BayesPlots.Forest(trend);
        var table = trend.Summary();
        CheckIntervals(figure, [.. table.Select(row => (row.Name, row.Mean, row.Lower, row.Upper))]);

        // The description writes this level with a decimal point in every culture.
        Svg.Write(BayesPlots.Forest(trend, new SummaryOptions(0.975)), 864, 1350)
            .MustSay("Means and credible intervals", "the central 97.5% credible interval.");

        // Each row has its label in the drawing.
        return (figure, "Means and credible intervals",
        [
            "The forest has 50 rows.", "the central 90% credible interval.", "Estimate",
            .. Enumerable.Range(0, 50).Select(i => $"trend[{i}]"),
        ]);
    }

    private static (Figure, string, string[]) Compare(Model model, Posterior fit)
    {
        var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>(StringComparer.Ordinal)
        {
            ["Moderate noise"] = model.LogLikelihood(fit, "reading").Waic(),
            ["Low noise"] = Score(0.4),
            ["High noise"] = Score(1.6),
        });
        var figure = BayesPlots.Compare(ranking);
        CheckIntervals(figure,
        [
            .. ranking.Models.Select(row => (row.Name, row.Comparison.ElpdDifference,
                row.Comparison.ElpdDifference - row.Comparison.StandardError,
                row.Comparison.ElpdDifference + row.Comparison.StandardError)),
        ]);
        return (figure, "Model ranking by WAIC",
        [
            "The ranking shows 3 models, best first.", $"predictive density from {ranking.Models[0].Name}.",
            $"The scores have {ranking.Models.Sum(row => row.Score.WarningCount)} warning", "ELPD difference from best",
            "Moderate noise", "Low noise", "High noise",
        ]);

        static PredictiveScore Score(double noise)
        {
            var (model, fit) = Fit(noise);
            return model.LogLikelihood(fit, "reading").Waic();
        }
    }

    private static void CheckIntervals(Figure figure, (string Name, double Estimate, double Lower, double Upper)[] rows)
    {
        var panel = figure.Panels.Single();
        var names = rows.Select(row => row.Name).ToArray();
        Data.MustEqual(panel, "estimates",
            Mark.Points(Column.Copy(rows.Select(row => row.Estimate).ToArray()), Column.Copy(names)));

        // The missing point between two lines has the name of the second.
        Data.MustEqual(panel, "intervals", Mark.Line(
            Column.Copy(rows.SelectMany(row => new[] { double.NaN, row.Lower, row.Upper }).Skip(1).ToArray()),
            Column.Copy(names.SelectMany(name => Enumerable.Repeat(name, 3)).Skip(1).ToArray())));
    }

    private static (Figure, string, string[]) Densities(PredictiveCheck check)
    {
        var figure = BayesPlots.Densities(check);
        var panel = figure.Panels.Single();
        Data.MustEqual(panel, "observed", Data.Lines([Curve(check.Observed)]));

        // The figure takes 50 simulated data sets, one from each chain in turn.
        Data.MustEqual(panel, "simulated", Data.Lines(Enumerable.Range(0, 50).Select(i =>
        {
            var draw = check.Simulations.GetDraw(i % 4, i / 4);
            return Curve(Enumerable.Range(0, Readings.Length).Select(row => draw["reading", row]).ToArray());
        })));
        return (figure, "Observed and simulated densities",
        [
            "The thick curve estimates the density of 50 observed values of reading.",
            "There are 50 thin curves, one for each simulated data set of the same size.",
            "Density", "Simulated", "Observed",
        ]);

        static (double[], double[]) Curve(ReadOnlySpan<double> values)
        {
            var curve = KernelDensity.Estimate(values);
            return (curve.Points.ToArray(), curve.Heights.ToArray());
        }
    }

    private static (Figure, string, string[]) Pit(PredictiveCheck check)
    {
        var figure = BayesPlots.Pit(check, 691);
        var values = check.Pit(691);
        var distribution = EmpiricalDistribution.Create<double>(values.ToArray());

        // The distribution is flat between two values and rises at each.
        var steps = new List<(double[], double[])>();
        var (x, y) = (0d, 0d);
        for (var i = 0; i < distribution.Points.Length; i++)
        {
            var (nextX, nextY) = (distribution.Points[i], distribution.Probabilities[i]);
            steps.Add(([x, nextX, nextX], [y, y, nextY]));
            (x, y) = (nextX, nextY);
        }

        if (x < 1)
        {
            steps.Add(([x, 1], [y, y]));
        }

        var marked = check.CheckCalibration(691).LeadingObservations.Select(row => values[row.Position]).ToArray();
        var panel = figure.Panels.Single();
        Data.MustEqual(panel, "pit", Data.Lines(steps));
        Data.MustEqual(panel, "leading",
            Mark.Points(Column.Copy(marked), Column.Copy(marked.Select(distribution.CumulativeProbability).ToArray())));
        return (figure, "Predictive PIT values",
        [
            "The steps show the cumulative fraction of 50 PIT values against the uniform diagonal.",
            $"contribute most to the calibration test, {marked.Length} in all.", "PIT value", "Cumulative fraction",
            "Uniform", "Leading observations",
        ]);
    }
}
