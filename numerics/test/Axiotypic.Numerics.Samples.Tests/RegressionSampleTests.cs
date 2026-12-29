// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Numerics.Samples;

/// <summary>
/// Checks both languages at the digits that they show. The tests of the library compare the same results with their
/// references at strict tolerances.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class RegressionSampleTests
{
    [Fact]
    public async Task GaussianLineAccountsForTheKnownOffsets()
    {
        var lines = await BothLanguagesAsync("GaussianRegression");
        Assert.Equal(["Intercept", "3", Digits(Math.Sqrt(0.5))], Row(lines, "Intercept")[..3]);
        Assert.Equal(["x", "1.5", Digits(Math.Sqrt(0.75)), Digits(Math.Sqrt(3))], Row(lines, "x")[..4]);
        Assert.Equal(["t", Digits(Math.Sqrt(3))], Row(lines, "t"));
        Assert.Equal(["Wald F", "3"], Row(lines, "Wald F"));
        Assert.Equal(["Nested F", "3"], Row(lines, "Nested F"));
        Assert.Equal(["Partial F", "3"], Row(lines, "Partial F"));
        Assert.Contains("Permutation test. FreedmanLane. Tried every order.", lines);
        Assert.Contains(lines, line => line.StartsWith("Enumerated p-value:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.EndsWith(" of 6.", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("Failed repeats", StringComparison.Ordinal));
        Assert.Contains(Text($"The mean is 6.00. The 50% prediction interval is {6 - Math.Sqrt(5):F2} to {6 + Math.Sqrt(5):F2}."), lines);
        Assert.Contains("Permutation test. ExchangeableResponses. Tried every order.", lines);
        Assert.Contains(lines, line => line.EndsWith("At least as extreme: 72 of 720.", StringComparison.Ordinal));
        Assert.Contains("Exact p-value: 0.1.", lines);
    }

    [Fact]
    public async Task GroupedLogisticFitsAgreeWithR()
    {
        var lines = await BothLanguagesAsync("LogisticRegression");
        var reference = Reference("binomial");
        var coefficients = CheckCoefficients(lines, reference, "Intercept", "age", "group[B]", "group[C]", "age:group[B]", "age:group[C]");
        Assert.Contains("The full model has 6 coefficients. With one slope for every group, it has 4.", lines);
        CheckThreeModels(lines,
            reference.GetProperty("deviance"),
            reference.GetProperty("wald").GetProperty("statistic"),
            reference.GetProperty("likelihoodRatio").GetProperty("pValue"));
        var difference = coefficients[2] + (2 * coefficients[4]);
        Assert.Contains(Text($"Group B has a fitted probability of 0.700. Its log odds are {difference:F3} above those of group A."), lines);
    }

    [Fact]
    public async Task PoissonFitsAccountForExposureAndReportFailedRefits()
    {
        var lines = await BothLanguagesAsync("PoissonRegression");
        var reference = Reference("poisson");
        var coefficients = CheckCoefficients([.. lines.TakeWhile(line => !line.StartsWith("Pairs bootstrap.", StringComparison.Ordinal))],
            reference, "Intercept", "x", "g");
        var ratio = reference.GetProperty("likelihoodRatio").GetProperty("statistic");
        CheckThreeModels(lines,
            reference.GetProperty("deviance"),
            reference.GetProperty("score").GetProperty("statistic"),
            ratio,
            reference.GetProperty("fittedValues")[7],
            reference.GetProperty("leverage")[7]);

        Assert.Contains("Parametric bootstrap. Seed: 173.", lines);
        var runs = Numbers(lines, @"^Statistic: (\S+)\. At least as extreme: (\d+) of 32\.$");
        Assert.Equal(ratio.GetDouble(), Number(runs[0]), 3);
        var lower = (Number(runs[1]) + 1) / 33;
        if (lines.Any(line => line.StartsWith("Warning: Failed repeats:", StringComparison.Ordinal)))
        {
            var bounds = Numbers(lines, @"^Warning: Failed repeats: (\d+)\. Possible p-values range from (\S+) to (\S+)\.$");
            Assert.Equal(lower, Number(bounds[1]));
            Assert.Equal((Number(runs[1]) + Number(bounds[0]) + 1) / 33, Number(bounds[2]));
        }
        else
        {
            Assert.Contains(Text($"Estimated p-value: {lower}."), lines);
        }

        Assert.Contains("Pairs bootstrap. Repeats: 64. Seed: 173.", lines);
        Assert.True(Number(Numbers(lines, @"^Warning: Failed bootstrap refits: (\d+)\. Standard errors and limits are unavailable\.$")[0]) > 0);
        var sparse = Row([.. lines.SkipWhile(line => !line.StartsWith("Pairs bootstrap.", StringComparison.Ordinal))], "g");
        Assert.Equal(["g", Digits(coefficients[2]), "unavailable", "unavailable", "unavailable"], sparse);

        var estimate = Math.Log(52.0 / 30);
        var interval = Row(lines, "treated");
        Assert.Equal(Digits(estimate), interval[1]);
        Assert.True(Number(interval[3]) < estimate && estimate < Number(interval[4]));
        Assert.Contains("Method: Percentile. Confidence level: 0.95.", lines);
    }

    [Fact]
    public async Task StandardErrorsChangeTheIntervalForTheSameSlope()
    {
        var lines = await BothLanguagesAsync("StandardErrors");

        // The centered sums of products and squares are 186.5 and 82.5. The 95% t intervals
        // use eight degrees of freedom for the ten rows and four for the five schools.
        Check("Usual", 0.217760536, 8, 2.306004135);
        Check("HC3", 0.279899103, 8, 2.306004135);
        Check("Groups", 0.273099240, 4, 2.776445105);

        void Check(string method, double error, int degrees, double critical)
        {
            const double Slope = 186.5 / 82.5;
            Assert.Equal(
                [method, Digits(Slope), Digits(error), Digits(degrees), Digits(Slope - (critical * error)), Digits(Slope + (critical * error))],
                Row(lines, method));
        }
    }

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
    }

    /// <summary>Checks the estimates and standard errors of the printed fit, and returns the estimates of the reference.</summary>
    private static double[] CheckCoefficients(string[] lines, JsonElement reference, params string[] terms)
    {
        double[] coefficients = [.. reference.GetProperty("coefficients").EnumerateArray().Select(value => value.GetDouble())];
        Assert.Equal(terms.Length, coefficients.Length);
        for (var i = 0; i < terms.Length; i++)
        {
            var error = Math.Sqrt(reference.GetProperty("covariance")[i][i].GetDouble());
            Assert.Equal([terms[i], Digits(coefficients[i]), Digits(error)], Row(lines, terms[i])[..3]);
        }

        return coefficients;
    }

    private static void CheckThreeModels(string[] lines, params JsonElement[] expected)
    {
        string[] cells = [.. expected.Select(value => Digits(value.GetDouble()))];
        foreach (var model in new[] { "Builder", "Series", "Frame" })
        {
            Assert.Equal([model, .. cells], Row(lines, model));
        }
    }

    private static JsonElement Reference(string name)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "linear_models.json"));
        using var data = JsonDocument.Parse(file);
        return data.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("name").GetString() == name).Clone();
    }

    /// <summary>The cells of the one row of a table that starts with this label.</summary>
    private static string[] Row(string[] lines, string label) =>
        lines.Select(line => line.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Single(cells => cells.Length > 1 && cells[0] == label);

    /// <summary>The values that a pattern finds in the one line that it matches.</summary>
    private static string[] Numbers(string[] lines, string pattern)
    {
        var match = lines.Select(line => Regex.Match(line, pattern)).Single(match => match.Success);
        return [.. match.Groups.Values.Skip(1).Select(group => group.Value)];
    }

    /// <summary>A number at the six significant digits that a table shows.</summary>
    private static string Digits(double value) => value.ToString("G6", CultureInfo.InvariantCulture);

    private static string Text(FormattableString text) => FormattableString.Invariant(text);

    private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);
}
