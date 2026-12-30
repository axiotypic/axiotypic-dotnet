// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian;

// Calibration of ordered answers with four levels. CalibrationFixture explains the method and holds the seed, the sizes
// and the threshold. The priors and the design here were also fixed before the first run.
internal static class OrderedCalibrationFixture
{
    private const int Draws = 19;
    private const int Rows = 24;
    private const double FirstMean = -1;
    private const double GapPrior = 1.5;

    private static readonly string[] s_labels = ["never", "sometimes", "often", "always"];
    private static readonly double[] s_x = [-1, -1d / 3, 1d / 3, 1];

    internal static readonly string[] Quantities =
        ["slope", "first threshold", "second threshold", "third threshold", "first gap", "second gap", "log likelihood"];

    // Simulates a dataset, fits it with one chain and ranks the true values among the draws. The reversed fit adds the
    // predictor to the thresholds instead of taking it away.
    internal static (int[] Ranks, int Divergences) Rank(Settings settings, uint seed, int index, bool reversed,
        CancellationToken token)
    {
        // The other calibration fixtures use the keys below 32.
        var rng = new Philox(((UInt128)32 << 64) | seed, (uint)index);
        var (slope, first) = (NextNormal(rng), FirstMean + NextNormal(rng));
        var (gap1, gap2) = (GapPrior * Math.Abs(NextNormal(rng)), GapPrior * Math.Abs(NextNormal(rng)));
        double[] thresholds = [first, first + gap1, first + gap1 + gap2];

        // An answer counts the thresholds below the predictor plus a value from the logistic distribution. This needs no
        // probability of an answer, so it shares nothing with the density under test.
        var answers = new int[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var u = 1 - rng.NextDouble();
            var hidden = (slope * s_x[i % s_x.Length]) + Math.Log(u / (1 - u));
            answers[i] = thresholds.Count(threshold => threshold < hidden);
        }

        var model = new Model();
        var beta = model.Parameter("slope", new Normal(0, 1));
        var cut = model.Thresholds("cut", s_labels, new Normal(FirstMean, 1), new HalfNormal(GapPrior));
        var line = beta * Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => s_x[i % s_x.Length])]);
        model.Observe("y", new OrderedLogistic(reversed ? -line : line, cut),
            new OrderedAnswers(s_labels, [.. answers.Select(answer => s_labels[answer])]));
        var posterior = model.Sample(new NutsOptions(((ulong)seed << 32) | (uint)index)
        {
            Chains = 1,
            Warmup = settings.Warmup,
            Draws = Draws * settings.Thinning,
            MaxDegreeOfParallelism = 1,
        }, cancellationToken: token);

        var truth = Values(slope, thresholds, answers);
        var ranks = new int[truth.Length];
        for (var draw = settings.Thinning - 1; draw < posterior.Draws; draw += settings.Thinning)
        {
            var values = posterior.GetDraw(0, draw);
            var fitted = Values(values["slope"], [values["cut", 0], values["cut", 1], values["cut", 2]], answers);
            for (var j = 0; j < truth.Length; j++)
            {
                ranks[j] += fitted[j] < truth[j] ? 1 : 0;
            }
        }

        return (ranks, posterior.Divergences);
    }

    // In the order of Quantities. The log likelihood subtracts two values of the logistic function, as in the definition.
    private static double[] Values(double slope, double[] thresholds, int[] answers)
    {
        var total = 0.0;
        for (var i = 0; i < Rows; i++)
        {
            total += Math.Log(AtOrBelow(answers[i]) - AtOrBelow(answers[i] - 1));

            double AtOrBelow(int level) => level < 0 ? 0 : level == thresholds.Length ? 1
                : 1 / (1 + Math.Exp((slope * s_x[i % s_x.Length]) - thresholds[level]));
        }

        return [slope, .. thresholds, thresholds[1] - thresholds[0], thresholds[2] - thresholds[1], total];
    }
}
