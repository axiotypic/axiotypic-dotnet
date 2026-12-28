// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class SimulationProgramTests
{
    // On a busy Windows machine, a run can take longer than the default limit of two minutes.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

    [Fact]
    public async Task BothLanguagesRunTheSameThreeExperiments()
    {
        var lines = await SampleProgram.OutputAsync("Simulations.cs", s_limit);
        Assert.Equal(lines, await SampleProgram.OutputAsync("Simulations.fsx", s_limit));
        Assert.Equal(2, lines.Count(line => line.Contains("exact bias", StringComparison.Ordinal)));
        Assert.Equal(3, lines.Count(line => line.Contains("log likelihood", StringComparison.Ordinal)));
        Assert.Equal(8, lines.Count(line => line.Contains("mean prediction RMSE", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.Contains("unresolved", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BothLanguagesReplayOneFitAndKeepItsRetrySeparate()
    {
        var replay = await Run("Simulations.cs", "--replay", "short", "718129");
        Assert.Equal(replay, await Run("Simulations.fsx", "--replay", "short", "718129"));
        Assert.Contains("Calibration Rate dataset 0 fold 0 attempt 0  Completed", replay, StringComparison.Ordinal);
        Assert.Contains("data seed 718128  fit seed 718129", replay, StringComparison.Ordinal);
        Assert.Contains("parameter tie seed 718130  likelihood tie seed 718131", replay, StringComparison.Ordinal);
        Assert.Contains("log likelihood rank", replay, StringComparison.Ordinal);
        Assert.DoesNotContain("simultaneous limits", replay, StringComparison.Ordinal);

        var retry = await Run("Simulations.fsx", "--retry", "short", "718129");
        Assert.Equal(retry, await Run("Simulations.cs", "--retry", "short", "718129"));
        Assert.Contains("attempt 1  Completed", retry, StringComparison.Ordinal);
        Assert.Contains("data seed 718128  fit seed 718536", retry, StringComparison.Ordinal);
        Assert.Contains("parameter tie seed 718537  likelihood tie seed 718538", retry, StringComparison.Ordinal);
        Assert.Equal(Truth(replay), Truth(retry));
        Assert.Equal(retry, await Run("Simulations.cs", "--replay", "short", "718536"));

        // The two plans intentionally start at the same seed but have different dataset counts.
        var full = await Run("Simulations.cs", "--replay", "full", "718129");
        Assert.Contains("Recovery Rate dataset 32 fold 0 attempt 0", full, StringComparison.Ordinal);
        Assert.DoesNotContain("coverage", full, StringComparison.Ordinal);

        static string Truth(string report) =>
            Assert.Single(report.Split('\n'), line => line.Contains("truth ", StringComparison.Ordinal));

        static async Task<string> Run(string program, params string[] arguments)
        {
            var result = await SampleProgram.RunSampleAsync(program, s_limit, arguments);
            result.EnsureSuccess();
            return result.StandardOutput;
        }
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
        Assert.NotEmpty(result.StandardError);
    }
}
