// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Compares the calibration sample with answers that use no code from the sample or the libraries.</summary>
/// <remarks>ReferenceValues/README.md gives each limit and the reason for it.</remarks>
public sealed class CalibrationTests
{
    private const int MinimumEss = 1600;
    private static readonly string[] s_priors = ["StandardDeviation", "VarianceWithTerm", "VarianceWithoutTerm"];

    // Each program fits about 1,970 models. A busy machine without SIMD can need several minutes.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task BothLanguagesPrintTheSameChecks() =>
        Assert.Equal(await SampleProgram.OutputAsync("Calibration.cs", s_limit), await SampleProgram.OutputAsync("Calibration.fsx", s_limit));

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task SupplierProbabilitiesMatchExactFractions()
    {
        var section = await SectionAsync("Which supplier sent the box?");
        Assert.Contains("Fit with seed 826001: sampling check passed", section);
        var table = new SampleTable(section, "Supplier");
        var exact = Suppliers();
        Assert.Equal(["A", "B", "C"], table.Labels);
        for (var i = 0; i < 3; i++)
        {
            var label = table.Labels.ElementAt(i);
            Assert.Equal(exact[i], table.Number(label, "Exact"), 0.000051);
            CheckFit(table, label, "Fit", exact[i], Math.Sqrt(exact[i] * (1 - exact[i])) / 8);

            // An analysis that returned the prior would fail for the first two suppliers.
            Assert.True(i == 2 || Math.Abs(table.Number(label, "Before") - exact[i]) > 2 * table.Number(label, "Limit"));
        }
    }

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData("First box", 8, 22)]
    [InlineData("Second box as an update", 12, 28)]
    [InlineData("Both boxes together", 12, 28)]
    public async Task RatesMatchTheConjugatePosterior(string label, int faulty, int sound)
    {
        var section = await SectionAsync("How often does supplier B send a faulty part?");
        Assert.Contains("Fit with seed 826002: sampling check passed", section);
        Assert.Contains("Fit with seed 826004: sampling check passed", section);
        double total = faulty + sound;
        var mean = faulty / total;
        var sd = Math.Sqrt(faulty * sound / (total * total * (total + 1)));
        var table = new SampleTable(section, "Data");
        Assert.Equal(mean, table.Number(label, "Exact mean"), 0.000051);
        Assert.Equal(sd, table.Number(label, "Exact SD"), 0.000051);
        CheckFit(table, label, "Mean", mean, sd / 8);
        CheckFit(table, label, "SD", sd, sd / 8);
        Assert.True(table.Number(label, "ESS") >= MinimumEss);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task OnlyTheChangeOfVariablesKeepsTheAnswer()
    {
        var section = await SectionAsync("What changes when the prior moves to the variance?");
        for (var seed = 826005; seed <= 826010; seed++)
        {
            Assert.Contains($"Fit with seed {seed}: sampling check passed", section);
        }

        // Labels repeat, once for each number of readings, so read the rows in order.
        var rows = new SampleTable(section, "Prior on").Rows;
        Assert.Equal([.. s_priors, .. s_priors], rows.Select(row => row["Prior on"]));
        for (var i = 0; i < rows.Count; i++)
        {
            var readings = i < 3 ? 4 : 40;
            var (mean, sd) = Noise(readings, readings, omitTerm: i % 3 == 2);
            Assert.Equal(readings, Number(rows[i], "Readings"));
            Assert.Equal(mean, Number(rows[i], "Exact"), 0.000051);
            Assert.Equal(mean, Number(rows[i], "Fit"), (sd / 8) + 0.000051);
            Assert.Equal("True", rows[i]["Within"]);
            Assert.True(Number(rows[i], "ESS") >= MinimumEss);
        }

        // With four readings the two answers are further apart than both limits together, so no fit can satisfy both.
        Assert.True(Number(rows[2], "Exact") - Number(rows[1], "Exact") > Number(rows[1], "Limit") + Number(rows[2], "Limit"));
    }

    // SciPy 1.18.1 gives the coverage. The average errors follow by hand: 0.8 × 3 − 3 and 0.8 × 5.5 − 3.
    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData("Recovery with a correct gauge", 926000, -0.6, 0.8571108327)]
    [InlineData("Stress with a gauge that reads 2.5 too high", 1126000, 1.4, 0.5352939706)]
    public async Task AverageErrorAndCoverageMatchTheNormalPosterior(string heading, int seed, double bias, double coverage)
    {
        const double Sampling = 0.0158114, Datasets = 200;
        var section = await SectionAsync(heading);
        Assert.Contains(section, line => line.Contains($"Data seeds are {seed} plus ten times", StringComparison.Ordinal));
        CheckAttempts(section, "one model", 200, 10);
        var table = new SampleTable(section, "Measure");
        Assert.Equal(bias, table.Number("Bias", "Exact, all data"));
        Assert.Equal(coverage, table.Number("Coverage", "Exact, all data"), 0.000051);
        CheckFit(table, "Bias", "Fits", bias, 5 * 0.8 / Math.Sqrt(Datasets));
        CheckFit(table, "Width", "Fits", 2 * 1.6448536270 * Math.Sqrt(0.8), 3 * Sampling);
        CheckFit(table, "Coverage", "Fits", coverage, 5 * Math.Sqrt(coverage * (1 - coverage) / Datasets));
        Assert.Equal(table.Number("Bias", "Exact, same data"), table.Number("Bias", "Fits"), Sampling + 0.0001);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task RanksRevealOnlyTheMissingTerm()
    {
        // SciPy 1.18.1 gives these binomial quantiles for 500 datasets and a tail of 0.001 / 60.
        const int Lower = 65, Upper = 139;
        var section = await SectionAsync("Simulation-based calibration of the noise");
        Assert.Contains($"Each rank count should be from {Lower} to {Upper}.", section);
        foreach (var prior in s_priors)
        {
            CheckAttempts(section, prior, 500, 50);
        }

        var rows = new SampleTable(section, "Prior on").Rows;
        Assert.Equal(6, rows.Count);
        foreach (var row in rows)
        {
            var counts = Enumerable.Range(0, 5).Select(rank => Number(row, $"Rank {rank}")).ToArray();
            Assert.Equal(500, counts.Sum());
            var inside = counts.All(n => n is >= Lower and <= Upper);
            Assert.Equal(inside ? "inside" : "outside", row["Limits"]);

            // The plan promised to detect the missing term in the ranks of the noise. It made no promise for the likelihood.
            if (row["Prior on"] != "VarianceWithoutTerm" || row["Quantity"] == "Noise")
            {
                Assert.Equal(row["Prior on"] != "VarianceWithoutTerm", inside);
            }
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task EveryDatasetWithoutAPosteriorStaysInTheReportAsAFailure()
    {
        var section = await SectionAsync("Stress with a gauge that rounds");
        Assert.Contains("Chance that every reading is zero: 0.2172", section);
        const string Prefix = "Datasets with every reading zero: ";
        var zero = Assert.Single(section, line => line.StartsWith(Prefix, StringComparison.Ordinal))[Prefix.Length..].Split(' ');

        // The central 99.9% range of a binomial count with 32 trials and probability 0.2172, from SciPy 1.18.1.
        Assert.InRange(zero.Length, 1, 15);
        foreach (var prior in new[] { "FlatLogVariance", "StandardDeviation" })
        {
            // Four zeros have an infinite likelihood at zero noise, whatever the prior. Allow three false alarms.
            var failed = CheckAttempts(section, prior, 32, zero.Length + 3);
            Assert.All(zero, dataset => Assert.Contains(dataset, failed));
            Assert.Contains($"No average is reported. Of the {failed.Length} failed fits, {zero.Length} have only zero readings and so no posterior.", section);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(9)]
    public void TheIntegralGivesTheClosedFormForFourReadings(double squares)
    {
        // With the term, the mean variance is a ratio of modified Bessel functions of half-integer order.
        var (mean, sd) = Noise(4, squares, omitTerm: false);
        Assert.Equal(squares / (Math.Sqrt(squares) + 1), (mean * mean) + (sd * sd), 1e-10);
    }

    private static async Task<string[]> SectionAsync(string heading) =>
        SampleTable.Section(await SampleProgram.OutputAsync("Calibration.cs", s_limit), heading);

    private static void CheckFit(SampleTable table, string label, string column, double exact, double limit)
    {
        Assert.Equal(limit, table.Number(label, "Limit"), 0.000051);
        Assert.Equal(exact, table.Number(label, column), limit + 0.000051);
        Assert.Equal("True", table[label, "Within"]);
    }

    // Every attempt is in the denominator, and the table of problems accounts for every failure.
    private static string[] CheckAttempts(string[] section, string label, int attempts, int mostFailures)
    {
        var start = Array.FindIndex(section, line => line.StartsWith($"Fits with {label}: ", StringComparison.Ordinal));
        var words = section[start][$"Fits with {label}: ".Length..].Split(' ');
        Assert.Equal(attempts, int.Parse(words[0], CultureInfo.InvariantCulture));
        Assert.Equal("0", words[2]);
        var failures = int.Parse(words[4], CultureInfo.InvariantCulture);
        Assert.InRange(failures, 0, mostFailures);
        if (failures == 0)
        {
            return [];
        }

        // The table follows a blank line and ends at the next one.
        var rows = new SampleTable([.. section.Skip(start + 2).TakeWhile(line => line.Length > 0), ""], "Fits").Rows;
        Assert.Equal(failures, rows.Sum(row => Number(row, "Fits")));
        string[] datasets = [.. rows.SelectMany(row => row["Datasets"].Split(' '))];
        Assert.Equal(failures, datasets.Distinct(StringComparer.Ordinal).Count());
        return datasets;
    }

    private static double Number(IReadOnlyDictionary<string, string> row, string column) =>
        double.Parse(row[column], CultureInfo.InvariantCulture);

    // Multiply the prior shares 6 : 3 : 1 by the chance of three faulty parts in ten, using whole numbers only.
    private static double[] Suppliers()
    {
        (int Share, int Faulty, int Sound)[] suppliers = [(6, 2, 18), (3, 5, 15), (1, 10, 10)];
        var common = suppliers.Aggregate(BigInteger.One, (product, x) => product * Rising(x.Faulty + x.Sound, 10));
        BigInteger[] weights = [.. suppliers.Select(x =>
            x.Share * Rising(x.Faulty, 3) * Rising(x.Sound, 7) * (common / Rising(x.Faulty + x.Sound, 10)))];
        var total = weights.Aggregate(BigInteger.Add);
        return [.. weights.Select(weight => (double)weight / (double)total)];

        static BigInteger Rising(int start, int count) =>
            Enumerable.Range(start, count).Aggregate(BigInteger.One, (product, factor) => product * factor);
    }

    // Integrate over the logarithm of the noise. The sample integrates over the noise itself.
    private static (double Mean, double Sd) Noise(int readings, double squares, bool omitTerm)
    {
        double Moment(int power) => Integrate(
            u => Math.Exp(((power + 1 + (omitTerm ? 1 : 0) - readings) * u) - (Math.Exp(2 * u) / 2) - (squares * Math.Exp(-2 * u) / 2)), -5, 3);
        var mass = Moment(0);
        var mean = Moment(1) / mass;
        return (mean, Math.Sqrt((Moment(2) / mass) - (mean * mean)));
    }

    private static double Integrate(Func<double, double> f, double lower, double upper)
    {
        const int Cells = 20000;
        var width = (upper - lower) / Cells;
        return width * Enumerable.Range(0, Cells).Sum(i => f(lower + ((i + 0.5) * width)));
    }
}
