// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Checks both QuickStarts against NetMC and numerical integration.</summary>
/// <remarks>ReferenceValues/README.md says where the reference and the bounds come from.</remarks>
[Trait("Tier", "Functional")]
public sealed class QuickStartTests
{
    private const string CSharp = "QuickStart.cs";
    private const string FSharp = "QuickStart.fsx";

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task EstimatesAgreeWithNetMC(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "quickstart.json"));
        var reference = await JsonSerializer.DeserializeAsync<Row[]>(
            file, JsonSerializerOptions.Web, TestContext.Current.CancellationToken);
        Assert.NotNull(reference);
        Assert.Equal(19, reference.Length);

        var table = new SampleTable(lines, "Variable");
        string[] statistics = ["Mean", "SD", "5%", "95%"];
        foreach (var row in reference)
        {
            for (var i = 0; i < statistics.Length; i++)
            {
                var printed = table.Number(row.Name, statistics[i]);
                var bound = 5 * row.Error[i] * Math.Sqrt(1 + (1 / 200.0));
                Assert.True(Math.Abs(printed - row.Average[i]) <= bound,
                    $"{row.Name}, {statistics[i]}: {printed} is not within {bound:F4} of {row.Average[i]}.");
            }

            if (row.Name != "newRate")
            {
                var rhat = table.Number(row.Name, "R-hat");
                var bulk = table.Number(row.Name, "Bulk ESS");
                var tail = table.Number(row.Name, "Tail ESS");
                Assert.True(rhat is > 0 and < 1.05, $"{row.Name}: rank-normalized R-hat {rhat}");
                Assert.True(double.IsFinite(bulk) && bulk > 0, $"{row.Name}: bulk ESS {bulk}");
                Assert.True(double.IsFinite(tail) && tail > 0, $"{row.Name}: tail ESS {tail}");
            }
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task RatesAndPredictiveEventsAgreeWithQuadrature(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        var table = new SampleTable(lines, "Variable");
        // These three predictions come from an update. None has rank diagnostics.
        foreach (var row in new[] { "zeroRate", "newRate", "populationRate" })
        {
            Assert.True(double.IsNaN(table.Number(row, "R-hat")));
            Assert.True(double.IsNaN(table.Number(row, "Bulk ESS")));
            Assert.True(double.IsNaN(table.Number(row, "Tail ESS")));
            var ess = table.Number(row, "Mean ESS");
            Assert.True(double.IsFinite(ess) && ess > 0);
        }

        Assert.Equal(0.442, table.Number("zeroRate", "Mean"), 0.016);
        Assert.Equal(0.448, table.Number("populationRate", "Mean"), 0.016);
        Assert.Equal(0.448, table.Number("newRate", "Mean"), 0.017);
        Assert.True(table.Number("newRate", "5%") < table.Number("populationRate", "5%"));
        Assert.True(table.Number("populationRate", "5%") < table.Number("populationRate", "95%"));
        Assert.True(table.Number("populationRate", "95%") < table.Number("newRate", "95%"));

        var events = new SampleTable(lines, "Stage");
        Assert.Equal(0.188, events.Number("Prior", "Probability"), 0.019);
        Assert.Equal(0.035, events.Number("Posterior", "Probability"), 0.012);
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task PopulationAveragesWeightTheGroupsByTheirTrials(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
        var table = new SampleTable(lines, "Variable");
        Check("studyRate", [.. trials.Select((n, group) => (n / 296.0, $"rate[{group}]"))]);
        Check("planRate", [(0.3, "rate[2]"), (0.2, "rate[4]"), (0.5, "populationRate")]);
        Check("oneGroupRate", [(0.3, "rate[2]"), (0.2, "rate[4]"), (0.5, "newRate")]);
        CheckCount("planRate", "planCount");
        CheckCount("oneGroupRate", "oneGroupCount");

        // With the same fitted cells, sharing one new effect adds uncertainty about that group.
        Assert.True(table.Number("oneGroupRate", "SD") > table.Number("planRate", "SD"));
        Assert.True(table.Number("oneGroupRate", "5%") < table.Number("planRate", "5%"));
        Assert.True(table.Number("oneGroupRate", "95%") > table.Number("planRate", "95%"));
        Assert.Contains("100 of the 200 planned trials are in groups that the model did not fit", lines);

        // The mean, standard deviation and both quantiles scale by the number of trials. Allow for rounding.
        void CheckCount(string rate, string count)
        {
            foreach (var column in new[] { "Mean", "SD", "5%", "95%" })
            {
                Assert.Equal(200 * table.Number(rate, column), table.Number(count, column), (200 * 0.00005) + 0.00005 + 1e-9);
            }
        }

        // All rows use the same draws, so the mean of an average is the average of the means. The other tests compare
        // those means with NetMC and quadrature. Each printed number is rounded by at most 0.00005.
        void Check(string average, (double Share, string Name)[] cells)
        {
            var mean = table.Number(average, "Mean");
            Assert.Equal(cells.Sum(cell => cell.Share * table.Number(cell.Name, "Mean")), mean, 0.0001 + 1e-9);

            // Averaging within each draw lets errors in different groups offset each other. Averaging the standard
            // deviations of the groups would not.
            Assert.True(table.Number(average, "SD") < cells.Sum(cell => cell.Share * table.Number(cell.Name, "SD")));
            Assert.True(table.Number(average, "5%") < mean && mean < table.Number(average, "95%"));
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task CellCountsAndDrawWeightsDoDifferentJobs(string sample)
    {
        // ReferenceValues/README.md works these out by hand.
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Contains("Cell counts 1 and 3 give 0.6500 in the first draw and 0.3500 in the second.", lines);
        Assert.Contains("Equal draw weights give 0.5000. Weights of 3 and 1 give 0.5750.", lines);
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task SavedDrawsGiveTheSameAnswers(string sample) =>
        Assert.Equal("Same answers from the saved file: True", (await SampleProgram.OutputAsync(sample))[^1]);

    [Fact]
    public async Task BothLanguagesPrintTheSame()
    {
        var lines = await SampleProgram.OutputAsync(CSharp);
        Assert.Contains("90% shortest interval", lines);
        Assert.Equal("-", new SampleTable(lines, "name")["allOrNone", "rank R-hat"]);
        Assert.Equal(lines, await SampleProgram.OutputAsync(FSharp));
    }

    /// <summary>The mean, standard deviation, 5% and 95% quantiles, averaged over runs, and their spread between runs.</summary>
    private sealed record Row(string Name, double[] Average, double[] Error);
}
