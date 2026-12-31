// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class LaunchRiskTests
{
    // The limit in standard errors for a program with many results, and half a unit in the last of three digits.
    private const double Errors = 5;
    private const double Rounding = 0.0005;
    private static readonly string[] s_links = ["logit", "probit", "cloglog"];

    [Fact]
    public async Task BothLanguagesMatchTheIntegratedResults()
    {
        var lines = await SampleProgram.OutputAsync("LaunchRisk.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("LaunchRisk.fsx"));
        Assert.Equal("Refused: Evidence requires proper built-in priors and no custom log factors.", lines[0]);
        Assert.Contains("Every check passed: True", lines);
        Assert.Contains("Every refit passed its checks: True", lines);
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "flight_sensitivity.json");
        var reference = JsonElement.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var links = reference.GetProperty("links").EnumerateArray().ToDictionary(item => item.GetProperty("name").GetString()!);
        var logit = links["logit"];

        var slopes = Table("Mean slope per °F, three ways", "Link");
        var evidence = Table("Evidence for each link", "Link");
        foreach (var link in s_links)
        {
            var expected = links[link].GetProperty("slope").GetDouble();
            Assert.Equal(expected, slopes.Number(link, "Grid"), 0.00005);
            Assert.Equal(expected, slopes.Number(link, "Sampler"), (Errors * slopes.Number(link, "Sampler error")) + Rounding);
            Assert.Equal(expected, slopes.Number(link, "Weighted draws"), (Errors * slopes.Number(link, "Weighted error")) + Rounding);
            expected = 1e6 * links[link].GetProperty("evidence").GetDouble();
            Assert.Equal(expected, evidence.Number(link, "Grid"), Rounding);
            Assert.Equal(expected, evidence.Number(link, "Prior draws"), (Errors * evidence.Number(link, "Prior error")) + Rounding);
            Assert.Equal(expected, evidence.Number(link, "Weighted draws"), (Errors * evidence.Number(link, "Weighted error")) + Rounding);
            Assert.InRange(evidence.Number(link, "Weighted error") / expected, 0, 0.005);
        }

        // Equal prior chances turn a ratio r into r / (1 + r).
        var ratio = Evidence("cloglog") / Evidence("logit");
        Assert.Equal(ratio / (1 + ratio), SampleTable.Value(lines, "Chance of cloglog against logit, if both start at 0.5: "), 0.006);

        // Launch 21 is row 17 by temperature. Launches 2 and 11 are identical, and the reference has them in rows 12 and 13.
        var deletions = Table("Leave out one flight", "Launch");
        Assert.Equal(8, deletions.Rows.Count);
        Assert.Equal(["21", "2", "11"], deletions.Labels.Take(3));
        foreach (var (launch, row) in new[] { ("21", 17), ("2", 12), ("11", 13) })
        {
            Assert.Equal(Item(logit, "deletionFullToDeleted", row), deletions.Number(launch, "All to rest"), Rounding);
            Assert.Equal(Item(logit, "deletionDeletedToFull", row), deletions.Number(launch, "Rest to all"), Rounding);
            Assert.Equal(Item(logit, "deletionPredictedFullToDeleted", row), deletions.Number(launch, "Predictions"), Rounding);
            Assert.Equal(Evidence("logit") / Item(logit, "deletionEvidence", row), deletions.Number(launch, "Chance from the rest"), Rounding);
            var change = Item(logit, "deletionSlope", row) - logit.GetProperty("slope").GetDouble();
            Assert.Equal(change, deletions.Number(launch, "Change in slope"), (Errors * deletions.Number(launch, "Its error")) + Rounding);
        }

        var fits = Table("Launch 21 from two fits", "Divergence");
        foreach (var name in fits.Labels)
        {
            Assert.Equal(deletions.Number("21", name), fits.Number(name, "Grid"));
            Assert.Equal(fits.Number(name, "Grid"), fits.Number(name, "Fits"), (Errors * fits.Number(name, "Its error")) + Rounding);
        }

        var ratios = Table("Ratios of evidence without one flight", "Left out");
        Assert.Equal(["None", .. deletions.Labels.Select(launch => $"Launch {launch}")], ratios.Labels);
        CheckRatios("None", link => Evidence(link));
        CheckRatios("Launch 21", link => Item(links[link], "deletionEvidence", 17));

        var priors = Table("Leave out a part of the prior", "Prior");
        foreach (var (label, name) in new[] { ("Only the chance at 55 °F", "without 75"), ("Only the chance at 75 °F", "without 55"), ("Neither, a flat prior", "flat") })
        {
            var expected = reference.GetProperty("priors").EnumerateArray().Single(item => item.GetProperty("name").GetString() == $"logit, {name}");
            Assert.Equal("yes", priors[label, "Passed"]);
            Assert.Equal(expected.GetProperty("slope").GetDouble(), priors.Number(label, "Slope"), (Errors * priors.Number(label, "Its error")) + (2 * Rounding));
            Assert.Equal(expected.GetProperty("predictedStatedToThis").GetDouble(), priors.Number(label, "Predictions"), 0.03);
        }

        var shares = Table("Would the prior expect data like these?", "Simulated launches");
        double[] counts = [.. logit.GetProperty("priorEvents").EnumerateArray().Select(item => item.GetDouble())];
        CheckShare("No likelier than the real launches", logit.GetProperty("unlikelyData").GetDouble());
        CheckShare("7 or fewer launches with trouble", counts[..8].Sum());
        CheckShare("7 or more launches with trouble", counts[7..].Sum());

        // The ranking is a predictive score. The two symmetric links are too close to order.
        Assert.Equal("cloglog", Table("How well does each link predict one launch from the others?", "Model").Labels.First());

        SampleTable Table(string heading, string column) => new(SampleTable.Section(lines, heading), column);

        double Evidence(string link) => links[link].GetProperty("evidence").GetDouble();

        static double Item(JsonElement link, string name, int row) => link.GetProperty(name)[row].GetDouble();

        void CheckRatios(string label, Func<string, double> value)
        {
            Assert.Equal(value("probit") / value("logit"), ratios.Number(label, "Probit / logit"), Rounding);
            Assert.Equal(value("cloglog") / value("logit"), ratios.Number(label, "Cloglog / logit"), Rounding);
            Assert.Equal(value("cloglog") / value("probit"), ratios.Number(label, "Cloglog / probit"), Rounding);
        }

        // The program draws 2000 sets of launches.
        void CheckShare(string label, double chance) =>
            Assert.Equal(chance, shares.Number(label, "Share"), (Errors * Math.Sqrt(chance * (1 - chance) / 2000)) + Rounding);
    }
}
