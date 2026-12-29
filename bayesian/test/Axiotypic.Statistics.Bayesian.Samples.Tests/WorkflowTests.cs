// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Check the two experiments separately against the references and bounds in ReferenceValues/README.md.</summary>
[Trait("Tier", "Functional")]
public sealed class WorkflowTests
{
    [Fact]
    public async Task BothLanguagesReportTheSameAttemptsAndComparisons() =>
        Assert.Equal(await SampleProgram.OutputAsync("Workflow.cs"), await SampleProgram.OutputAsync("Workflow.fsx"));

    [Theory]
    [InlineData("Workflow.cs", false)]
    [InlineData("Workflow.cs", true)]
    [InlineData("Workflow.fsx", false)]
    [InlineData("Workflow.fsx", true)]
    public async Task OnlyTheLabelsChangeWhichCandidatePredictsBetter(string sample, bool balanced)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        var table = SampleTable.Section(lines, balanced ? "balanced" : "original");
        Assert.Equal(balanced ? 0 : 4.4, SampleTable.Value(table, "Observed gap: "));
        Assert.Contains(balanced ? "A batches: 01 03 05 07 09 12 14 16 18 20" : "A batches: 01 02 03 04 05 06 07 08 09 10", table);

        var common = SampleTable.Section(table, "common (baseline)", '-');
        var varying = SampleTable.Section(table, "varying (candidate)", '-');
        var separate = SampleTable.Section(table, "separate (candidate)", '-');
        var pilot = SampleTable.Section(table, "separate (pilot)", '-');
        var diagnostics = new SampleTable(pilot, "Model");
        Assert.Equal("40", diagnostics["separate", "Seed"]);
        Assert.True(diagnostics.Number("separate", "Depth hits") > 0, "The depth-one pilot should hit the depth limit.");
        Assert.Contains(pilot, line => line.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Equal(["Prior"], new SampleTable(pilot, "Stage").Labels);
        Assert.Contains("Posterior predictions and scores are unavailable.", pilot);
        Assert.DoesNotContain(pilot, line => line.StartsWith("LOO ELPD:", StringComparison.Ordinal));

        CheckFit(common, "common", "10", WorkflowReferenceTests.Common, 0.30);
        Assert.Contains(common, line => line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal));
        Assert.InRange(SampleTable.Value(common, "Common rate mean MCSE: "), 0.000001, 0.002);
        Assert.Contains("Tolerance 0.002 met.", common);
        if (!balanced)
        {
            // The sampler and the mean pass their checks. Neither posterior tail reaches one percent.
            var sharesForCommon = new SampleTable(common, "Stage");
            Assert.True(sharesForCommon.Number("Posterior", "Spread") < 0.01);
            Assert.True(sharesForCommon.Number("Posterior", "Gap high") < 0.01);
        }

        CheckFit(varying, "varying", "20", WorkflowReferenceTests.Varying, 0.20);
        CheckFit(separate, "separate", "30", balanced ? WorkflowReferenceTests.Balanced : WorkflowReferenceTests.Separate,
            balanced ? 0.50 : 0.30);
        Assert.Contains("Expected B-A: 0 structural", common);
        Assert.Contains("Expected B-A: 0 structural", varying);
        var difference = SampleTable.Value(separate, "Expected B-A: ");
        Assert.Equal(balanced ? 0 : 440.0 / 104, difference, 0.06);
        var influence = new SampleTable(table, "Omit");
        CheckInfluence(influence, difference, balanced, "09", "A", "7158");
        CheckInfluence(influence, difference, balanced, "11", "B", "7160");

        var change = SampleTable.Section(table, "separate - varying", '-');
        var expected = balanced ? WorkflowReferenceTests.Balanced : WorkflowReferenceTests.Separate;
        Assert.Equal(expected - WorkflowReferenceTests.Varying, SampleTable.Value(change, "ELPD change: "), balanced ? 0.60 : 0.30);
        Assert.Equal(balanced ? WorkflowReferenceTests.BalancedError : WorkflowReferenceTests.OriginalError,
            SampleTable.Value(change, "Standard error: "), 0.10);
        var baseline = SampleTable.Section(table, "varying - common", '-');
        Assert.Equal(WorkflowReferenceTests.Varying - WorkflowReferenceTests.Common, SampleTable.Value(baseline, "ELPD change: "), 0.35);
        Assert.Equal(4.3433774704613, SampleTable.Value(baseline, "Standard error: "), 0.07);
        Assert.Contains("Candidates for averaging in ELPD order: " + (balanced ? "varying separate" : "separate varying"), table);

        CheckContributions(baseline, common, varying, balanced);
        CheckContributions(change, varying, separate, balanced);

        var shares = WorkflowReferenceTests.Exact.GetProperty("assignments").GetProperty(balanced ? "balanced" : "original")
            .GetProperty("shares");
        CheckShares(common, shares.GetProperty("common"));
        CheckShares(varying, shares.GetProperty("varying"));
        CheckShares(separate, shares.GetProperty("separate"));
        if (balanced)
        {
            // No absolute gap is below zero, so every simulation counts.
            Assert.All([common, varying, separate], section =>
            {
                var stages = new SampleTable(section, "Stage");
                Assert.Equal(1, stages.Number("Prior", "Gap high"));
                Assert.Equal(1, stages.Number("Posterior", "Gap high"));
            });
        }
    }

    private static void CheckInfluence(SampleTable table, double full, bool balanced, string key, string group, string seed)
    {
        Assert.Equal(group, table[key, "Process"]);
        Assert.Equal(seed, table[key, "Seed"]);
        Assert.Equal("Succeeded", table[key, "Status"]);
        Assert.True(double.IsFinite(table.Number(key, "Original k")));
        Assert.Equal("False", table[key, "Warning"]);
        Assert.Equal(full, table.Number(key, "Full"));

        // Independent beta updates. Under the balanced labels either deletion leaves both means at one half.
        var a = balanced ? 52.0 : 30.0;
        var b = balanced ? 52.0 : 74.0;
        var omitted = group == "A" ? 10 * (b / 104 - (a - 5) / 94) : 10 * ((b - 5) / 94 - a / 104);
        var change = omitted - (10 * (b - a) / 104);
        Assert.Equal(omitted, table.Number(key, "Omitted"), 0.06);
        Assert.Equal(change, table.Number(key, "Change"), 0.08);
        Assert.Equal(table.Number(key, "Omitted") - full, table.Number(key, "Change"), 0.000016);
    }

    private static void CheckShares(string[] section, JsonElement exact)
    {
        var table = new SampleTable(section, "Stage");
        Check("Prior", exact.GetProperty("prior"));
        Check("Posterior", exact.GetProperty("posterior"));

        void Check(string stage, JsonElement values)
        {
            Near(values.GetProperty("spread").GetDouble(), table.Number(stage, "Spread"));
            Near(values.GetProperty("gapAtLeast").GetDouble(), table.Number(stage, "Gap high"));
            Near(values.GetProperty("gapAtMost").GetDouble(), table.Number(stage, "Gap low"));
        }

        // ReferenceValues/README.md explains the allowance.
        static void Near(double exact, double printed) =>
            Assert.Equal(exact, printed, (5 * Math.Sqrt(Math.Max(0, exact * (1 - exact)) / 5000)) + (2.0 / 8000));
    }

    private static void CheckContributions(string[] section, string[] reference, string[] candidate, bool balanced)
    {
        var rows = new SampleTable(section, "Batch");
        var fixture = File.ReadAllLines(Path.Combine(SampleProgram.DirectoryFor("Workflow"), "Batches.csv"));
        Assert.Equal(fixture.Skip(1).Select(line => line.Split(',')[0]), rows.Labels);
        double first = 0, second = 0, total = 0;
        for (var i = 1; i < fixture.Length; i++)
        {
            var batch = fixture[i].Split(',');
            var key = batch[0];
            Assert.Equal(batch[balanced ? 4 : 3], rows[key, "Process"]);
            Assert.Equal(batch[1], rows[key, "Count"]);
            var left = rows.Number(key, "Reference ELPD");
            var right = rows.Number(key, "Candidate ELPD");
            var difference = rows.Number(key, "Change");
            Assert.Equal(right - left, difference, 0.000016);
            Assert.True(double.IsFinite(rows.Number(key, "Reference k")));
            Assert.True(double.IsFinite(rows.Number(key, "Candidate k")));
            first += left;
            second += right;
            total += difference;
        }

        // Each of the 20 contributions and the printed total can round by half a unit in the fifth decimal.
        Assert.Equal(SampleTable.Value(reference, "LOO ELPD: "), first, 0.000106);
        Assert.Equal(SampleTable.Value(candidate, "LOO ELPD: "), second, 0.000106);
        Assert.Equal(SampleTable.Value(section, "ELPD change: "), total, 0.000106);
    }

    private static void CheckFit(string[] section, string name, string seed, double expected, double tolerance)
    {
        var diagnostics = new SampleTable(section, "Model");
        Assert.Equal(seed, diagnostics[name, "Seed"]);
        Assert.Equal(0, diagnostics.Number(name, "Divergences"));
        Assert.Equal(0, diagnostics.Number(name, "Depth hits"));
        Assert.True(diagnostics.Number(name, "E-BFMI") >= 0.3);
        Assert.InRange(diagnostics.Number(name, "R-hat"), 0.99, 1.01);
        Assert.True(diagnostics.Number(name, "Bulk ESS") >= 400 && diagnostics.Number(name, "Tail ESS") >= 400);
        Assert.Equal(expected, SampleTable.Value(section, "LOO ELPD: "), tolerance);
        Assert.Equal(0, SampleTable.Value(section, "Warnings: "));
    }
}
