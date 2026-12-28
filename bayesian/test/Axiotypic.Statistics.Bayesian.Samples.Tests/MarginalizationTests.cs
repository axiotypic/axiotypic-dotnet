// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class MarginalizationTests
{
    [Fact]
    public async Task BothLanguagesRecoverTheChangeYearAndRates()
    {
        var lines = await RunBoth("ChangeYear");
        var rates = Fields(lines[1]);
        var year = Fields(lines[2]);

        // The model tests integrate out both rates over all 111 years. Use the same bounds here.
        Assert.Equal(3.087042, SampleEstimate.Number(rates[3]), 0.05);
        Assert.Equal(0.931733, SampleEstimate.Number(rates[5]), 0.025);
        Assert.Equal(1890.784099, SampleEstimate.Number(year[3]), 0.18);
        Assert.Equal(2.440555, SampleEstimate.Number(year[5]), 0.20);

        var leaders = lines.Skip(4).Where(line => !string.IsNullOrWhiteSpace(line)).Select(Fields).ToArray();
        Assert.Equal(5, leaders.Length);
        Assert.Equal("1892", leaders[0][0]);
        Assert.Equal(0.220803, SampleEstimate.Number(leaders[0][1]), 0.012);
        // The missing count for 1890 leaves the same observed split for 1890 and 1891.
        Assert.Equal("1890", leaders[1][0]);
        Assert.Equal("1891", leaders[2][0]);
        Assert.Equal(0.170341, SampleEstimate.Number(leaders[1][1]), 0.012);
        Assert.Equal(leaders[1][1], leaders[2][1]);
    }

    [Fact]
    public async Task BothLanguagesRecoverTheInstrumentProbabilities()
    {
        var lines = await RunBoth("NormalMixture");
        // Enumerating all eight assignments and integrating the uniform mixing fraction gives
        // the probabilities below. See ReferenceValues/README.md for the calculation and bounds.
        Assert.Equal(0.516152, SampleEstimate.Number(Fields(lines[1])[^1]), 0.04);
        CheckReading(lines[3], 0.1, 0.788739, 0.04);
        CheckReading(lines[4], -0.2, 0.786837, 0.04);
        CheckReading(lines[5], 4, 0.005183, 0.002);
    }

    private static void CheckReading(string line, double reading, double expected, double tolerance)
    {
        var fields = Fields(line);
        Assert.Equal(reading, SampleEstimate.Number(fields[0]));
        var precise = SampleEstimate.Number(fields[1]);
        Assert.Equal(expected, precise, tolerance);
        Assert.Equal(1, precise + SampleEstimate.Number(fields[2]), 1e-6);
    }

    private static async Task<string[]> RunBoth(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        Assert.StartsWith("0 divergences", lines[0], StringComparison.Ordinal);
        Assert.InRange(SampleEstimate.Number(Fields(lines[0])[^1]), 0.95, 1.05);
        return lines;
    }

    private static string[] Fields(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
