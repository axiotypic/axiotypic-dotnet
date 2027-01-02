// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;
using Axiotypic.Statistics.Modeling;

internal static class BatchFigures
{
    // Repeat only the two candidate fits from Workflow.cs, with the same data, priors and seeds.
    internal static void Write(string fixture, string directory, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var batches = File.ReadLines(fixture).Skip(1).Select(line => line.Split(',')).ToArray();
        var keys = batches.Select(row => row[0]).ToArray();
        var successes = batches.Select(row => int.Parse(row[1], CultureInfo.InvariantCulture)).ToArray();
        var trials = batches.Select(row => int.Parse(row[2], CultureInfo.InvariantCulture)).ToArray();
        var counts = Response.Binomial(successes, trials);
        var predictor = keys.Zip(successes).ToDictionary(pair => pair.First, pair => (double)pair.Second, StringComparer.Ordinal);
        Draw("original", 3);
        Draw("balanced", 4);

        void Draw(string assignment, int column)
        {
            var target = new ObservationTarget("y", keys, "successes per batch", $"known process with {assignment} labels");
            var labels = batches.ToDictionary(row => row[0], row => row[column], StringComparer.Ordinal);
            var groups = keys.Select(key => labels[key] == "A" ? 0 : 1).ToArray();
            var varying = new Model();
            var mean = varying.Parameter("mean", new Beta(2, 2));
            var size = varying.Parameter("size", new LogNormal(1, 1));
            varying.Observe("y", BetaBinomial.FromMeanAndConcentration(mean, size), counts);
            var separate = new Model();
            var a = separate.Parameter("a", new Beta(2, 2));
            var b = separate.Parameter("b", new Beta(2, 2));
            separate.Deterministic("difference", 10 * (b - a));
            var rates = Functions.Concat(a, b);
            separate.Observe("y", new Binomial(rates[groups]), counts);

            var comparison = ModelComparison.Compare(Score(varying, 22), Score(separate, 32));
            var rows = comparison.ByUnit(predictor);
            var path = Path.Combine(directory, assignment);
            using (var table = File.CreateText(path + ".csv"))
            {
                table.WriteLine("batch,process,successes,varying,separate,difference,varying_k,separate_k");
                foreach (var (pair, count) in rows)
                {
                    var process = labels[pair.RowKeys[0]];
                    table.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{pair.RowKeys[0]},{process},{count:R},{pair.Reference.Elpd:R},{pair.Candidate.Elpd:R}," +
                        $"{pair.ElpdDifference:R},{pair.Reference.ParetoK:R},{pair.Candidate.ParetoK:R}"));
                }
            }

            var processes = comparison.ByUnit(labels);
            Save("-process", BayesPlots.ScoreDifferencesByCategory(processes, "Known process", "batch", "varying", "separate"));
            Save("-count", BayesPlots.ScoreDifferences(rows, "Observed successes per ten trials", "batch", "varying", "separate"));

            void Save(string suffix, Figure figure)
            {
                // A canceled layout must not leave an empty file.
                var layout = figure.WithTitle($"Separate minus varying with {assignment} labels")
                    .Layout(new SizeD(864, 510), Figure.DefaultTextStyle(14),
                        CultureInfo.InvariantCulture, token);
                using var stream = File.Create(path + suffix + ".svg");
                layout.WriteSvg(stream);
            }

            PredictiveScore Score(Model model, ulong seed)
            {
                model.IdentifyObservations(target);
                var options = new NutsOptions(seed) { Chains = 4, Warmup = 500, Draws = 2000, TargetAcceptance = 0.8 };
                var fit = model.Sample(options, cancellationToken: token);
                if (!fit.CheckSampling(null, token).Passed)
                {
                    throw new InvalidOperationException("Check sampling before comparing the models.");
                }

                return model.LogLikelihood(fit, "y", token).Loo(token);
            }
        }
    }
}
