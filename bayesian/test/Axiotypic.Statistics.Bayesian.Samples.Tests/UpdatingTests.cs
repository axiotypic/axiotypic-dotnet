// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Compares prediction for an unseen child, updates and a joint refit.</summary>
[Trait("Tier", "Functional")]
public sealed class UpdatingTests
{
    [Theory]
    [InlineData("Updating.cs")]
    [InlineData("Updating.fsx")]
    public async Task NewChildAgreesWithNetMCAndJointRefit(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.StartsWith("New scores: 15 23 27.", lines[0], StringComparison.Ordinal);
        var table = new SampleTable(lines, "Tests");
        var prior = SampleEstimate.Read(table, "0");
        var previous = prior;
        for (var count = 1; count <= 3; count++)
        {
            var label = count.ToString(CultureInfo.InvariantCulture);
            var current = SampleEstimate.Read(table, label);
            Assert.True(current.Mean > prior.Mean);
            Assert.True(current.Sd < previous.Sd);
            Assert.InRange(current.Mean, current.Lower, current.Upper);
            Assert.True(table.Number(label, "ESS") > 0);
            Assert.True(table.Number(label, "Pareto k") < 0.7);
            previous = current;
        }

        var refit = SampleEstimate.Read(table, "refit");
        previous.CheckNetMC(30.8, 28.5, 32.9);
        refit.CheckNetMC(30.8, 28.3, 33.0);
        var margin = SampleEstimate.MeanMargin(28.3, 33.0);
        Assert.Equal(refit.Mean, previous.Mean, margin + 0.0001);
        Assert.Equal(refit.Lower, previous.Lower, (2.12 * margin) + 0.0001);
        Assert.Equal(refit.Upper, previous.Upper, (2.12 * margin) + 0.0001);
        Assert.Equal("Same answers from the saved file: True", lines[^1]);
    }

    [Fact]
    public async Task BothLanguagesPrintTheSameUpdates() =>
        Assert.Equal(await SampleProgram.OutputAsync("Updating.cs"), await SampleProgram.OutputAsync("Updating.fsx"));
}
