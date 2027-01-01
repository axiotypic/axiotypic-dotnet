// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Samples;

[Trait("Tier", "Functional")]
public sealed class CountProgressTests
{
    // There are 1,229 primes up to 10,000 (https://oeis.org/A006880).
    [Theory]
    [InlineData("CountProgress.cs")]
    [InlineData("CountProgress.fsx")]
    public async Task EveryCommandWritesTheSameCountWithoutProgressInTheResult(string sample)
    {
        foreach (var arguments in (string[][])[[], ["method"], ["halves"]])
        {
            var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, arguments);
            result.EnsureSuccess();
            Assert.Equal("1229 primes", result.StandardOutput);
            Assert.DoesNotContain('\u001B', result.StandardError);
        }
    }

    // 2, 3, 5, 7 and 11. The halves are 1 to 5 and 6 to 11, so leaving out the last number of either changes the count.
    [Theory]
    [InlineData("CountProgress.cs")]
    [InlineData("CountProgress.fsx")]
    public async Task EveryCommandCountsUpToTheLimit(string sample)
    {
        foreach (var arguments in (string[][])[[], ["method"], ["halves"]])
        {
            var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, [.. arguments, "--limit", "11"]);
            result.EnsureSuccess();
            Assert.Equal("5 primes", result.StandardOutput);
        }
    }

    [Theory]
    [InlineData("CountProgress.cs")]
    [InlineData("CountProgress.fsx")]
    public async Task ALimitOutsideTheRangeIsRefused(string sample)
    {
        var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "--limit", "1");
        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Contains("Choose a limit", result.StandardError, StringComparison.Ordinal);
    }
}
