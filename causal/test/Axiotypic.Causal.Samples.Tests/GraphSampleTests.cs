// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class GraphSampleTests
{
    [Theory]
    [InlineData("Graph.cs")]
    [InlineData("Graph.fsx")]
    public async Task TheSurveySampleExplainsTheOpenTrail(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal([
            "- invitation -> reply",
            "- interest (latent) -> reply",
            "- reply -> follow-up",
            "",
            "Are the invitation and interest related?",
            "========================================",
            "",
            "Separated before conditioning? True",
            "Open trail given follow-up through invitation, reply, interest",
            "Opened by reply -> follow-up"
        ], lines);
    }
}
