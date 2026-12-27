// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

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
        CheckFit(varying, "20", WorkflowReferenceTests.Varying, 0.20);
        CheckFit(separate, "30", balanced ? WorkflowReferenceTests.Balanced : WorkflowReferenceTests.Separate,
            balanced ? 0.50 : 0.30);
        Assert.Equal("0 structural", common[7]);
        Assert.Equal("0 structural", varying[7]);
        Assert.Equal(balanced ? 0 : 440.0 / 104, SampleEstimate.Number(separate[7]), 0.06);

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

        var prior = Numbers(separate[4]);
        Assert.InRange(prior[0], 0.12, 0.24);
        Assert.InRange(Numbers(varying[4])[0], 0.38, 0.51);
        Assert.InRange(Numbers(common[4])[0], 0, 0.002);
        Assert.InRange(Numbers(common[6])[0], 0, 0.002);
        Assert.Equal(0.411, Numbers(varying[6])[0], 0.04);
        if (balanced)
        {
            Assert.InRange(Numbers(separate[6])[0], 0, 0.002);
            foreach (var row in new[] { common, varying, separate })
            {
                Assert.Equal(1, Numbers(row[4])[1]);
                Assert.Equal(1, Numbers(row[6])[1]);
            }
        }
        else
        {
            Assert.InRange(prior[1], 0.13, 0.26);
            Assert.InRange(Numbers(common[6])[1], 0, 0.002);
            Assert.InRange(Numbers(varying[6])[1], 0, 0.002);
            Assert.Equal(0.413, Numbers(separate[6])[0], 0.04);
            Assert.Equal(0.455, Numbers(separate[6])[1], 0.04);
        }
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
