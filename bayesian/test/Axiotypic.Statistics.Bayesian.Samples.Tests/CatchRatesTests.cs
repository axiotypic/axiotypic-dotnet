// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class CatchRatesTests
{
    // The margins allow 4.5 standard errors at an effective sample size of 1,000, and half a unit in the last printed
    // digit. The programs keep 8,000 draws.
    private const double Size = 1000;
    private const double Errors = 4.5;

    [Fact]
    public async Task BothLanguagesMatchTheIntegratedResults()
    {
        var lines = await SampleProgram.OutputAsync("CatchRates.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("CatchRates.fsx"));
        Assert.StartsWith("Refused: Expected positive finite exposure", lines[0], StringComparison.Ordinal);
        Assert.Contains("Every check passed: True", lines);
        Assert.Contains("Every check passed: True gamma, True equal rates", lines);
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "count_mixtures.json");
        var reference = JsonElement.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var logNormal = reference.GetProperty("logNormal");

        var estimates = new SampleTable(lines, "Quantity");
        var beta = logNormal.GetProperty("betaInYears");
        CheckMoments("Intercept", beta[0]);
        CheckMoments("Age", beta[1]);
        CheckMoments("Age squared", beta[2]);
        CheckMoments("SD of the effects", logNormal.GetProperty("sd"));

        // A new angler varies more than the angler with effect zero, and has a wider interval than the average.
        var rates = new SampleTable(lines, "Rate");
        Assert.True(Width("One new angler") > 2 * Width("Average over new anglers"));
        Assert.True(Width("One new angler") > 2 * Width("Angler with effect zero"));
        Assert.True(rates.Number("Average over new anglers", "Median") > rates.Number("Angler with effect zero", "Median"));

        var counts = new SampleTable(lines, "Prediction");
        CheckChances("Angler 19", logNormal, "known");
        CheckChances("New angler, log-normal", logNormal, "new");
        CheckChances("New angler, gamma", reference.GetProperty("gamma"), "new");
        CheckChances("New angler, equal rates", reference.GetProperty("equal"), "new");

        // The ranking warns that it cannot rely on the third score, so compare only the first two with exact values.
        var scores = new SampleTable(lines, "Model");
        Assert.Equal(["gamma", "log-normal", "equal rates"], scores.Labels);
        Assert.Equal(reference.GetProperty("gamma").GetProperty("elpd").GetDouble(), scores.Number("gamma", "ELPD"), 0.3);
        Assert.Equal(logNormal.GetProperty("elpd").GetDouble(), scores.Number("log-normal", "ELPD"), 0.3);
        Assert.Equal("0", scores["log-normal", "Warnings"]);
        Assert.Equal("1", scores["equal rates", "Warnings"]);

        double Width(string label) => rates.Number(label, "95%") - rates.Number(label, "5%");

        void CheckMoments(string label, JsonElement moments)
        {
            var (mean, deviation) = (moments[0].GetDouble(), moments[1].GetDouble());
            Assert.Equal(mean, estimates.Number(label, "Mean"), (Errors * deviation / Math.Sqrt(Size)) + 0.000005);
            Assert.Equal(deviation, estimates.Number(label, "SD"), 0.15 * deviation);
        }

        void CheckChances(string label, JsonElement law, string angler)
        {
            Check("P(none)", law.GetProperty($"{angler}None").GetDouble());
            Check("P(20 or more)", law.GetProperty($"{angler}Many").GetDouble());

            void Check(string heading, double chance) =>
                Assert.Equal(chance, counts.Number(label, heading), (Errors * Math.Sqrt(chance * (1 - chance) / Size)) + 0.0005);
        }
    }
}
