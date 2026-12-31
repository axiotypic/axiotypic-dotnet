// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>
/// Compares what the programs print with the exact posterior of the same simulated studies.
/// ReferenceValues/README.md gives the sums and the limits.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class StudyPlanningTests
{
    // The settings of the programs.
    private const int Studies = 200;
    private const double SureEnough = 0.975;
    private const double Narrow = 7;
    private static readonly int[] s_sizes = [50, 70];

    [Fact]
    public async Task TheSharesMatchTheExactPosteriorOfTheSameStudies()
    {
        var limit = TimeSpan.FromMinutes(10);
        var lines = await SampleProgram.OutputAsync("StudyPlanning.cs", limit);
        Assert.Equal(lines, await SampleProgram.OutputAsync("StudyPlanning.fsx", limit));
        Assert.Contains(SampleTable.Section(lines, "What the earlier study says"),
            line => line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal));

        CheckEarlierStudy(new SampleTable(lines, "Quantity"));
        Check(lines, "If there is no gain", _ => 0);
        Check(lines, "If the gain is 5 points", _ => 5);
        var belief = new NormalDistribution(5, 3);
        Check(lines, "If the gain is uncertain", belief.Sample);

        // The last plan draws from the earlier fit, which this test does not repeat. Check what must hold.
        var section = SampleTable.Section(lines, "If the earlier study is the guide");
        CheckMissing(section);
        var guided = new SampleTable(section, "Goal");
        Assert.All(s_sizes, size =>
        {
            var (claims, narrow) = (Share(guided, "Claim a gain", size).Highest, Share(guided, "Narrow interval", size).Highest);
            Assert.InRange(Share(guided, "Claim a gain that is there", size).Highest, 0, claims);
            Assert.InRange(Share(guided, "Claim and narrow interval", size).Highest, 0, Math.Min(claims, narrow));
        });
    }

    private static void CheckEarlierStudy(SampleTable table)
    {
        double[] usual = [46, 58, 39, 51, 62, 44, 55, 48, 35, 53, 60, 47];
        double[] lesson = [57, 49, 66, 52, 71, 45, 60, 55, 40, 63, 58, 54];
        var exact = new ExactPosterior(usual, lesson);

        // The sampling check requires 400 effective draws. A quarter of the SD is five standard errors.
        Assert.Equal(exact.Mean, table.Number("gain", "Mean"), (exact.Sd / 4) + 0.05);
        Assert.Equal(exact.Sd, table.Number("gain", "SD"), (exact.Sd / 4) + 0.05);
    }

    private static void Check(string[] lines, string heading, Func<IRandomSource, double> drawGain)
    {
        var section = SampleTable.Section(lines, heading);
        CheckMissing(section);
        var table = new SampleTable(section, "Goal");
        foreach (var report in StudySimulation.Run(s_sizes, Studies, seed: 1702,
            generate: (size, random) =>
            {
                var gain = drawGain(random);
                var usual = new NormalDistribution(50 - (gain / 2), 10).Sample(size, random);
                return new SimulatedStudy<(double[] Usual, double[] Lesson)>(
                    (usual, new NormalDistribution(50 + (gain / 2), 10).Sample(size, random)), gain);
            },
            analyze: (data, _, _) => new ExactPosterior(data.Usual, data.Lesson).Chances(SureEnough, Narrow),
            cancellationToken: TestContext.Current.CancellationToken))
        {
            CheckGoal("Claim a gain", (chances, _) => chances.Claim);
            CheckGoal("Claim a gain that is there", (chances, gain) => gain > 0 ? chances.Claim : 0);
            CheckGoal("Narrow interval", (chances, _) => chances.Narrow);
            CheckGoal("Claim and narrow interval", (chances, _) => chances.Claim * chances.Narrow);

            // Each study meets the goal with its own chance, so the number that do has this mean and variance.
            void CheckGoal(string goal, Func<(double Claim, double Narrow), double, double> chance)
            {
                double[] all = [.. report.Outcomes.Select(outcome => chance(outcome.Result, outcome.Truth!.Value))];
                var limit = (4.5 * Math.Sqrt(all.Sum(p => p * (1 - p)))) + 0.5;
                var (lowest, highest) = Share(table, goal, report.Size);
                Assert.InRange(all.Sum(), (lowest * Studies) - limit, (highest * Studies) + limit);
            }
        }
    }

    // Another processor can give slightly different draws, so allow for a few fits that do not pass their checks. If most
    // studies had no answer, a cell could hold any share and the other checks would mean little.
    private static void CheckMissing(string[] section)
    {
        var missing = Assert.Single(section, line => line.StartsWith("Studies without an answer: ", StringComparison.Ordinal));
        Assert.InRange(int.Parse(missing.Split(' ')[4], CultureInfo.InvariantCulture), 0, 4);
    }

    // Reads a cell such as "62.5% (55.6 to 68.9)", or "62.0-62.5% (55.1 to 68.9)" if one study has no answer.
    private static (double Lowest, double Highest) Share(SampleTable table, string goal, int size)
    {
        var cell = table[goal, $"{size} in each group"];
        double[] shares = [.. cell[..cell.IndexOf('%', StringComparison.Ordinal)].Split('-')
            .Select(share => double.Parse(share, CultureInfo.InvariantCulture) / 100)];
        return (shares[0], shares[^1]);
    }

    // At each noise the posterior of the gain is normal, so only the noise needs a sum.
    private sealed class ExactPosterior
    {
        private const double LowestNoise = 3, NoiseStep = 0.1;
        private const int NoiseCells = 300;
        private readonly double[] _weights = new double[NoiseCells];
        private readonly double[] _means = new double[NoiseCells];
        private readonly double[] _sds = new double[NoiseCells];

        public ExactPosterior(double[] usual, double[] lesson)
        {
            var size = usual.Length;
            var (usualMean, lessonMean) = (usual.Average(), lesson.Average());
            var (difference, middle) = (lessonMean - usualMean, (lessonMean + usualMean) / 2);
            var squares = usual.Sum(score => (score - usualMean) * (score - usualMean))
                + lesson.Sum(score => (score - lessonMean) * (score - lessonMean));
            for (var i = 0; i < NoiseCells; i++)
            {
                var noise = LowestNoise + (i * NoiseStep);
                var variance = 2 * noise * noise / size;
                _weights[i] = -(((2 * size) - 2) * Math.Log(noise)) - (squares / (2 * noise * noise))
                    - (noise * noise / (2 * 20 * 20))
                    + LogNormal(difference, 25 + variance) + LogNormal(middle - 50, 400 + (variance / 4));
                _means[i] = 25 / (25 + variance) * difference;
                _sds[i] = Math.Sqrt(25 * variance / (25 + variance));
            }

            var highest = _weights.Max();
            var total = _weights.Sum(log => Math.Exp(log - highest));
            for (var i = 0; i < NoiseCells; i++)
            {
                _weights[i] = Math.Exp(_weights[i] - highest) / total;
            }

            Mean = Average(i => _means[i]);
            Sd = Math.Sqrt(Average(i => (_sds[i] * _sds[i]) + ((_means[i] - Mean) * (_means[i] - Mean))));

            static double LogNormal(double x, double variance) => -0.5 * (Math.Log(variance) + (x * x / variance));
        }

        public double Mean { get; }

        public double Sd { get; }

        // The chances that a fit claims a gain and that its interval is narrow, if its draws are worth 1,000 independent
        // ones. The posterior is close enough to normal for the spread of its quantiles.
        public (double Claim, double Narrow) Chances(double sureEnough, double narrow)
        {
            const double Draws = 1000;
            var gain = 1 - Below(0);
            var claim = UpperTail(sureEnough - gain, Math.Sqrt(gain * (1 - gain) / Draws));
            var width = Quantile(0.975) - Quantile(0.025);
            var tail = NormalDistribution.Standard.UpperQuantile(0.025);

            // Two quantiles of independent draws have variances p(1 - p) / n / density² and a covariance of p² / n / density².
            var density = Math.Exp(-0.5 * tail * tail) / Math.Sqrt(2 * Math.PI);
            var error = Sd * Math.Sqrt(2 * ((0.025 * 0.975) - (0.025 * 0.025)) / Draws) / density;
            return (claim, 1 - UpperTail(narrow - width, error));

            static double UpperTail(double limit, double error) => NormalDistribution.Standard.UpperProbability(limit / error);
        }

        private double Average(Func<int, double> value) => Enumerable.Range(0, NoiseCells).Sum(i => _weights[i] * value(i));

        private double Below(double gain) =>
            Average(i => NormalDistribution.Standard.CumulativeProbability((gain - _means[i]) / _sds[i]));

        private double Quantile(double probability)
        {
            var (low, high) = (Mean - (10 * Sd), Mean + (10 * Sd));
            for (var i = 0; i < 40; i++)
            {
                var middle = (low + high) / 2;
                (low, high) = Below(middle) < probability ? (middle, high) : (low, middle);
            }

            return (low + high) / 2;
        }
    }
}
