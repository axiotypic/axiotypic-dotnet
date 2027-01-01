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
        foreach (var command in (string[])["loop", "method", "halves"])
        {
            var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, command);
            result.EnsureSuccess();
            Assert.Equal("1229 primes", result.StandardOutput);
            Assert.DoesNotContain('\u001B', result.StandardError);
        }
    }

    [Theory]
    [InlineData("CountProgress.cs")]
    [InlineData("CountProgress.fsx")]
    public async Task ALimitOutsideTheRangeIsRefused(string sample)
    {
        var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "loop", "1");
        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Contains("Choose a limit", result.StandardError, StringComparison.Ordinal);
    }
}
