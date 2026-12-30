// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Compares the growth sample with sums over a grid that use neither its code nor the model library.</summary>
/// <remarks>ReferenceValues/README.md gives each limit and the reason for it.</remarks>
public sealed class GrowthDiscrepancyTests
{
    private const int Datasets = 20;
    private const double Rounding = 0.0051;
    private static readonly string[] s_models = ["No gap", "Larger gap", "Smaller gap"];
    private static readonly string[] s_quantities =
        ["Final height", "Midpoint", "Time scale", "Noise", "Day 10", "Day 22", "Day 34", "Day 46", "Day 58", "Day 65", "Day 75", "Day 90"];

    private static readonly string[] s_tables = ["Settings", "Heights between the readings", "Heights after the last reading"];

    // Each program takes about 45 seconds alone on four cores. A busy machine without SIMD can need several minutes.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    // The answers by model, dataset and quantity. Dataset 0 is the one that the sample shows in full.
    private static readonly Lazy<GrowthReference.Answer[][][]> s_exact = new(() =>
    {
        double[][] readings = [.. Enumerable.Range(0, Datasets + 1).Select(Readings)];
        return [.. GrowthReference.Integrate(readings, [1], GrowthReference.Grid.WithoutGap),
            .. GrowthReference.Integrate(readings, [5, 1.5], GrowthReference.Grid.WithGap)];
    });

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task BothLanguagesPrintTheSameChecks() =>
        Assert.Equal(await SampleProgram.OutputAsync("GrowthDiscrepancy.cs", s_limit), await SampleProgram.OutputAsync("GrowthDiscrepancy.fsx", s_limit));

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task OneDatasetMatchesTheGrid()
    {
        var section = await SectionAsync("One dataset");
        var rows = Rows(section);
        for (var m = 0; m < s_models.Length; m++)
        {
            Assert.True(CheckAttempts(section, s_models[m], attempts: 1, mostFailures: 0) >= 1600);
            for (var q = 0; q < s_quantities.Length; q++)
            {
                var (row, exact) = (rows[(s_models[m], s_quantities[q])], s_exact.Value[m][0][q]);
                Assert.Equal(GrowthReference.Truth[q], Number(row, "Truth"), Rounding);
                Assert.Equal(exact.Mean, Number(row, "Mean"), (exact.Sd / 8) + Rounding);
                Assert.True(AcceptsSd(Number(row, "SD"), exact));
                Assert.True(AcceptsCount(row["Contains truth"] == "True" ? 1 : 0, [exact], 1600));
            }
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task TwentyDatasetsMatchTheGrid()
    {
        var section = await SectionAsync("20 more datasets");
        var rows = Rows(section);
        for (var m = 0; m < s_models.Length; m++)
        {
            CheckAttempts(section, s_models[m], Datasets, mostFailures: m == 1 ? 4 : 2);
            for (var q = 0; q < s_quantities.Length; q++)
            {
                var row = rows[(s_models[m], s_quantities[q])];
                GrowthReference.Answer[] exact = [.. s_exact.Value[m].Skip(1).Select(answers => answers[q])];
                var sd = exact.Average(answer => answer.Sd);
                var limit = 5 * sd / Math.Sqrt(400 * Datasets);
                Assert.Equal(GrowthReference.Truth[q], Number(row, "Truth"), Rounding);
                Assert.Equal(exact.Average(answer => answer.Mean), Number(row, "Average mean"), limit + Rounding);
                Assert.Equal(sd, Number(row, "Average SD"), (1.5 * limit) + Rounding);
                Assert.True(AcceptsCount((int)Number(row, "Contain truth"), exact, 400), $"{s_models[m]}, {s_quantities[q]}");
            }
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void TheLimitsRejectASizeUsedAsAVariance()
    {
        // The library takes the variance of the gap. Passing its size instead gives an interval that is far too narrow.
        var wrong = GrowthReference.Integrate([Readings(0)], [5], GrowthReference.Grid.WithGap, squareSize: false)[0][0][0];
        var exact = s_exact.Value[1][0][0];
        Assert.True(AcceptsSd(exact.Sd, exact));
        Assert.False(AcceptsSd(wrong.Sd, exact));
    }

    // With the larger gap, the final height and the midpoint are each missed in some datasets. The README relies on that.
    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData(0)]
    [InlineData(1)]
    public void TheLimitsRejectAnIntervalThatAlwaysContainsTheTruth(int quantity)
    {
        GrowthReference.Answer[] exact = [.. s_exact.Value[1].Skip(1).Select(answers => answers[quantity])];
        Assert.True(AcceptsCount(exact.Count(answer => answer.Below is > 0.05 and < 0.95), exact, 400));
        Assert.False(AcceptsCount(Datasets, exact, 400));
    }

    [Fact]
    public void TheGridUsesTheDensityFromSciPy()
    {
        // SciPy 1.18.1 gives this from the covariance of all 32 readings, with the final height already averaged out.
        double[] readings = [.. Enumerable.Range(0, 32).Select(i => 100 / (1 + Math.Exp((30 - (4 * (i / 2))) / 8.0)))];
        Assert.Equal(-63.90131461068787, GrowthReference.LogDensity(readings, 29, 9, 2.2, 4, 17), 1e-9);
    }

    // The true height on each day plus normal noise with a standard deviation of two centimeters.
    private static double[] Readings(int dataset)
    {
        var random = new Philox(2_826_000 + (10 * (ulong)dataset));
        return [.. Enumerable.Range(0, 32).Select(i =>
        {
            var radius = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()));
            return GrowthReference.Height(4 * (i / 2)) + (2 * radius * Math.Cos(2 * Math.PI * random.NextDouble()));
        })];
    }

    private static bool AcceptsSd(double sd, GrowthReference.Answer exact) =>
        Math.Abs(sd - exact.Sd) <= (1.5 * exact.Sd / 8) + Rounding;

    // A 90% interval contains the truth if more than 5% of the draws are on each side. Independent draws would put a binomial
    // number of them there. Each dataset then has its own chance to count, and the chances give the distribution of the total.
    private static bool AcceptsCount(int count, GrowthReference.Answer[] exact, int ess)
    {
        double[] total = [1];
        foreach (var answer in exact)
        {
            var chance = 1 - Binomial(ess / 20, ess, Math.Clamp(Math.Min(answer.Below, 1 - answer.Below), 0, 0.5));
            total = [.. Enumerable.Range(0, total.Length + 1).Select(n =>
                (n < total.Length ? total[n] * (1 - chance) : 0) + (n > 0 ? total[n - 1] * chance : 0))];
        }

        // The two tables have 72 counts with two tails each. Together they have a chance of 0.001 of any false alarm.
        const double Tail = 0.001 / 144;
        return total.Take(count + 1).Sum() > Tail && total.Skip(count).Sum() > Tail;
    }

    // The chance of at most this many successes.
    private static double Binomial(int most, int trials, double probability)
    {
        var term = Math.Pow(1 - probability, trials);
        var sum = term;
        for (var k = 1; k <= most; k++)
        {
            term *= (trials - k + 1) * probability / (k * (1 - probability));
            sum += term;
        }

        return sum;
    }

    private static async Task<string[]> SectionAsync(string heading) =>
        SampleTable.Section(await SampleProgram.OutputAsync("GrowthDiscrepancy.cs", s_limit), heading);

    // Three tables, each with every model. The tests look up every row, so a missing one fails.
    private static Dictionary<(string Model, string Quantity), IReadOnlyDictionary<string, string>> Rows(string[] section) =>
        s_tables.SelectMany(heading => new SampleTable(SampleTable.Section(section, heading, '-'), "Model").Rows)
            .ToDictionary(row => (row["Model"], row["Quantity"]));

    // Every attempt is in the denominator. Returns the lowest effective sample size.
    private static double CheckAttempts(string[] section, string model, int attempts, int mostFailures)
    {
        var line = Assert.Single(section, line => line.StartsWith($"{model}: ", StringComparison.Ordinal));
        var words = line[$"{model}: ".Length..].Split(' ');
        Assert.Equal($"{attempts} attempted, 0 stopped,", string.Join(' ', words[..4]));
        Assert.InRange(int.Parse(words[4], CultureInfo.InvariantCulture), 0, mostFailures);
        return double.Parse(words[^1], CultureInfo.InvariantCulture);
    }

    private static double Number(IReadOnlyDictionary<string, string> row, string column) =>
        double.Parse(row[column], CultureInfo.InvariantCulture);
}
