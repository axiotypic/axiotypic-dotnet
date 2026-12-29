// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class MarginalizationTests
{
    [Fact]
    public async Task BothLanguagesRecoverTheChangeYearAndRates()
    {
        var lines = await RunBoth("ChangeYear", "0 divergences, highest R-hat ");
        var rates = new SampleTable(lines, "Period");

        // The model tests integrate out both rates over all 111 years. Use the same bounds here.
        Assert.Equal(3.087042, rates.Number("Before", "Mean rate"), 0.05);
        Assert.Equal(0.931733, rates.Number("After", "Mean rate"), 0.025);
        Assert.Equal(1890.784099, SampleTable.Value(lines, "Mean change year: "), 0.18);
        Assert.Equal(2.440555, SampleTable.Value(lines, "Standard deviation in years: "), 0.20);

        var leaders = new SampleTable(lines, "Year");
        Assert.Equal(5, leaders.Labels.Count());
        Assert.Equal(["1892", "1890", "1891"], leaders.Labels.Take(3));
        Assert.Equal(0.220803, leaders.Number("1892", "Probability"), 0.012);
        // The missing count for 1890 leaves the same observed split for 1890 and 1891.
        Assert.Equal(0.170341, leaders.Number("1890", "Probability"), 0.012);
        Assert.Equal(leaders["1890", "Probability"], leaders["1891", "Probability"]);
    }

    [Fact]
    public async Task BothLanguagesRecoverTheInstrumentProbabilities()
    {
        var lines = await RunBoth("NormalMixture", "0 divergences, R-hat ");
        // Enumerating all eight assignments and integrating the uniform mixing fraction gives
        // the probabilities below. See ReferenceValues/README.md for the calculation and bounds.
        Assert.Equal(0.516152, SampleTable.Value(lines, "Mean precise fraction: "), 0.04);
        var table = new SampleTable(lines, "Reading");
        CheckReading("0.1", 0.788739, 0.04);
        CheckReading("-0.2", 0.786837, 0.04);
        CheckReading("4.0", 0.005183, 0.002);

        void CheckReading(string reading, double expected, double tolerance)
        {
            var precise = table.Number(reading, "Precise");
            Assert.Equal(expected, precise, tolerance);
            Assert.Equal(1, precise + table.Number(reading, "Coarse"), 1e-6);
        }
    }

    private static async Task<string[]> RunBoth(string name, string diagnostic)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        Assert.InRange(SampleTable.Value(lines, diagnostic), 0.95, 1.05);
        return lines;
    }
}
