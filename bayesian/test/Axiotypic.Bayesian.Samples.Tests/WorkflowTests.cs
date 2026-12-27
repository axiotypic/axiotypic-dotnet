// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Checks both Workflow programs against exact beta calculations and quadrature.</summary>
/// <remarks>ReferenceValues/README.md says where the references and the allowances come from.</remarks>
[Trait("Tier", "Functional")]
public sealed class WorkflowTests
{
    private const string CSharp = "Workflow.cs";
    private const string FSharp = "Workflow.fsx";

    // Every number has four decimals.
    private const double Printed = 0.00005;

    private static readonly JsonElement s_reference = JsonElement.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "batch_comparison.json")));

    // Attempt 3 is meant to fail.
    private static readonly (int Attempt, string Model)[] s_passing = [(1, "common"), (2, "varying"), (4, "separate")];

    public static TheoryData<string, string> Runs => new()
    {
        { CSharp, "original" }, { CSharp, "balanced" }, { FSharp, "original" }, { FSharp, "balanced" },
    };

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task BothExperimentsUseTheSameBatches(string sample, string assignment)
    {
        var lines = await SectionAsync(sample, assignment);
        var expected = Assignment(assignment);
        Assert.EndsWith($"absolute gap between process means {(assignment == "original" ? "4.4000" : "0.0000")}",
            lines[1], StringComparison.Ordinal);
        Assert.StartsWith("Observed: standard deviation 2.6754,", lines[1], StringComparison.Ordinal);

        var rows = Table(lines, "batch");
        Assert.Equal(Enumerable.Range(1, 20).Select(i => $"b{i:00}"), rows.Select(row => row[0]));
        Assert.Equal(expected.GetProperty("labels").GetString(), string.Concat(rows.Select(row => row[1])));
        Assert.Equal(s_reference.GetProperty("successes").EnumerateArray().Select(value => value.GetRawText()),
            rows.Select(row => row[2]));
        Assert.All(rows, row => Assert.Equal(s_reference.GetProperty("trials").GetRawText(), row[3]));
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task ScoresAgreeWithTheExactOnes(string sample, string assignment)
    {
        var lines = await SectionAsync(sample, assignment);
        var expected = Assignment(assignment);
        var original = assignment == "original";
        var rows = Table(lines, "attempt", "ELPD");
        Check(rows[0], Total(s_reference.GetProperty("common")), 0.33);
        Check(rows[1], Total(s_reference.GetProperty("varying")), 0.16);
        Check(rows[3], Total(expected.GetProperty("separate")), original ? 0.17 : 0.38);

        var first = Change(lines, "varying minus common");
        Near(expected.GetProperty("varyingMinusCommon").GetProperty("difference").GetDouble(), first.Difference, 0.35);
        Near(expected.GetProperty("varyingMinusCommon").GetProperty("standardError").GetDouble(), first.Error, 0.08);

        // The same counts favor one model under the first labels and the other under the second.
        var second = Change(lines, "separate minus varying");
        Near(original ? 10.9764 : -10.9338, second.Difference, original ? 0.23 : 0.38);
        Near(expected.GetProperty("separateMinusVarying").GetProperty("standardError").GetDouble(), second.Error, 0.08);

        // The changes of the batches add up to the total, and each has the expected size.
        var batches = Table(lines, "batch");
        Assert.Equal(second.Difference, batches.Sum(row => SampleEstimate.Number(row[4])), 21 * Printed);
        for (var i = 0; i < batches.Length; i++)
        {
            Near(expected.GetProperty("separate")[i].GetDouble() - s_reference.GetProperty("varying")[i].GetDouble(),
                SampleEstimate.Number(batches[i][4]), 0.09);
        }

        static void Check(string[] row, double elpd, double allowance)
        {
            Near(elpd, SampleEstimate.Number(row[1]), allowance);
            Assert.Equal("0", row[2]);
        }
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task SimulatedDatasetsAgreeWithTheExactShares(string sample, string assignment)
    {
        var rows = Table(await SectionAsync(sample, assignment), "attempt", "from");
        var checks = Assignment(assignment).GetProperty("checks");
        foreach (var (attempt, model) in s_passing.Append((3, "separate")))
        {
            foreach (var stage in new[] { "prior", "posterior" })
            {
                var row = Assert.Single(rows, row => row[0] == $"{attempt}" && row[1] == stage);
                if (attempt == 3 && stage == "posterior")
                {
                    Assert.Equal(["-", "-", "-", "-"], row[2..]);
                    continue;
                }

                var expected = checks.GetProperty(model).GetProperty(stage);
                Share(expected.GetProperty("spread").GetDouble(), row[2]);
                Share(expected.GetProperty("gapAtLeast").GetDouble(), row[3]);
                Share(expected.GetProperty("gapAtMost").GetDouble(), row[4]);
                var mean = expected.GetProperty("meanGap").GetDouble();
                Near(mean, SampleEstimate.Number(row[5]), 5 * mean / Math.Sqrt(5000));
                if (assignment == "balanced")
                {
                    // No absolute gap is below zero, so every simulation counts.
                    Assert.Equal("1.0000", row[3]);
                }
            }
        }

        static void Share(double expected, string printed)
        {
            var variance = Math.Max(0, expected * (1 - expected));
            Near(expected, SampleEstimate.Number(printed), (5 * Math.Sqrt(variance / 5000)) + (2.0 / 8000));
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task OnlySeparateRatesReproduceTheOriginalGap(string sample)
    {
        var rows = Table(await SectionAsync(sample, "original"), "attempt", "from").Where(row => row[1] == "posterior").ToArray();
        var spread = rows.Select(row => row[2]).ToArray();
        var gap = rows.Select(row => row[3]).ToArray();
        Assert.True(SampleEstimate.Number(spread[0]) < 0.01);
        Assert.True(SampleEstimate.Number(spread[1]) > 0.3 && SampleEstimate.Number(spread[3]) > 0.3);
        Assert.True(SampleEstimate.Number(gap[0]) < 0.01 && SampleEstimate.Number(gap[1]) < 0.01);
        Assert.True(SampleEstimate.Number(gap[3]) > 0.3);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task AStructuralZeroDiffersFromAnEstimateAndFromAMissingOne(string sample, string assignment)
    {
        var rows = Table(await SectionAsync(sample, assignment), "attempt", "ELPD");
        Assert.Equal("0 by construction", string.Join(' ', rows[0][3..]));
        Assert.Equal("0 by construction", string.Join(' ', rows[1][3..]));
        Assert.Equal("unavailable because the sampling checks failed", string.Join(' ', rows[2][3..]));

        // For example "4.2439, 90% interval 3.2106 to 5.2408".
        var estimate = rows[3][3..];
        Assert.Equal(["90%", "interval"], estimate[1..3]);
        var (mean, lower, upper) = (SampleEstimate.Number(estimate[0].TrimEnd(',')), SampleEstimate.Number(estimate[3]),
            SampleEstimate.Number(estimate[5]));
        Near(assignment == "original" ? 440 / 104.0 : 0, mean, 0.045);
        Assert.True(lower < mean && mean < upper);
        Assert.Equal(assignment == "original", lower > 0);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task AFailedAttemptStaysVisibleAndOutOfTheRanking(string sample, string assignment)
    {
        var lines = await SectionAsync(sample, assignment);
        var attempts = Table(lines, "attempt", "model");
        Assert.Equal(["1", "2", "3", "4"], attempts.Select(row => row[0]));
        Assert.Equal(["common", "varying", "separate", "separate"], attempts.Select(row => row[1]));
        Assert.Equal(4, attempts.Select(row => row[2]).Distinct().Count());
        // The purposes have several words. The choice for averaging follows each of them.
        Assert.Equal(["no", "yes", "yes", "yes"], attempts.Select(row => Assert.Single(row, word => word is "yes" or "no")));

        var sampling = Table(lines, "attempt", "divergent");
        Assert.Equal(["passed", "passed", "failed", "passed"], sampling.Select(row => row[7]));
        // One step per path is too short for many of the draws.
        Assert.True(SampleEstimate.Number(sampling[2][2]) > 0);

        var scores = Table(lines, "attempt", "ELPD");
        Assert.Equal(["-", "-"], scores[2][1..3]);
        Assert.Contains($"Ranking by ELPD: {(assignment == "original" ? "4, 2, 1" : "2, 1, 4")}", lines);
        Assert.Contains("Left out of the ranking: 3", lines);
        // The choice before the fit allows attempt 3. Its failure rules it out.
        Assert.Contains("Eligible for averaging: 2, 4", lines);
    }

    [Fact]
    public async Task BothLanguagesPrintTheSame() =>
        Assert.Equal(await SampleProgram.OutputAsync(CSharp), await SampleProgram.OutputAsync(FSharp));

    private static JsonElement Assignment(string name) => s_reference.GetProperty("assignments").GetProperty(name);

    private static double Total(JsonElement scores) => scores.EnumerateArray().Sum(value => value.GetDouble());

    private static void Near(double expected, double printed, double allowance) =>
        Assert.Equal(expected, printed, allowance + Printed);

    /// <summary>The lines for one set of labels.</summary>
    private static async Task<string[]> SectionAsync(string sample, string assignment)
    {
        var lines = (await SampleProgram.OutputAsync(sample)).Select(line => line.TrimEnd('\r')).ToArray();
        var starts = lines.Index().Where(line => line.Item.StartsWith("Labels: ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["Labels: original", "Labels: balanced"], starts.Select(line => line.Item));
        return assignment == "original" ? lines[..starts[1].Index] : lines[starts[1].Index..];
    }

    /// <summary>The words of each row below a heading, up to an empty line or the end.</summary>
    private static string[][] Table(string[] lines, params string[] heading)
    {
        var start = Assert.Single(lines.Index(), line => Words(line.Item).Take(heading.Length).SequenceEqual(heading)).Index;
        return [.. lines.Skip(start + 1).TakeWhile(line => line.Length > 0).Select(Words)];
    }

    private static string[] Words(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static (double Difference, double Error) Change(string[] lines, string name)
    {
        var words = Words(Assert.Single(lines, line => line.StartsWith($"ELPD {name}: ", StringComparison.Ordinal)));
        return (SampleEstimate.Number(words[4].TrimEnd(',')), SampleEstimate.Number(words[^1]));
    }
}
