// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Checks both QuickStarts against NetMC and numerical integration.</summary>
/// <remarks>ReferenceValues/README.md says where the reference and the bounds come from.</remarks>
[Trait("Tier", "Functional")]
public sealed class QuickStartTests
{
    private const string CSharp = "QuickStart.cs";
    private const string FSharp = "QuickStart.fsx";
    private static readonly string[] s_statistics = ["mean", "sd", "5%", "95%"];

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task EstimatesAgreeWithNetMC(string sample)
    {
        var page = await PrintedPage.ReadAsync(sample);
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "quickstart.json"));
        var reference = await JsonSerializer.DeserializeAsync<Row[]>(
            file, JsonSerializerOptions.Web, TestContext.Current.CancellationToken);
        Assert.NotNull(reference);
        Assert.Equal(19, reference.Length);

        foreach (var row in reference)
        {
            var printed = Numbers(page, row.Name);
            for (var i = 0; i < s_statistics.Length; i++)
            {
                var bound = 5 * row.Error[i] * Math.Sqrt(1 + (1 / 200.0));
                Assert.True(Math.Abs(printed[i] - row.Average[i]) <= bound,
                    $"{row.Name}, {s_statistics[i]}: {printed[i]} is not within {bound:F4} of {row.Average[i]}.");
            }

            if (row.Name != "newRate")
            {
                Assert.True(page.Number(row.Name, "rhat") is > 0 and < 1.05, $"{row.Name}: rank-normalized R-hat");
                Assert.True(double.IsFinite(page.Number(row.Name, "ess bulk")) && page.Number(row.Name, "ess bulk") > 0);
                Assert.True(double.IsFinite(page.Number(row.Name, "ess tail")) && page.Number(row.Name, "ess tail") > 0);
            }
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task RatesAndPredictiveEventsAgreeWithQuadrature(string sample)
    {
        var page = await PrintedPage.ReadAsync(sample);
        var zero = Numbers(page, "zeroRate");
        var fresh = Numbers(page, "newRate");
        var population = Numbers(page, "populationRate");
        // These three predictions come from an update. None has rank diagnostics.
        foreach (var row in new[] { "zeroRate", "newRate", "populationRate" })
        {
            Assert.All(["rhat", "ess bulk", "ess tail"], column => Assert.Equal("-", page.Text(row, column)));
            Assert.True(double.IsFinite(page.Number(row, "mcse")) && page.Number(row, "mcse") > 0);
        }

        Assert.Equal(0.442, zero[0], 0.016);
        Assert.Equal(0.448, population[0], 0.016);
        Assert.Equal(0.448, fresh[0], 0.017);
        Assert.True(fresh[2] < population[2] && population[2] < population[3] && population[3] < fresh[3]);
        var line = Assert.Single(page.Lines, line => line.StartsWith("The probability is ", StringComparison.Ordinal)).Split(' ');
        Assert.Equal(0.188, SampleEstimate.Number(line[3]), 0.019);
        Assert.Equal(0.035, SampleEstimate.Number(line[7]), 0.012);
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task PopulationAveragesWeightTheGroupsByTheirTrials(string sample)
    {
        var page = await PrintedPage.ReadAsync(sample);
        int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
        var plan = Numbers(page, "planRate");
        var shared = Numbers(page, "oneGroupRate");
        Check("studyRate", [.. trials.Select((n, group) => (n / 296.0, $"rate[{group}]"))]);
        Check("planRate", [(0.3, "rate[2]"), (0.2, "rate[4]"), (0.5, "populationRate")]);
        Check("oneGroupRate", [(0.3, "rate[2]"), (0.2, "rate[4]"), (0.5, "newRate")]);
        CheckCount("planRate", "planCount");
        CheckCount("oneGroupRate", "oneGroupCount");

        // With the same fitted cells, sharing one new effect adds uncertainty about that group.
        Assert.True(shared[1] > plan[1]);
        Assert.True(shared[2] < plan[2] && shared[3] > plan[3]);
        Assert.Contains("100 of the 200 planned trials are in groups that the model did not fit.", page.Lines);

        // The mean, standard deviation and both quantiles scale by the number of trials. Allow for rounding.
        void CheckCount(string rate, string count)
        {
            foreach (var column in s_statistics)
            {
                Assert.Equal(200 * page.Number(rate, column), page.Number(count, column),
                    (200 * page.Rounding(rate, column)) + page.Rounding(count, column) + 1e-9);
            }
        }

        // All rows use the same draws, so the mean of an average is the average of the means. The other tests compare
        // those means with NetMC and quadrature. Allow for rounding. ReferencePopulationTests checks the unrounded means.
        void Check(string average, (double Share, string Name)[] cells)
        {
            var rounding = page.Rounding(average, "mean") + cells.Sum(cell => cell.Share * page.Rounding(cell.Name, "mean"));
            Assert.Equal(cells.Sum(cell => cell.Share * page.Number(cell.Name, "mean")), page.Number(average, "mean"), rounding + 1e-9);

            // Averaging within each draw lets errors in different groups offset each other. Averaging the standard
            // deviations of the groups would not.
            var row = Numbers(page, average);
            Assert.True(row[1] < cells.Sum(cell => cell.Share * page.Number(cell.Name, "sd")));
            Assert.True(row[2] < row[0] && row[0] < row[3]);
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task CellCountsAndDrawWeightsDoDifferentJobs(string sample)
    {
        // ReferenceValues/README.md works these out by hand.
        var page = await PrintedPage.ReadAsync(sample);
        Assert.Contains("Cell counts 1 and 3 give averages of 0.6500 and 0.3500 in two draws.", page.Lines);
        Assert.Contains("Across the draws, equal weights give 0.5000. Weights 3 and 1 give 0.5750.", page.Lines);
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task SavedDrawsGiveTheSameAnswers(string sample) =>
        Assert.Contains("Same answers from the saved file: True", (await PrintedPage.ReadAsync(sample)).Lines);

    [Fact]
    public async Task BothLanguagesPrintTheSame() =>
        Assert.Equal(await SampleProgram.OutputAsync(CSharp), await SampleProgram.OutputAsync(FSharp));

    private static double[] Numbers(PrintedPage page, string name) =>
        Array.ConvertAll(s_statistics, column => page.Number(name, column));

    /// <summary>The mean, standard deviation, 5% and 95% quantiles, averaged over runs, and their spread between runs.</summary>
    private sealed record Row(string Name, double[] Average, double[] Error);
}
