// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Axiotypic.Statistics.Bayesian.Samples;

public sealed class PowerCheckProgramTests
{
    private const string CSharp = "PowerCheck.cs";
    private const string FSharp = "PowerCheck.fsx";

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public async Task BothLanguagesKeepTheFailedFitAndItsRetry(string writer, string reader)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var output = await RunAsync(writer, "interrupt", folder.FullName);
            Assert.Contains("6 scheduled, 2 completed", output, StringComparison.Ordinal);
            Assert.Contains("Failed (Injected fit failure)", output, StringComparison.Ordinal);
            Assert.Contains("Canceled during the study", output, StringComparison.Ordinal);
            Assert.Contains("NotStarted", output, StringComparison.Ordinal);
            Assert.Contains("Study 1, attempt 1, seed 726001: Completed", output, StringComparison.Ordinal);
            Assert.Contains("Power unresolved", output, StringComparison.Ordinal);
            Assert.Equal(output, await RunAsync(reader, "read", folder.FullName));

            var token = TestContext.Current.CancellationToken;
            var path = Path.Combine(folder.FullName, "plan.json");
            var saved = JsonNode.Parse(await File.ReadAllTextAsync(path, token))!;
            var jobs = saved["Jobs"]!.AsArray();
            Assert.Equal(7, jobs.Count);
            Assert.Equal(2000, saved["Design"]!["Sampler"]!["Draws"]!.GetValue<int>());
            jobs[6]!["FitSeed"] = jobs[0]!["FitSeed"]!.GetValue<ulong>();
            jobs[6]!["Chains"] = 2;
            await File.WriteAllTextAsync(path, saved.ToJsonString(), token);
            var rejected = await SampleProgram.RunSampleAsync(reader, SampleProgram.DefaultLimit, "read", folder.FullName);
            Assert.Equal(2, rejected.ExitCode);
            Assert.Contains("Overlapping NUTS chains", rejected.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // The independent normal calculation is in docs/power-analysis-plan.md. Four standard errors exclude the
    // 0.801 rate of a flat prior. The second check compares the decisions on the same data.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public async Task PowerAtSeed726000MatchesTheNormalCalculation()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var output = await RunAsync(CSharp, "run", folder.FullName);
            Assert.Equal(output, await RunAsync(FSharp, "read", folder.FullName));
            Assert.Contains("Power check passed.", output, StringComparison.Ordinal);
            using var file = File.OpenRead(Path.Combine(folder.FullName, "results.json"));
            using var record = await JsonDocument.ParseAsync(file, cancellationToken: TestContext.Current.CancellationToken);
            var summary = record.RootElement.GetProperty("Summary");
            const double Expected = 0.765944;
            const int Studies = 4000;
            Assert.Equal(Studies, summary.GetProperty("Scheduled").GetInt32());
            Assert.Equal(Studies, summary.GetProperty("Completed").GetInt32());
            Assert.InRange(summary.GetProperty("Disagreements").GetInt32(), 0, 120);
            Assert.Equal(Expected, summary.GetProperty("Rate").GetDouble(), 4 * Math.Sqrt(Expected * (1 - Expected) / Studies));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task<string> RunAsync(string program, string mode, string folder)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, mode, folder);
        result.EnsureSuccess();
        return result.StandardOutput;
    }
}
