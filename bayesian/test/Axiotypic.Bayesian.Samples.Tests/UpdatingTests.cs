// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Compares prediction for an unseen child, updates and a joint refit.</summary>
[Trait("Tier", "Functional")]
public sealed class UpdatingTests
{
    [Theory]
    [InlineData("Axiotypic.Bayesian.Samples.Updating")]
    [InlineData("Axiotypic.Bayesian.Samples.Updating.FSharp")]
    public async Task NewChildAgreesWithNetMCAndJointRefit(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.StartsWith("New scores: 15 23 27.", lines[0], StringComparison.Ordinal);
        var prior = SampleEstimate.Read(lines[2], "0");
        var previous = prior;
        for (var count = 1; count <= 3; count++)
        {
            var line = lines[2 + count];
            var current = SampleEstimate.Read(line, count.ToString(CultureInfo.InvariantCulture));
            Assert.True(current.Mean > prior.Mean);
            Assert.True(current.Sd < previous.Sd);
            Assert.InRange(current.Mean, current.Lower, current.Upper);
            var diagnostics = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.True(SampleEstimate.Number(diagnostics[^2]) > 0);
            Assert.True(SampleEstimate.Number(diagnostics[^1]) < 0.7);
            previous = current;
        }

        var refit = SampleEstimate.Read(lines[6], "refit");
        previous.CheckNetMC(30.8, 28.5, 32.9);
        refit.CheckNetMC(30.8, 28.3, 33.0);
        var margin = SampleEstimate.MeanMargin(28.3, 33.0);
        Assert.Equal(refit.Mean, previous.Mean, margin + 0.0001);
        Assert.Equal(refit.Lower, previous.Lower, (2.12 * margin) + 0.0001);
        Assert.Equal(refit.Upper, previous.Upper, (2.12 * margin) + 0.0001);
        Assert.Equal("Same answers from the saved file: True", lines[^1]);
    }
}
