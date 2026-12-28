// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Check the two experiments separately against the references and bounds in ReferenceValues/README.md.</summary>
[Trait("Tier", "Functional")]
public sealed class WorkflowTests
{
    private static readonly string[] s_failed = ["unavailable", "unavailable", "unavailable", "failed sampling check"];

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
        var header = balanced
            ? "balanced | observed gap 0.0 | A batches 01 03 05 07 09 12 14 16 18 20"
            : "original | observed gap 4.4 | A batches 01 02 03 04 05 06 07 08 09 10";
        Assert.Single(lines, line => line == header);
        var table = lines.SkipWhile(line => line != header).TakeWhile(line => line.Length > 0).ToArray();

        var common = Row(table, "common | baseline");
        var varying = Row(table, "varying | candidate");
        var separate = Row(table, "separate | candidate");
        var pilot = Row(table, "separate | pilot");
        Assert.Equal("40", pilot[3]);
        Assert.True(Numbers(pilot[5])[1] > 0, "The depth-one pilot should hit the depth limit.");
        Assert.Equal(s_failed, pilot[6..]);

        CheckFit(common, "10", WorkflowReferenceTests.Common, 0.30);
        var precision = Row(table, "Common rate");
        Assert.Equal("sampling passed", precision[1]);
        Assert.InRange(SampleEstimate.Number(precision[2].Split(' ')[^1]), 0.000001, 0.002);
        Assert.Equal("tolerance 0.002 met", precision[3]);
        if (!balanced)
        {
            // The sampler and the mean pass their checks. Neither posterior tail reaches one percent.
            Assert.True(Numbers(common[6])[0] < 0.01);
            Assert.True(Numbers(common[6])[1] < 0.01);
        }

        CheckFit(varying, "20", WorkflowReferenceTests.Varying, 0.20);
        CheckFit(separate, "30", balanced ? WorkflowReferenceTests.Balanced : WorkflowReferenceTests.Separate,
            balanced ? 0.50 : 0.30);
        Assert.Equal("0 structural", common[7]);
        Assert.Equal("0 structural", varying[7]);
        Assert.Equal(balanced ? 0 : 440.0 / 104, SampleEstimate.Number(separate[7]), 0.06);
        CheckInfluence(table, separate, balanced, "09", "A", "7158");
        CheckInfluence(table, separate, balanced, "11", "B", "7160");

        var change = Row(table, "separate - varying");
        var expected = balanced ? WorkflowReferenceTests.Balanced : WorkflowReferenceTests.Separate;
        Assert.Equal(expected - WorkflowReferenceTests.Varying, SampleEstimate.Number(change[1]), balanced ? 0.60 : 0.30);
        Assert.Equal(balanced ? WorkflowReferenceTests.BalancedError : WorkflowReferenceTests.OriginalError,
            SampleEstimate.Number(change[2]), 0.10);
        var baseline = Row(table, "varying - common");
        Assert.Equal(WorkflowReferenceTests.Varying - WorkflowReferenceTests.Common, SampleEstimate.Number(baseline[1]), 0.35);
        Assert.Equal(4.3433774704613, SampleEstimate.Number(baseline[2]), 0.07);
        Assert.Equal(balanced ? "varying separate" : "separate varying",
            Row(table, "Candidates for averaging in ELPD order")[1]);

        CheckContributions(table, "varying - common", common, varying, balanced);
        CheckContributions(table, "separate - varying", varying, separate, balanced);

        var shares = WorkflowReferenceTests.Exact.GetProperty("assignments").GetProperty(balanced ? "balanced" : "original")
            .GetProperty("shares");
        CheckShares(common, shares.GetProperty("common"));
        CheckShares(varying, shares.GetProperty("varying"));
        CheckShares(separate, shares.GetProperty("separate"));
        if (balanced)
        {
            // No absolute gap is below zero, so every simulation counts.
            Assert.All([common, varying, separate], row => Assert.Equal((1, 1), (Numbers(row[4])[1], Numbers(row[6])[1])));
        }
    }

    private static void CheckInfluence(string[] table, string[] separate, bool balanced, string key, string group, string seed)
    {
        var row = Row(table, $"Omit {key}");
        Assert.Equal(group, row[1]);
        Assert.Equal(seed, row[2]);
        Assert.Equal("Succeeded", row[3]);
        Assert.True(double.IsFinite(SampleEstimate.Number(row[4])));
        Assert.Equal("False", row[5]);
        Assert.Equal(separate[7], row[6]);

        // Independent beta updates. Under the balanced labels either deletion leaves both means at one half.
        var a = balanced ? 52.0 : 30.0;
        var b = balanced ? 52.0 : 74.0;
        var omitted = group == "A" ? 10 * (b / 104 - (a - 5) / 94) : 10 * ((b - 5) / 94 - a / 104);
        var change = omitted - (10 * (b - a) / 104);
        Assert.Equal(omitted, SampleEstimate.Number(row[7]), 0.06);
        Assert.Equal(change, SampleEstimate.Number(row[8]), 0.08);
        Assert.Equal(SampleEstimate.Number(row[7]) - SampleEstimate.Number(row[6]), SampleEstimate.Number(row[8]), 0.000016);
    }

    private static void CheckShares(string[] row, JsonElement exact)
    {
        Check(Numbers(row[4]), exact.GetProperty("prior"));
        Check(Numbers(row[6]), exact.GetProperty("posterior"));

        static void Check(double[] printed, JsonElement exact)
        {
            Near(exact.GetProperty("spread").GetDouble(), printed[0]);
            Near(exact.GetProperty("gapAtLeast").GetDouble(), printed[1]);
            Near(exact.GetProperty("gapAtMost").GetDouble(), printed[2]);
        }

        // ReferenceValues/README.md explains the allowance.
        static void Near(double exact, double printed) =>
            Assert.Equal(exact, printed, (5 * Math.Sqrt(Math.Max(0, exact * (1 - exact)) / 5000)) + (2.0 / 8000));
    }

    private static void CheckContributions(string[] table, string pair, string[] reference, string[] candidate, bool balanced)
    {
        var rows = table.SkipWhile(line => !line.StartsWith(pair + " | ", StringComparison.Ordinal)).Skip(1).ToArray();
        Assert.StartsWith("Batch | Process | Count |", rows[0], StringComparison.Ordinal);
        var fixture = File.ReadAllLines(Path.Combine(SampleProgram.DirectoryFor("Workflow"), "Batches.csv"));
        double first = 0, second = 0, total = 0;
        for (var i = 1; i < fixture.Length; i++)
        {
            var batch = fixture[i].Split(',');
            var fields = rows[i].Split('|', StringSplitOptions.TrimEntries);
            Assert.Equal(batch[0], fields[0]);
            Assert.Equal(batch[balanced ? 4 : 3], fields[1]);
            Assert.Equal(batch[1], fields[2]);
            var left = SampleEstimate.Number(fields[3]);
            var right = SampleEstimate.Number(fields[4]);
            var difference = SampleEstimate.Number(fields[5]);
            Assert.Equal(right - left, difference, 0.000016);
            Assert.True(double.IsFinite(SampleEstimate.Number(fields[6])));
            Assert.True(double.IsFinite(SampleEstimate.Number(fields[7])));
            first += left;
            second += right;
            total += difference;
        }

        // Each of the 20 contributions and the printed total can round by half a unit in the fifth decimal.
        Assert.Equal(SampleEstimate.Number(reference[8]), first, 0.000106);
        Assert.Equal(SampleEstimate.Number(candidate[8]), second, 0.000106);
        Assert.Equal(SampleEstimate.Number(Row(table, pair)[1]), total, 0.000106);
    }

    private static void CheckFit(string[] row, string seed, double expected, double tolerance)
    {
        Assert.Equal(seed, row[3]);
        var diagnostics = Numbers(row[5]);
        Assert.Equal(0, diagnostics[0]);
        Assert.Equal(0, diagnostics[1]);
        Assert.True(diagnostics[2] >= 0.3);
        Assert.InRange(diagnostics[3], 0.99, 1.01);
        Assert.True(diagnostics[4] >= 400 && diagnostics[5] >= 400);
        Assert.Equal(expected, SampleEstimate.Number(row[8]), tolerance);
        Assert.Equal("0", row[9]);
    }

    private static string[] Row(string[] table, string prefix) =>
        Assert.Single(table, line => line.StartsWith(prefix + " | ", StringComparison.Ordinal))
            .Split('|', StringSplitOptions.TrimEntries);

    private static double[] Numbers(string field) =>
        [.. field.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(SampleEstimate.Number)];
}
