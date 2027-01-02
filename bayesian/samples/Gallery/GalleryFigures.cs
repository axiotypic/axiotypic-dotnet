// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

internal static class GalleryFigures
{
    // One synthetic reading on each of 50 days.
    private static readonly double[] Readings =
    [
        -1.5, -2.4, -1.6, -0.4, -1.9, -0.8, -1.4, -2.3, -1.3, -0.7,
        -0.1, -2.0, -1.4, -0.6, -1.8, -0.2, -0.8, -0.1, 0.4, -1.3,
        0.9, -0.3, 0.5, -0.9, -0.5, 0.0, 1.1, 0.1, -0.7, 2.1,
        -0.1, 1.0, -0.8, 0.5, 1.4, 0.3, 1.7, 0.6, 2.2, 0.9,
        1.4, 0.1, 1.6, 2.8, 1.1, 1.9, 0.5, 2.3, 2.1, 1.3,
    ];

    internal static void Write(string directory, TextWriter output, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var (model, fit) = Fit(0.8, token);
        var predictions = model.CheckPredictions(fit, "reading", 690, cancellationToken: token);
        var scores = new Dictionary<string, PredictiveScore>(StringComparer.Ordinal)
        {
            ["Moderate noise"] = model.LogLikelihood(fit, "reading", token).Waic(token),
            ["Low noise"] = Score(0.4),
            ["High noise"] = Score(1.6),
        };

        Save("rank", BayesPlots.Rank(fit.Quantities.Where(q => q.Name == "slope")));
        Save("forest", BayesPlots.Forest(fit.Quantities.Where(q => q.Variable.Name == "trend")), 1350);
        Save("compare", BayesPlots.Compare(ModelRanking.Create(scores)), 320);
        Save("densities", BayesPlots.Densities(predictions));
        Save("pit", BayesPlots.Pit(predictions, 691));

        PredictiveScore Score(double noise)
        {
            var (candidate, draws) = Fit(noise, token);
            return candidate.LogLikelihood(draws, "reading", token).Waic(token);
        }

        void Save(string name, Figure figure, int height = 540)
        {
            var path = Path.Combine(directory, name + ".svg");
            // A canceled layout must not leave an empty file.
            var layout = figure.Layout(new SizeD(864, height), Figure.DefaultTextStyle(14),
                CultureInfo.InvariantCulture, token);
            using var stream = File.Create(path);
            layout.WriteSvg(stream);
            output.WriteLine(path);
            output.WriteLine(figure);
        }
    }

    private static (Model Model, Posterior Fit) Fit(double noise, CancellationToken token)
    {
        var model = new Model();
        double[] time = [.. Enumerable.Range(0, Readings.Length).Select(i => (i - 24.5) / 25)];
        var center = model.Parameter("center", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2));
        var trend = model.Deterministic("trend", center + (slope * time));
        model.Observe("reading", new Normal(trend, noise), Readings);
        var fit = model.Sample(new NutsOptions(689) { Chains = 4, Warmup = 250, Draws = 250 }, cancellationToken: token);
        return (model, fit);
    }
}
