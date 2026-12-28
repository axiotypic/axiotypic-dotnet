// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Compares each posterior with numerical integration. ReferenceValues/README.md gives the formulas.</summary>
[Trait("Tier", "Functional")]
public sealed class RethinkingSampleTests
{
    [Fact]
    public async Task BothLanguagesPrintTheSameLinesWithoutAWarning()
    {
        var lines = await SampleProgram.OutputAsync("Rethinking.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Rethinking.fsx"));
        Assert.Equal(5, lines.Count(line => line.EndsWith(", 0 divergences", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.StartsWith("Check:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheThermometersGiveAPreciseSumOfTwoUncertainSlopes()
    {
        var rng = new Philox(1);
        double[] Draw(double mean, double sd) => [.. Enumerable.Range(0, 80).Select(_ => new NormalDistribution(mean, sd).Sample(rng))];
        var outside = Draw(5, 4);
        double[] north = [.. outside.Zip(Draw(0, 0.1), (x, y) => x + y)];
        double[] south = [.. outside.Zip(Draw(0, 0.1), (x, y) => x + y)];
        double[] heat = [.. outside.Zip(Draw(0, 3), (x, y) => 60 - (2 * x) + y)];

        // Use coefficients for the sum and half the difference of the readings, so that the last two are nearly uncorrelated.
        // Their priors are independent: north + south has variance 50, and so has north - south.
        double[][] columns =
        [
            [.. heat.Select(_ => 1.0)],
            [.. north.Zip(south, (n, s) => (n + s) / 2)],
            [.. north.Zip(south, (n, s) => (n - s) / 2)],
        ];
        double[] priorMean = [50, 0, 0];
        double[] priorVariance = [625, 50, 50];
        double[] residual = [.. heat.Select((h, i) => h - columns.Zip(priorMean, (c, m) => c[i] * m).Sum())];

        // Given the noise, the coefficients are normal. Integrate over the noise alone.
        var nodes = Grid(1.5, 6, 2000).Select(sigma =>
        {
            double[][] precision = [new double[3], new double[3], new double[3]];
            var score = new double[3];
            for (var j = 0; j < 3; j++)
            {
                score[j] = Dot(columns[j], residual) / (sigma * sigma);
                for (var k = 0; k < 3; k++)
                {
                    precision[j][k] = (Dot(columns[j], columns[k]) / (sigma * sigma)) + (j == k ? 1 / priorVariance[j] : 0);
                }
            }

            var (shift, covariance, logDeterminant) = Solve(precision, score);
            var log = (-0.2 * sigma) - (heat.Length * Math.Log(sigma)) - (Dot(residual, residual) / (2 * sigma * sigma))
                + (Dot(score, shift) / 2) - (logDeterminant / 2);
            var sum = priorMean[1] + shift[1];
            var difference = shift[2];
            return (log, new[]
            {
                sigma, sigma * sigma, sum, (sum * sum) + covariance[1][1],
                (sum + difference) / 2,
                (Math.Pow(sum + difference, 2) + covariance[1][1] + covariance[2][2] + (2 * covariance[1][2])) / 4,
            });
        });
        var moments = Average(nodes);

        var section = await SectionAsync("Heating");
        Check(section, "noise", moments[0], moments[1]);
        Check(section, "north + south", moments[2], moments[3]);
        Check(section, "north", moments[4], moments[5]);
        Assert.True(Sd(moments[4], moments[5]) > 10 * Sd(moments[2], moments[3]));
    }

    [Fact]
    public async Task TheGapBetweenCouriersDisappearsWithinRoutes()
    {
        int[] onTime = [240, 64, 90, 88, 18, 80];
        int[] parcels = [400, 100, 200, 200, 100, 400];

        // Without routes, each courier has its own integral.
        var overall = await SectionAsync("Couriers");
        double[] Alone(int courier)
        {
            var yes = onTime.Where((_, row) => row % 2 == courier).Sum();
            var all = parcels.Where((_, row) => row % 2 == courier).Sum();
            return Average(Grid(-4, 4, 4000).Select(skill =>
                (LogBinomial(yes, all, skill) + LogNormal(skill, 0, 2), new[] { skill, skill * skill })));
        }

        var (red, blue) = (Alone(0), Alone(1));
        Check(overall, "skill[Red]", red[0], red[1]);
        Check(overall, "skill[Blue]", blue[0], blue[1]);
        CheckEstimate(overall, "Red - Blue", red[0] - blue[0],
            Math.Sqrt(Math.Pow(Sd(red[0], red[1]), 2) + Math.Pow(Sd(blue[0], blue[1]), 2)));

        // Given the skill of both couriers, the routes are independent.
        double[] effects = [.. Grid(-6, 6, 800)];
        var within = Average(
            from skill in Grid(-5, 5, 120)
            from gap in Grid(-1, 1, 100)
            let log = LogNormal(skill, 0, 2) + LogNormal(skill - gap, 0, 2) + Enumerable.Range(0, 3).Sum(route =>
                LogSum(effects.Select(ease => LogNormal(ease, 0, 1)
                    + LogBinomial(onTime[2 * route], parcels[2 * route], skill + ease)
                    + LogBinomial(onTime[(2 * route) + 1], parcels[(2 * route) + 1], skill - gap + ease))))
            select (log, new[] { gap, gap * gap, skill, skill * skill }));
        var section = await SectionAsync("Couriers by route");
        Check(section, "Red - Blue", within[0], within[1]);
        Check(section, "skill[Red]", within[2], within[3]);
        Assert.True(red[0] - blue[0] > 0.5);
        Assert.InRange(within[0], -0.2, 0.2);
    }

    [Fact]
    public async Task SharingInformationReducesTheErrorInSmallTrays()
    {
        var rng = new Philox(3);
        int[] sizes = [4, 12, 40];
        int[] seeds = [.. sizes.SelectMany(size => Enumerable.Repeat(size, 15))];
        double[] chance = [.. seeds.Select(_ => Logistic(new NormalDistribution(0.5, 0.8).Sample(rng)))];
        int[] sprouted = [.. seeds.Zip(chance, (count, p) => new BinomialDistribution(count, p).Sample(rng))];

        // Given the typical tray and the spread, the trays are independent. Trays with equal counts share an integral.
        var kinds = seeds.Zip(sprouted).Distinct().ToArray();
        double[] logOdds = [.. Grid(-8, 10, 300)];
        var nodes =
            from typical in Grid(-0.5, 2.2, 40)
            from spread in Grid(0.2, 2.4, 40)
            let parts = kinds.ToDictionary(kind => kind, kind =>
            {
                double[] terms = [.. logOdds.Select(x =>
                    LogBinomial(kind.Second, kind.First, x) + LogNormal(x, typical, spread) - Math.Log(spread))];
                var total = LogSum(terms);
                return (total, p: terms.Select((term, i) => Math.Exp(term - total) * Logistic(logOdds[i])).Sum());
            })
            let trays = seeds.Zip(sprouted, (n, s) => parts[(n, s)]).ToArray()
            select (LogNormal(typical, 0, 1) + LogNormal(spread, 0, 1) + trays.Sum(tray => tray.total),
                (double[])[typical, typical * typical, spread, spread * spread, .. trays.Select(tray => tray.p)]);
        var moments = Average(nodes);

        var section = await SectionAsync("Trays");
        Check(section, "typical", moments[0], moments[1]);
        Check(section, "spread", moments[2], moments[3]);
        foreach (var size in sizes)
        {
            int[] rows = [.. Enumerable.Range(0, seeds.Length).Where(row => seeds[row] == size)];
            var share = rows.Average(row => Math.Abs(((double)sprouted[row] / size) - chance[row]));
            var shared = rows.Average(row => Math.Abs(moments[4 + row] - chance[row]));
            var words = section.Single(line => line.StartsWith($"Mean error in trays of {size}:", StringComparison.Ordinal)).Split(' ');
            Assert.Equal(share, SampleEstimate.Number(words[6]), 0.0006);
            Assert.Equal(shared, SampleEstimate.Number(words[12]), 0.01);
            Assert.True(size > 4 || share - shared > 0.03);
        }
    }

    [Fact]
    public async Task TheHelplineModelSeparatesTheTwoKindsOfQuietDay()
    {
        var rng = new Philox(4);
        int[] calls = [.. Enumerable.Range(0, 200).Select(_ => rng.NextDouble() < 0.25 ? 0 : new PoissonDistribution(2).Sample(rng))];
        var quiet = calls.Count(count => count == 0);
        var total = calls.Sum();
        var moments = Average(
            from down in Grid(0, 0.6, 400)
            from rate in Grid(1, 3.5, 400)
            let share = down + ((1 - down) * Math.Exp(-rate))
            let log = Math.Log(down) + (5 * Math.Log(1 - down)) - (0.5 * rate) + (quiet * Math.Log(share))
                + ((calls.Length - quiet) * (Math.Log(1 - down) - rate)) + (total * Math.Log(rate))
            select (log, new[] { down, down * down, rate, rate * rate, share, share * share }));

        var section = await SectionAsync("Helpline");
        Check(section, "down", moments[0], moments[1]);
        Check(section, "rate", moments[2], moments[3]);
        Check(section, "quiet days", moments[4], moments[5]);
        var observed = ((double)quiet / calls.Length).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"Observed share of quiet days: {observed}", section);
    }

    private static async Task<string[]> SectionAsync(string model)
    {
        var lines = await SampleProgram.OutputAsync("Rethinking.cs");
        var start = Array.FindIndex(lines, line => line.StartsWith(model + ",", StringComparison.Ordinal));
        Assert.True(start >= 0);
        return [.. lines[start..].Take(1), .. lines[(start + 1)..].TakeWhile(line => !line.EndsWith(" divergences", StringComparison.Ordinal))];
    }

    private static void Check(string[] section, string name, double mean, double square) =>
        CheckEstimate(section, name, mean, Sd(mean, square));

    // Five standard errors for 400 independent draws make a quarter of the standard deviation.
    private static void CheckEstimate(string[] section, string name, double mean, double sd)
    {
        var line = section.Single(line => line.StartsWith(name + "  ", StringComparison.Ordinal));
        var fields = line[name.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(mean, SampleEstimate.Number(fields[0]), sd / 4);
        Assert.Equal(sd, SampleEstimate.Number(fields[1]), sd / 4);
    }

    private static double Sd(double mean, double square) => Math.Sqrt(square - (mean * mean));

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));

    private static double Dot(double[] x, double[] y) => x.Zip(y, (a, b) => a * b).Sum();

    // Leave out constants, which cancel.
    private static double LogNormal(double x, double mean, double sd) => -(x - mean) * (x - mean) / (2 * sd * sd);

    private static double LogBinomial(int successes, int trials, double logOdds) =>
        (successes * logOdds) - (trials * Math.Log(1 + Math.Exp(logOdds)));

    private static IEnumerable<double> Grid(double from, double to, int cells) =>
        Enumerable.Range(0, cells).Select(i => from + ((i + 0.5) * (to - from) / cells));

    private static double LogSum(IEnumerable<double> logs)
    {
        double[] values = [.. logs];
        var largest = values.Max();
        return largest + Math.Log(values.Sum(value => Math.Exp(value - largest)));
    }

    private static double[] Average(IEnumerable<(double Log, double[] Values)> nodes)
    {
        var all = nodes.ToArray();
        var total = LogSum(all.Select(node => node.Log));
        var means = new double[all[0].Values.Length];
        foreach (var (log, values) in all)
        {
            var weight = Math.Exp(log - total);
            for (var j = 0; j < means.Length; j++)
            {
                means[j] += weight * values[j];
            }
        }

        return means;
    }

    /// <summary>Inverts a 3 by 3 positive definite matrix by elimination and multiplies the inverse by a vector.</summary>
    private static (double[] Solution, double[][] Inverse, double LogDeterminant) Solve(double[][] matrix, double[] right)
    {
        double[][] a = [.. matrix.Select(row => row.ToArray())];
        double[][] inverse = [[1, 0, 0], [0, 1, 0], [0, 0, 1]];
        var logDeterminant = 0.0;
        for (var pivot = 0; pivot < 3; pivot++)
        {
            var scale = a[pivot][pivot];
            logDeterminant += Math.Log(scale);
            for (var k = 0; k < 3; k++)
            {
                a[pivot][k] /= scale;
                inverse[pivot][k] /= scale;
            }

            for (var row = 0; row < 3; row++)
            {
                var factor = a[row][pivot];
                for (var k = 0; k < 3 && row != pivot; k++)
                {
                    a[row][k] -= factor * a[pivot][k];
                    inverse[row][k] -= factor * inverse[pivot][k];
                }
            }
        }

        double[] solution = [.. Enumerable.Range(0, 3).Select(row => Enumerable.Range(0, 3).Sum(k => inverse[row][k] * right[k]))];
        return (solution, inverse, logDeterminant);
    }
}
