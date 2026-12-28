// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Numerics.Samples;

/// <summary>Check both languages with the analytical results and R tolerances of the original F# examples.</summary>
[Trait("Tier", "Functional")]
public sealed class RegressionSampleTests
{
    private const double RTolerance = 1e-9;

    [Fact]
    public async Task GaussianLineAccountsForTheKnownOffsets()
    {
        var lines = await BothLanguagesAsync("GaussianRegression");
        const double Tolerance = 1e-12;
        Assert.Equal(3, Value(lines, "Intercept"), Tolerance);
        Assert.Equal(1.5, Value(lines, "Slope"), Tolerance);
        Assert.Equal(0.75, Value(lines, "Slope variance"), Tolerance);
        Assert.Equal(Math.Sqrt(3), Value(lines, "Slope t"), Tolerance);
        Assert.Equal(3, Value(lines, "Wald F"), Tolerance);
        Assert.Equal(3, Value(lines, "Nested F"), Tolerance);
        Assert.Equal(6, Value(lines, "Mean at x = 2"), Tolerance);
        var interval = Fields(lines, "50% prediction interval");
        Assert.Equal(6 - Math.Sqrt(5), Number(interval[0]), Tolerance);
        Assert.Equal(6 + Math.Sqrt(5), Number(interval[1]), Tolerance);
        Assert.Equal(3, Value(lines, "Partial F"), Tolerance);
        Assert.Contains("Residual permutations 6 failed 0", lines);
        Assert.Contains("Exact True, extreme 72 of 720, p 0.1", lines);
    }

    [Fact]
    public async Task GroupedLogisticFitsAgreeWithR()
    {
        var lines = await BothLanguagesAsync("LogisticRegression");
        CheckThreeFits(lines);
        var reference = Reference("binomial");
        Assert.Contains("Full and reduced ranks 6 4", lines);
        Assert.Equal(reference.GetProperty("deviance").GetDouble(), Value(lines, "Deviance"), RTolerance);
        Assert.Equal(reference.GetProperty("wald").GetProperty("statistic").GetDouble(), Value(lines, "Wald statistic"), RTolerance);
        Assert.Equal(reference.GetProperty("likelihoodRatio").GetProperty("pValue").GetDouble(), Value(lines, "Likelihood ratio p"), RTolerance);
        Assert.Equal(0.7, Value(lines, "Probability for B at 12"), RTolerance);
        var coefficients = reference.GetProperty("coefficients");
        var difference = coefficients[2].GetDouble() + (2 * coefficients[4].GetDouble());
        Assert.Equal(difference, Value(lines, "Log odds ratio B to A at 12"), RTolerance);
    }

    [Fact]
    public async Task PoissonFitsAccountForExposureAndReportFailedRefits()
    {
        var lines = await BothLanguagesAsync("PoissonRegression");
        CheckThreeFits(lines[..^2]);
        var reference = Reference("poisson");
        var ratio = reference.GetProperty("likelihoodRatio").GetProperty("statistic").GetDouble();
        Assert.Equal(reference.GetProperty("deviance").GetDouble(), Value(lines, "Deviance"), RTolerance);
        Assert.Equal(reference.GetProperty("score").GetProperty("statistic").GetDouble(), Value(lines, "Score statistic"), RTolerance);
        Assert.Equal(ratio, Value(lines, "Likelihood ratio"), RTolerance);
        Assert.Equal(reference.GetProperty("fittedValues")[7].GetDouble(), Value(lines, "Last fitted count"), RTolerance);
        Assert.Equal(reference.GetProperty("leverage")[7].GetDouble(), Value(lines, "Last leverage"), RTolerance);
        Assert.Equal(ratio, Value(lines, "Bootstrap statistic"), RTolerance);
        var runs = Fields(lines, "Bootstrap runs");
        Assert.Equal("32", runs[0]);
        var expected = runs[2] == "0" ? (Number(runs[4]) + 1) / 33 : double.NaN;
        Assert.Equal(expected, Number(runs[6]), RTolerance);

        var pairs = Fields(lines, "Pairs runs");
        Assert.Equal("64", pairs[0]);
        Assert.True(Number(pairs[2]) > 0);
        var sparse = Fields(lines, "Log rate ratio");
        Assert.Equal(reference.GetProperty("coefficients")[2].GetDouble(), Number(sparse[0]), RTolerance);
        Assert.True(double.IsNaN(Number(sparse[^1])));

        var estimate = Value(lines, "Equal exposure log rate ratio");
        Assert.Equal(Math.Log(52.0 / 30), estimate, RTolerance);
        var interval = Fields(lines, "95% pairs interval");
        Assert.True(Number(interval[0]) < estimate && estimate < Number(interval[1]));
    }

    [Fact]
    public async Task StandardErrorsChangeTheIntervalForTheSameSlope()
    {
        var lines = await BothLanguagesAsync("StandardErrors");

        // The centered sums of products and squares are 186.5 and 82.5. The 95% t intervals
        // use eight degrees of freedom for the ten rows and four for the five schools.
        Check(lines[1], "Usual", 0.217760536, 8, 2.306004135);
        Check(lines[2], "HC3", 0.279899103, 8, 2.306004135);
        Check(lines[3], "Groups", 0.273099240, 4, 2.776445105);

        static void Check(string line, string method, double error, int degrees, double critical)
        {
            const double Slope = 186.5 / 82.5;
            const double Tolerance = 0.0000005;
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(method, fields[0]);
            Assert.Equal(Slope, Number(fields[1]), Tolerance);
            Assert.Equal(error, Number(fields[2]), Tolerance);
            Assert.Equal(degrees, Number(fields[3]));
            Assert.Equal(Slope - (critical * error), Number(fields[4]), Tolerance);
            Assert.Equal(Slope + (critical * error), Number(fields[5]), Tolerance);
        }
    }

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
    }

    private static void CheckThreeFits(string[] lines)
    {
        var size = lines.Length / 3;
        Assert.Equal("Builder", lines[0]);
        Assert.Equal("Series", lines[size]);
        Assert.Equal("Frame", lines[2 * size]);
        Assert.Equal(lines[1..size], lines[(size + 1)..(2 * size)]);
        Assert.Equal(lines[1..size], lines[((2 * size) + 1)..]);
    }

    private static JsonElement Reference(string name)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "linear_models.json"));
        using var data = JsonDocument.Parse(file);
        return data.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("name").GetString() == name).Clone();
    }

    private static string[] Fields(string[] lines, string label) =>
        lines.First(line => line.StartsWith(label + " ", StringComparison.Ordinal))[(label.Length + 1)..].Split(' ');

    private static double Value(string[] lines, string label) => Number(Fields(lines, label)[0]);

    private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);
}
