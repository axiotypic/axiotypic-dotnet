// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Compares what the programs print with midpoint sums. ReferenceValues/README.md gives the formulas.</summary>
[Trait("Tier", "Functional")]
public sealed class BehaviorModelsTests
{
    private const string DetectionHeading = "Signal detection against the threshold model";
    private const string ForgettingHeading = "Forgetting, with one rate per person";
    private const int Words = 20, People = 24, Stayed = 16;
    private static readonly double[] s_tests = [1, 2, 4, 7, 14, 28];

    // The C# version takes about 13 seconds alone. On a slow CI machine that ran every other test too, it has taken more
    // than five minutes.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    [Fact]
    public async Task BothLanguagesPrintTheSameLinesWithoutAWarning()
    {
        var lines = await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit);
        Assert.Equal(lines, await SampleProgram.OutputAsync("BehaviorModels.fsx", s_limit));
        Assert.Equal(4, lines.Count(line => line == "Divergences: 0"));
        Assert.Equal(4, lines.Count(line =>
            line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.StartsWith("Warning:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EachPersonsForgettingMatchesNumericalIntegration()
    {
        var (recalled, trueShare) = Recall();
        var (moments, later) = ForgettingPosterior(recalled);
        var section = SampleTable.Section(await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit), ForgettingHeading);
        string[] names = ["start", "b", "typical", "spread"];
        for (var i = 0; i < names.Length; i++)
        {
            CheckEstimate(section, names[i], moments[2 * i], moments[(2 * i) + 1]);
        }

        // The last element of the predictions is for the typical rate.
        foreach (var (tests, members) in new[] { (6, Enumerable.Range(0, Stayed)), (2, Enumerable.Range(Stayed, People - Stayed)) })
        {
            var own = members.Average(i => Math.Abs(later[i] - trueShare(i, 28)));
            var typical = members.Average(i => Math.Abs(later[People] - trueShare(i, 28)));
            var prefix = $"Mean error on day 28 after {tests} tests: ";
            var words = Assert.Single(section, line => line.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..].Split(' ');
            Assert.Equal(own, SampleEstimate.Number(words[0]), 0.01);
            Assert.Equal(typical, SampleEstimate.Number(words[5]), 0.01);
            Assert.True(own < typical);
        }
    }

    [Fact]
    public async Task OnlyTheLogOddsKeepTheStartInItsRange()
    {
        var (recalled, _) = Recall();
        double[] average = [.. s_tests.Select((_, t) => recalled.Take(Stayed).Average(person => (double)person[t] / Words))];
        var table = new SampleTable(await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit), "Fitted");
        Assert.Equal(["Start itself", "Log odds of the start"], table.Labels);
        Assert.All(table.Labels, label => Assert.Equal(BestStart(average), table.Number(label, "All people"), 0.0006));
        Assert.All(table.Labels, label => Assert.Equal(200, table.Number(label, "Refits")));
        Assert.InRange(table.Number("Start itself", "Failed"), 1, 40);
        Assert.InRange(table.Number("Start itself", "Above 1"), 20, 180);
        Assert.Equal(0, table.Number("Log odds of the start", "Failed"));
        Assert.Equal(0, table.Number("Log odds of the start", "Above 1"));

        // A refit that stops early can be anywhere. Counting those made the largest start 420.
        Assert.InRange(table.Number("Start itself", "Largest"), 1.01, 10);
        Assert.InRange(table.Number("Log odds of the start", "Largest"), 0.9, 1);
    }

    [Fact]
    public async Task TheBayesFactorMatchesNumericalIntegration()
    {
        var lines = await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit);
        var threshold = Threshold();
        var table = new SampleTable(SampleTable.Section(lines, DetectionHeading), "Prior SD of d");
        Assert.Equal(["1", "2"], table.Labels);

        // Issue 1431 gives the log evidence and issue 1432 the factor for the first prior.
        Assert.Equal(-8.69349, SignalDetection(1).LogEvidence, 0.00001);
        Assert.Equal(1.507, Factor(1), 0.0005);
        Assert.True(Factor(2) < 1);
        foreach (var label in table.Labels)
        {
            var exact = Factor(SampleEstimate.Number(label));
            var error = table.Number(label, "Error");
            Assert.InRange(error, 0.001, 0.02);
            var factor = table.Number(label, "Bayes factor");
            Assert.Equal(exact, factor, (5 * error) + 0.0005);

            // At equal prior odds the probability is F / (1 + F). Both numbers are rounded to three decimals.
            Assert.Equal(factor / (1 + factor), table.Number(label, "Probability"), 0.0007);
        }

        double Factor(double sd) => Math.Exp(SignalDetection(sd).LogEvidence - threshold.LogEvidence);
    }

    [Fact]
    public async Task BothModelsGiveTheSameTwoRates()
    {
        var lines = await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit);
        foreach (var (heading, names, exact) in new[]
            { ("Signal detection", new[] { "d", "b" }, SignalDetection(1)), ("Threshold", new[] { "t", "g" }, Threshold()) })
        {
            var section = SampleTable.Section(lines, heading);
            string[] all = [.. names, "hit rate", "false alarm rate"];
            for (var i = 0; i < all.Length; i++)
            {
                CheckEstimate(section, all[i], exact.Moments[2 * i], exact.Moments[(2 * i) + 1]);
            }

            Assert.Equal(0.6, exact.Moments[4], 0.01);
            Assert.Equal(0.11, exact.Moments[6], 0.01);
        }
    }

    [Fact]
    public async Task TheScoreOfTheLastChoicesMatchesAFitWithoutThem()
    {
        // Repeat the simulation of the programs, and fit the trials before the last one.
        const int Count = 20, Trials = 60;
        var random = new Philox(1440);
        double[] rates = [.. Enumerable.Range(0, Count).Select(_ =>
            LearningModel.Chance(Math.Log(3.0 / 7) + (0.8 * NormalDistribution.Standard.Sample(random))))];
        double[] firstPays = [.. Enumerable.Range(0, Trials).Select(t => t is < 20 or >= 40 ? 0.8 : 0.2)];
        var data = LearningModel.Play(rates, 4, firstPays, random);
        var fit = LearningModel.Build(new(data.TookFirst[..^1], data.Reward[..^1]))
            .Sample(new NutsOptions(1442), cancellationToken: TestContext.Current.CancellationToken);
        double[] sensitivity = [.. fit["sensitivity"].Draws()];
        var score = Enumerable.Range(0, Count).Average(person => Math.Log(fit["rate"].Draws(person).ToArray()
            .Zip(sensitivity, (rate, k) => Math.Exp(LearningModelTests.LogChances(data, person, rate, k)[^1])).Average()));

        var section = SampleTable.Section(await SampleProgram.OutputAsync("BehaviorModels.cs", s_limit), "Learning from rewards");
        var printed = SampleTable.Value(section, "Average chance that the model gave to a last choice it had not seen: ");
        Assert.Equal(Math.Exp(score), printed, 0.006);

        // Each true value of the group should be within four posterior standard deviations.
        var table = new SampleTable(section, "name");
        foreach (var (name, truth) in new[] { ("typical", 0.3), ("spread", 0.8), ("sensitivity", 4) })
        {
            Assert.Equal(truth, table.Number(name, "mean"), 4 * table.Number(name, "sd"));
        }
    }

    // Five standard errors for 400 independent draws make a quarter of the standard deviation.
    private static void CheckEstimate(string[] section, string name, double mean, double square)
    {
        var sd = Math.Sqrt(square - (mean * mean));
        var table = new SampleTable(section, "name");
        Assert.Equal(mean, table.Number(name, "mean"), sd / 4);
        Assert.Equal(sd, table.Number(name, "sd"), sd / 4);
    }

    // The seed and the true values of the programs. Each row has the counts of one person.
    private static (int[][] Recalled, Func<int, double, double> TrueShare) Recall()
    {
        var random = new Philox(1432);
        double[] rate = [.. Enumerable.Range(0, People).Select(_ => 0.5 * Math.Exp(0.5 * NormalDistribution.Standard.Sample(random)))];
        double Share(int i, double day) => 0.95 * Math.Pow((0.8 * day) + 1, -rate[i]);
        int[][] recalled = [.. rate.Select((_, i) => s_tests.Take(i < Stayed ? 6 : 2)
            .Select(day => Enumerable.Range(0, Words).Select(_ => random.NextDouble()).Count(u => u < Share(i, day))).ToArray())];
        return (recalled, Share);
    }

    // Given the start, b, the center and the spread, the people are independent. Each one needs an integral over the
    // logarithm of the rate. Return the first two moments of each unknown and the mean share on day 28 for each person.
    private static (double[] Moments, double[] Later) ForgettingPosterior(int[][] recalled)
    {
        double[] logRates = [.. Grid(-3.5, 2, 55)];
        var hyper = (from center in Grid(-1.8, 0.6, 16) from spread in Grid(0.1, 1.2, 14) select (center, spread)).ToArray();
        double[][] weights = [.. hyper.Select(at => logRates.Select(u =>
            Math.Exp(LogNormal(u, at.center, at.spread)) / at.spread).ToArray())];
        var outer = (from start in Grid(0.6, 1, 14) from logB in Grid(-3, 2, 20) select (start, b: Math.Exp(logB), logB)).ToArray();
        var parts = outer.AsParallel().AsOrdered().Select(at =>
        {
            double[][] shares = [.. s_tests.Select(day => logRates.Select(u => at.start * Math.Exp(-Math.Exp(u) * Math.Log((at.b * day) + 1))).ToArray())];
            double[][] likelihood = [.. recalled.Select(counts => logRates.Select((_, r) => Math.Exp(
                counts.Select((count, t) => (count * Math.Log(shares[t][r])) + ((Words - count) * Math.Log(1 - shares[t][r]))).Sum())).ToArray())];

            // The prior of the start is proportional to its cube, and the logarithm of b is standard normal.
            var prior = (3 * Math.Log(at.start)) + LogNormal(at.logB, 0, 1);
            return hyper.Select((group, h) =>
            {
                var log = prior + LogNormal(group.center, -1, 1) + LogNormal(group.spread, 0, 1);
                var typical = Math.Exp(group.center);
                var values = new double[8 + People + 1];
                for (var i = 0; i < People; i++)
                {
                    var (total, later) = (0.0, 0.0);
                    for (var r = 0; r < logRates.Length; r++)
                    {
                        var mass = likelihood[i][r] * weights[h][r];
                        total += mass;
                        later += mass * shares[^1][r];
                    }

                    log += Math.Log(total);
                    values[8 + i] = later / total;
                }

                double[] unknowns = [at.start, at.b, typical, group.spread];
                for (var i = 0; i < unknowns.Length; i++)
                {
                    values[2 * i] = unknowns[i];
                    values[(2 * i) + 1] = unknowns[i] * unknowns[i];
                }

                values[^1] = at.start * Math.Pow((at.b * 28) + 1, -typical);
                return (log, values);
            }).ToArray();
        }).SelectMany(rows => rows);
        var (_, means) = Average(parts);
        return (means[..8], means[8..]);
    }

    // For each b and rate, the best start has a closed form. Search the other two on finer and finer grids.
    private static double BestStart(double[] average)
    {
        var (logB, logRate, width) = (0.0, -1.0, 3.0);
        var best = (Loss: double.PositiveInfinity, Start: 0.0, LogB: 0.0, LogRate: 0.0);
        for (var round = 0; round < 40; round++, width *= 0.7)
        {
            foreach (var x in Grid(logB - width, logB + width, 41))
            {
                foreach (var y in Grid(logRate - width, logRate + width, 41))
                {
                    double[] power = [.. s_tests.Select(day => Math.Pow((Math.Exp(x) * day) + 1, -Math.Exp(y)))];
                    var start = power.Zip(average, (p, share) => p * share).Sum() / power.Sum(p => p * p);
                    var loss = power.Zip(average, (p, share) => Math.Pow((start * p) - share, 2)).Sum();
                    best = loss < best.Loss ? (loss, start, x, y) : best;
                }
            }

            (logB, logRate) = (best.LogB, best.LogRate);
        }

        return best.Start;
    }

    // Integrate over the two normal scores h = d/2 - b and f = -d/2 - b. The change of variables has a factor of 1.
    private static (double LogEvidence, double[] Moments) SignalDetection(double sd)
    {
        const int Cells = 1200;
        const double Low = -6, Step = 0.01;
        var chance = new double[Cells];
        var below = 0.0; // The chance of a score below -6 is 1e-9.
        for (var i = 0; i < Cells; i++)
        {
            var density = Math.Exp(-Math.Pow(Low + ((i + 0.5) * Step), 2) / 2) / Math.Sqrt(2 * Math.PI);
            chance[i] = below + (density * Step / 2);
            below += density * Step;
        }

        return Average(
            from i in Enumerable.Range(250, 700) // Scores from -3.5 to 3.5 hold all the probability that matters.
            from j in Enumerable.Range(250, 700)
            let h = Low + ((i + 0.5) * Step)
            let f = Low + ((j + 0.5) * Step)
            let d = h - f
            let b = -(h + f) / 2
            let log = LogNormal(d, 1, sd) + LogNormal(b, 0, 1) - Math.Log(2 * Math.PI * sd) + Math.Log(Step * Step)
                + LogAnswers(chance[i], chance[j])
            select (log, new[] { d, d * d, b, b * b, chance[i], chance[i] * chance[i], chance[j], chance[j] * chance[j] }));
    }

    private static (double LogEvidence, double[] Moments) Threshold()
    {
        const int Cells = 1000;
        return Average(
            from t in Grid(0, 1, Cells)
            from g in Grid(0, 1, Cells)
            let hit = t + ((1 - t) * g)
            select (LogAnswers(hit, g) - (2 * Math.Log(Cells)), new[] { t, t * t, g, g * g, hit, hit * hit, g, g * g }));
    }

    // The logarithm of the number of ways to choose 60 of 100 trials, times the number of ways to choose 11 of 100.
    private static readonly double s_logWays = LogChoose(60) + LogChoose(11);

    private static double LogAnswers(double hit, double falseAlarm) => s_logWays
        + (60 * Math.Log(hit)) + (40 * Math.Log(1 - hit)) + (11 * Math.Log(falseAlarm)) + (89 * Math.Log(1 - falseAlarm));

    private static double LogChoose(int successes) =>
        Enumerable.Range(1, successes).Sum(i => Math.Log((100.0 - successes + i) / i));

    // Leave out constants. A caller that needs them adds them.
    private static double LogNormal(double x, double mean, double sd) => -(x - mean) * (x - mean) / (2 * sd * sd);

    private static IEnumerable<double> Grid(double from, double to, int cells) =>
        Enumerable.Range(0, cells).Select(i => from + ((i + 0.5) * (to - from) / cells));

    private static (double LogTotal, double[] Means) Average(IEnumerable<(double Log, double[] Values)> nodes)
    {
        var all = nodes.ToArray();
        var largest = all.Max(node => node.Log);
        var total = all.Sum(node => Math.Exp(node.Log - largest));
        var means = new double[all[0].Values.Length];
        foreach (var (log, values) in all)
        {
            var weight = Math.Exp(log - largest) / total;
            for (var i = 0; i < means.Length; i++)
            {
                means[i] += weight * values[i];
            }
        }

        return (largest + Math.Log(total), means);
    }
}
