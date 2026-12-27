// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Processes;

namespace Axiotypic.Causal;

[Trait("Tier", "Functional")]
public sealed class GraphSampleTests
{
    [Theory]
    [InlineData("Graph.cs")]
    [InlineData("Graph.fsx")]
    public async Task TheSurveySampleExplainsTheOpenTrail(string sample)
    {
        var programs = Path.Combine(AppContext.BaseDirectory, "programs");
        var app = Path.Combine(programs, "bin", OperatingSystem.IsWindows() ? "Graph.exe" : "Graph");
        var script = Path.Combine(programs, "Graph", sample);
        var limit = TimeSpan.FromMinutes(2);
        var command = sample == "Graph.fsx"
            ? new ProcessCommand("dotnet", ["fsi", "--warnaserror+", "--exec", script]) { Timeout = limit }
            : new ProcessCommand(app) { Timeout = limit };

        var runner = new ProcessRunner();
        var result = await runner.RunAsync(command, TestContext.Current.CancellationToken).ConfigureAwait(true);
        result.EnsureSuccess();
        Assert.Equal("Separated before conditioning? True\n"
            + "Open trail given follow-up through invitation, reply, interest\n"
            + "Opened by reply -> follow-up", result.StandardOutput);
    }
}
