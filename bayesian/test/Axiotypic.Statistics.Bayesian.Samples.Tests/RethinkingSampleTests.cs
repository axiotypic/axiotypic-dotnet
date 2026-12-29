// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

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
    public async Task TheLegsGiveAPreciseSumOfTwoUncertainSlopes()
    {
        var rng = new Philox(61);
        double[] height = [.. Enumerable.Range(0, 100).Select(_ => new NormalDistribution(10, 2).Sample(rng))];
        double[] leg = [.. height.Select(h => h * (0.4 + (0.1 * rng.NextDouble())))];
        double[] left = [.. leg.Select(length => length + new NormalDistribution(0, 0.02).Sample(rng))];
        double[] right = [.. leg.Select(length => length + new NormalDistribution(0, 0.02).Sample(rng))];

        // Use coefficients for the sum and half the difference of the legs, so that the three are nearly uncorrelated.
        // Their priors are independent: bl + br has variance 200, and so has bl - br.
        double[][] columns =
        [
            [.. height.Select(_ => 1.0)],
            [.. left.Zip(right, (l, r) => (l + r) / 2)],
            [.. left.Zip(right, (l, r) => (l - r) / 2)],
        ];
        double[] priorMean = [10, 4, 0];
        double[] priorVariance = [10000, 200, 200];
        double[] residual = [.. height.Select((h, i) => h - columns.Zip(priorMean, (c, m) => c[i] * m).Sum())];

        // Given sigma, the coefficients are normal. Integrate over sigma alone.
        const double Step = 0.0005;
        var nodes = Enumerable.Range(0, 3000).Select(i => (i + 0.5) * Step).Where(sigma => sigma > 0.3).Select(sigma =>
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
            var log = -sigma - (height.Length * Math.Log(sigma)) - (Dot(residual, residual) / (2 * sigma * sigma))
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

        var section = await SectionAsync("m6.1");
        Check(section, "sigma", moments[0], moments[1]);
        Check(section, "bl + br", moments[2], moments[3]);
        Check(section, "bl", moments[4], moments[5]);
        Assert.True(Sd(moments[4], moments[5]) > 10 * Sd(moments[2], moments[3]));
    }

    [Fact]
    public async Task TheGapInAdmissionsDisappearsWithinDepartments()
    {
        int[] admitted = [240, 64, 90, 88, 18, 80];
        int[] applied = [400, 100, 200, 200, 100, 400];

        // With gender alone, each log odds has its own integral.
        var overall = await SectionAsync("m11.7");
        double[] Alone(int gender)
        {
            var yes = admitted.Where((_, row) => row % 2 == gender).Sum();
            var all = applied.Where((_, row) => row % 2 == gender).Sum();
            return Average(Grid(-4, 4, 4000).Select(a => (LogBinomial(yes, all, a) + LogNormal(a, 0, 1.5), new[] { a, a * a })));
        }

        var (male, female) = (Alone(0), Alone(1));
        Check(overall, "a[male]", male[0], male[1]);
        Check(overall, "a[female]", female[0], female[1]);
        CheckEstimate(overall, "male - female", male[0] - female[0],
            Math.Sqrt(Math.Pow(Sd(male[0], male[1]), 2) + Math.Pow(Sd(female[0], female[1]), 2)));

        // Given both genders, the departments are independent. Shift each integral by the male log odds.
        double[] effects = [.. Grid(-8, 8, 800)];
        var within = Average(
            from a in Grid(-6, 6, 120)
            from gap in Grid(-1, 1, 100)
            let log = LogNormal(a, 0, 1.5) + LogNormal(a - gap, 0, 1.5) + Enumerable.Range(0, 3).Sum(d =>
                LogSum(effects.Select(delta => LogNormal(delta, 0, 1.5)
                    + LogBinomial(admitted[2 * d], applied[2 * d], a + delta)
                    + LogBinomial(admitted[(2 * d) + 1], applied[(2 * d) + 1], a - gap + delta))))
            select (log, new[] { gap, gap * gap, a, a * a }));
        var section = await SectionAsync("m11.8");
        Check(section, "male - female", within[0], within[1]);
        Check(section, "a[male]", within[2], within[3]);
        Assert.True(male[0] - female[0] > 0.5);
        Assert.InRange(within[0], -0.2, 0.2);
    }

    [Fact]
    public async Task PartialPoolingReducesTheErrorInSmallPonds()
    {
        var rng = new Philox(133);
        int[] sizes = [5, 10, 25, 35];
        int[] tadpoles = [.. sizes.SelectMany(size => Enumerable.Repeat(size, 15))];
        double[] truth = [.. tadpoles.Select(_ => Logistic(new NormalDistribution(1.5, 1.5).Sample(rng)))];
        int[] survived = [.. tadpoles.Zip(truth, (n, p) => Enumerable.Range(0, n).Select(_ => rng.NextDouble()).Count(u => u < p))];

        // Given the mean and the standard deviation, the ponds are independent. Ponds with equal counts share an integral.
        var kinds = tadpoles.Zip(survived).Distinct().ToArray();
        double[] logOdds = [.. Grid(-8, 12, 300)];
        var nodes =
            from mean in Grid(0.3, 3.3, 40)
            from sd in Grid(0.4, 2.8, 40)
            let parts = kinds.ToDictionary(kind => kind, kind =>
            {
                double[] terms = [.. logOdds.Select(a => LogBinomial(kind.Second, kind.First, a) + LogNormal(a, mean, sd) - Math.Log(sd))];
                var total = LogSum(terms);
                return (total, p: terms.Select((term, i) => Math.Exp(term - total) * Logistic(logOdds[i])).Sum());
            })
            let ponds = tadpoles.Zip(survived, (n, s) => parts[(n, s)]).ToArray()
            select (LogNormal(mean, 0, 1.5) - sd + ponds.Sum(pond => pond.total),
                (double[])[mean, mean * mean, sd, sd * sd, .. ponds.Select(pond => pond.p)]);
        var moments = Average(nodes);

        var section = await SectionAsync("m13.3");
        Check(section, "a_bar", moments[0], moments[1]);
        Check(section, "sigma", moments[2], moments[3]);
        foreach (var size in sizes)
        {
            int[] ponds = [.. Enumerable.Range(0, tadpoles.Length).Where(i => tadpoles[i] == size)];
            var raw = ponds.Average(i => Math.Abs(((double)survived[i] / size) - truth[i]));
            var partial = ponds.Average(i => Math.Abs(moments[4 + i] - truth[i]));
            var words = section.Single(line => line.StartsWith($"Mean error in ponds of {size}:", StringComparison.Ordinal)).Split(' ');
            Assert.Equal(raw, SampleEstimate.Number(words[6]), 0.0006);
            Assert.Equal(partial, SampleEstimate.Number(words[11]), 0.01);
            Assert.True(size > 5 || raw - partial > 0.03);
        }
    }

    [Fact]
    public async Task TheMonksModelSeparatesTheTwoKindsOfZero()
    {
        var rng = new Philox(123);
        int[] y = [.. Enumerable.Range(0, 365).Select(_ => rng.NextDouble() < 0.2 ? 0 : new PoissonDistribution(1).Sample(rng))];
        var zeros = y.Count(count => count == 0);
        var total = y.Sum();
        var moments = Average(
            from ap in Grid(-8, 2, 500)
            from al in Grid(-0.6, 0.7, 260)
            let drink = Logistic(ap)
            let rate = Math.Exp(al)
            let share = drink + ((1 - drink) * Math.Exp(-rate))
            let log = LogNormal(ap, -1.5, 1) + LogNormal(al, 1, 0.5) + (zeros * Math.Log(share))
                + ((y.Length - zeros) * (Math.Log(1 - drink) - rate)) + (total * al)
            select (log, new[] { drink, drink * drink, rate, rate * rate, share, share * share }));

        var section = await SectionAsync("m12.3");
        Check(section, "drink", moments[0], moments[1]);
        Check(section, "rate", moments[2], moments[3]);
        Check(section, "zeros", moments[4], moments[5]);
        Assert.Contains($"Observed share of zeros: {((double)zeros / y.Length).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}", section);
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
