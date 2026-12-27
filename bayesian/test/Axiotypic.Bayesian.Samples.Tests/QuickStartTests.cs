// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Checks both QuickStarts against NetMC and numerical integration.</summary>
/// <remarks>ReferenceValues/README.md says where the reference and the bounds come from.</remarks>
[Trait("Tier", "Functional")]
public sealed class QuickStartTests
{
    private const string CSharp = "Axiotypic.Bayesian.Samples.QuickStart";
    private const string FSharp = "Axiotypic.Bayesian.Samples.QuickStart.FSharp";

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

        foreach (var row in reference)
        {
            var printed = Numbers(lines, row.Name);
            for (var i = 0; i < 4; i++)
            {
                var bound = 5 * row.Error[i] * Math.Sqrt(1 + (1 / 200.0));
                Assert.True(Math.Abs(printed[i] - row.Average[i]) <= bound,
                    $"{row.Name}, column {i + 1}: {printed[i]} is not within {bound:F4} of {row.Average[i]}.");
            }

            if (row.Name != "newRate")
            {
                Assert.True(printed[4] is > 0 and < 1.05, $"{row.Name}: rank-normalized R-hat {printed[4]}");
                Assert.True(double.IsFinite(printed[5]) && printed[5] > 0, $"{row.Name}: bulk ESS {printed[5]}");
                Assert.True(double.IsFinite(printed[6]) && printed[6] > 0, $"{row.Name}: tail ESS {printed[6]}");
            }
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task RatesAndPredictiveEventsAgreeWithQuadrature(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        var zero = Numbers(lines, "zeroRate");
        var fresh = Numbers(lines, "newRate");
        var population = Numbers(lines, "populationRate");
        // These three predictions come from an update. None has rank diagnostics.
        foreach (var row in new[] { zero, fresh, population })
        {
            Assert.Equal(8, row.Length);
            Assert.All(row[4..7], value => Assert.True(double.IsNaN(value)));
            Assert.True(double.IsFinite(row[7]) && row[7] > 0);
        }

        Assert.Equal(0.442, zero[0], 0.016);
        Assert.Equal(0.448, population[0], 0.016);
        Assert.Equal(0.448, fresh[0], 0.017);
        Assert.True(fresh[2] < population[2] && population[2] < population[3] && population[3] < fresh[3]);
        Assert.Equal(0.188, Assert.Single(Numbers(lines, "prior")), 0.019);
        Assert.Equal(0.035, Assert.Single(Numbers(lines, "posterior")), 0.012);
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
        Assert.EndsWith("rank-normalized R-hat  bulk ESS  tail ESS  mean ESS", lines[0], StringComparison.Ordinal);
        Assert.Equal(lines, await SampleProgram.OutputAsync(FSharp));
    }

    private static double[] Numbers(string[] lines, string name)
    {
        var line = Assert.Single(lines, line => line.StartsWith(name + " ", StringComparison.Ordinal));
        return [.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(text => double.Parse(text, CultureInfo.InvariantCulture))];
    }

    /// <summary>The mean, standard deviation, 5% and 95% quantiles, averaged over runs, and their spread between runs.</summary>
    private sealed record Row(string Name, double[] Average, double[] Error);
}
