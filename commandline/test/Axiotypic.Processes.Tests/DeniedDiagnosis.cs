// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Whether the test for a process that cannot be opened fails without the code for it.</summary>
[Trait("Tier", "Functional")]
[CollectionDefinition(nameof(DeniedDiagnosis), DisableParallelization = true)]
[Collection(nameof(DeniedDiagnosis))]
public sealed class DeniedDiagnosis
{
    [Fact]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        var report = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            foreach (var variable in (string[])["NONE", "AXIOTYPIC_IGNORE_DENIED", "AXIOTYPIC_KEEP_PRIVILEGES"])
            {
                using var directory = new TestDirectory();
                var steps = TestProgram.Command($"stop-denied:{directory.FullName}");
                var command = new ProcessCommand(steps.Program, steps.Arguments) { Environment = new Dictionary<string, string?> { [variable] = "1" } };
                var result = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).InTime();
                report.Add($"{variable}: {result.StandardOutput.Replace('\n', ' ')}, exit code {(result.ExitCode is 0 ? "0" : "not 0")}, {(result.StandardError.Contains("being used by another process", StringComparison.Ordinal) ? "file was open" : result.StandardError.Length > 0 ? "other error" : "file deleted")}");
            }
        }

        Assert.Skip("DENIED DIAGNOSIS\n" + string.Join('\n', report.GroupBy(line => line).OrderBy(group => group.Key).Select(group => $"{group.Count()} x {group.Key}")));
    }
}
