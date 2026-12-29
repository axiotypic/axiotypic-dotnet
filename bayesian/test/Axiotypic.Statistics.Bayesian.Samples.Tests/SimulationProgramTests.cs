// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class SimulationProgramTests
{
    // On a busy Windows machine, a run can take much longer than most samples.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    [Fact]
    public async Task BothLanguagesRunTheSameThreeExperiments()
    {
        var lines = await SampleProgram.OutputAsync("Simulations.cs", s_limit);
        Assert.Equal(lines, await SampleProgram.OutputAsync("Simulations.fsx", s_limit));
        Assert.DoesNotContain(lines, line => line.Contains("unresolved", StringComparison.Ordinal));
        var recovery = new SampleTable(SampleTable.Section(lines, "Recovery with Rate"), "Method");
        var weak = new SampleTable(SampleTable.Section(lines, "Weak with Rate"), "Method");
        Assert.Equal(-0.02, recovery.Number("Exact", "Bias"));
        Assert.Equal(-0.28, weak.Number("Exact", "Bias"));
        Assert.Equal(0.36, weak.Number("Exact", "Coverage"));
        Assert.True(weak.Number("Exact", "Width") > recovery.Number("Exact", "Width"));
        foreach (var table in new[] { recovery, weak })
        {
            Assert.InRange(table.Number("Simulation", "Bias"), -1, 1);
            Assert.InRange(table.Number("Simulation", "Width"), 0, 1);
            Assert.InRange(table.Number("Simulation", "Coverage"), 0, 1);
        }

        foreach (var candidate in new[] { "Rate", "IgnoreData", "OmitJacobian" })
        {
            var section = SampleTable.Section(lines, $"Calibration with {candidate}");
            var table = new SampleTable(section, "Quantity");
            Assert.True(SampleTable.Value(section, "Minimum bulk ESS = ") > 0);
            Assert.Contains(section, line => line.Contains("simultaneous limits", StringComparison.Ordinal));
            foreach (var quantity in new[] { "p", "Log likelihood" })
            {
                Assert.Equal(20, Enumerable.Range(0, 5).Sum(rank => table.Number(quantity, $"Rank {rank}")));
                Assert.True(table[quantity, "Limits"] is "inside" or "outside");
            }
        }

        foreach (var design in new[] { "RandomStraight", "TargetedStraight", "RandomCurved", "TargetedCurved" })
        {
            foreach (var candidate in new[] { "Straight", "Flexible" })
            {
                var table = new SampleTable(SampleTable.Section(lines, $"{design} with {candidate}"), "Measure");
                Assert.InRange(table.Number("True gain", "Value"), 0, 1);
                Assert.InRange(table.Number("Movement", "Value"), -2, 2);
                Assert.InRange(table.Number("Mean prediction RMSE", "Value"), 0, 1);
            }
        }
    }

    [Fact]
    public async Task BothLanguagesReplayOneFitAndKeepItsRetrySeparate()
    {
        var replay = await Run("Simulations.cs", "--replay", "short", "718129");
        Assert.Equal(replay, await Run("Simulations.fsx", "--replay", "short", "718129"));
        CheckCalibration(replay, 0, "718129", "718130", "718131");

        var retry = await Run("Simulations.fsx", "--retry", "short", "718129");
        Assert.Equal(retry, await Run("Simulations.cs", "--retry", "short", "718129"));
        CheckCalibration(retry, 1, "718536", "718537", "718538");
        Assert.Equal(SampleTable.Value(replay, "Truth = "), SampleTable.Value(retry, "Truth = "));
        Assert.Equal(retry, await Run("Simulations.cs", "--replay", "short", "718536"));

        // The two plans intentionally start at the same seed but have different dataset counts.
        var full = await Run("Simulations.cs", "--replay", "full", "718129");
        Assert.Contains("Recovery Rate dataset 32 fold 0 attempt 0", full);
        Assert.DoesNotContain(full, line => line.Contains("coverage", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0.3, SampleTable.Value(full, "Truth = "));
        Assert.Equal(12, new SampleTable(full, "Cell").Number("1", "Trials"));

        static async Task<string[]> Run(string program, params string[] arguments)
        {
            var result = await SampleProgram.RunSampleAsync(program, s_limit, arguments);
            result.EnsureSuccess();
            return result.StandardOutput.Split('\n');
        }
    }

    private static void CheckCalibration(string[] lines, int attempt, string fit, string parameter, string likelihood)
    {
        Assert.Contains($"Calibration Rate dataset 0 fold 0 attempt {attempt}", lines);
        Assert.Contains($"Completed. Replay with --replay short {fit}", lines);
        var seeds = new SampleTable(lines, "Stream");
        Assert.Equal("718128", seeds["Data", "Seed"]);
        Assert.Equal(fit, seeds["Fit", "Seed"]);
        Assert.Equal(parameter, seeds["Parameter ties", "Seed"]);
        Assert.Equal(likelihood, seeds["Likelihood ties", "Seed"]);
        var counts = new SampleTable(lines, "Cell");
        Assert.Equal(2, counts.Number("1", "Successes"));
        Assert.Equal(4, counts.Number("1", "Trials"));
        var estimate = new SampleTable(lines, "Quantity");
        Assert.InRange(estimate.Number("p", "Mean"), estimate.Number("p", "5%"), estimate.Number("p", "95%"));
        var ranks = new SampleTable(lines, "Statistic");
        Assert.InRange(ranks.Number("p", "Rank"), 0, 4);
        Assert.InRange(ranks.Number("Log likelihood", "Rank"), 0, 4);
        Assert.DoesNotContain(lines, line => line.Contains("simultaneous limits", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Simulations.cs", "--replay", "short", "718128")]
    [InlineData("Simulations.fsx", "--retry", "short", "718536")]
    [InlineData("Simulations.cs", "--replay", "unknown", "718129")]
    public async Task InvalidRequestsCannotStartAnExperiment(string program, string operation, string size, string seed)
    {
        var result = await SampleProgram.RunSampleAsync(program, s_limit, operation, size, seed);
        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        var expected = size == "unknown"
            ? "Usage: [--full] or (--replay | --retry) (short | full) <fit seed>"
            : "No such fit or reserved retry. Check the experiment size and fit seed.";
        Assert.Contains(expected, result.StandardError, StringComparison.Ordinal);
    }
}
