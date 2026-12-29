// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.WarningStudy;

public sealed class SamplingWarningsTests
{
    [Fact]
    public void EachChainStartsFromItsOwnStationaryDraw()
    {
        var innovations = new double[6];
        NormalDistribution.Standard.Sample(innovations.AsSpan(), new Philox(47));
        var draws = new double[6];
        new StationaryNormal(2, 3, 0.6).Fill(draws, new Philox(47));
        foreach (var start in new[] { 0, 3 })
        {
            Assert.Equal(innovations[start], draws[start]);
            for (var i = start + 1; i < start + 3; i++)
            {
                Assert.Equal(0.6 * draws[i - 1] + 0.8 * innovations[i], draws[i], 14);
            }
        }
    }

    [Fact]
    public void FiniteMeanEssCountsPairsWithinEachChain()
    {
        Assert.Equal(4000, new StationaryNormal(4, 1000, 0).FiniteMeanEss);
        // With three draws the sum of the entries of one covariance matrix is 3 + 4 × 0.5 + 2 × 0.25.
        Assert.Equal(2 * 9 / 5.5, new StationaryNormal(2, 3, 0.5).FiniteMeanEss, 14);
    }

    [Fact]
    public void EqualityPassesAndOnlyAnIsolatedRHatWarningCountsAsAlone()
    {
        var ranks = new RankDiagnostics(1.01, 400, 400);
        Assert.Equal(new QuantityWarnings(false, false, false), QuantityWarnings.Check(ranks, 4, 1000));
        ranks = ranks with { RankNormalizedRHat = double.BitIncrement(1.01) };
        var alone = QuantityWarnings.Check(ranks, 4, 1000);
        Assert.True(alone.RHatAlone);
        Assert.True(alone.Any);

        var lowTail = ranks with { TailEffectiveSampleSize = double.BitDecrement(400) };
        var overlap = QuantityWarnings.Check(lowTail, 4, 1000);
        Assert.True(overlap.TailEss);
        Assert.True(overlap.Any);
        Assert.False(overlap.RHatAlone);
        Assert.True(QuantityWarnings.Check(new RankDiagnostics(1, 400, 800), 8, 1000).BulkEss);
    }

    [Fact]
    public void UnavailableChecksAreDistinctFromUndefinedEstimates()
    {
        var shortFit = new StationaryNormal(2, 3, 0).Measure(1, [0, 1, 2, 3, 4, 5]);
        Assert.Null(shortFit.QuantityWarnings.Any);
        Assert.NotNull(shortFit.Accuracy);
        var partial = QuantityWarnings.Check(new RankDiagnostics(1.1, double.NaN, double.NaN), 2, 4);
        Assert.True(partial.RHat);
        Assert.Null(partial.BulkEss);
        Assert.Null(partial.TailEss);
        Assert.Null(partial.RHatAlone);

        var stuck = new StationaryNormal(2, 6, 0).Measure(2, new double[12]);
        Assert.Equal(new QuantityWarnings(true, true, true), stuck.QuantityWarnings);
        Assert.True(stuck.Accuracy!.MaterialError);
        using var json = JsonDocument.Parse(stuck.ToJson());
        Assert.Equal("NaN", json.RootElement.GetProperty("Diagnostics").GetProperty("RankRHat").GetString());
    }

    [Fact]
    public void EstimatesUseTheTargetAndCountOnlyDrawsStrictlyAboveItsCutoff()
    {
        const double Threshold = 1.959963984540054;
        Assert.Equal(Threshold, NormalAccuracy.TailThreshold, 13);
        var cutoff = NormalAccuracy.TailThreshold;
        var fit = new StationaryNormal(2, 6, 0).Measure(3, [0, 0, 0, 0, cutoff, 0, 0, 0, 0, 0, cutoff, 3]);
        var score = Assert.IsType<NormalAccuracy>(fit.Accuracy);
        Assert.Equal((2 * cutoff + 3) / 12, score.Mean.Value, 14);
        Assert.Equal(0, score.Mean.Reference);
        Assert.Equal(1.6448536269514722, score.Quantile95.Reference, 13);
        Assert.Equal(0.55 * cutoff + 0.45 * 3, score.Quantile95.Value, 13);
        Assert.Equal(1.0 / 12, score.UpperTail.Value);
        Assert.Equal(1.0 / 12 - 0.025, score.UpperTail.SignedError, 14);
        Assert.True(score.MaterialError);
    }

    [Fact]
    public void AWarningDoesNotSetTheReferenceErrorFlag()
    {
        // The mean is zero, the 95th percentile is 1.65 and two draws exceed the upper cutoff.
        var data = new double[100];
        data[0] = -17.2;
        data.AsSpan(90, 8).Fill(1.65);
        data.AsSpan(98).Fill(2);
        var fit = new StationaryNormal(2, 50, 0).Measure(4, data);
        Assert.True(fit.QuantityWarnings.Any);
        Assert.False(fit.Accuracy!.MaterialError);
    }

    [Fact]
    public void ExactErrorLimitsPassOnBothSides()
    {
        var low = Estimate.Measure(-0.1, 0, 0.1);
        Assert.Equal(-0.1, low.SignedError);
        Assert.Equal(0.1, low.AbsoluteError);
        Assert.False(low.MaterialError);
        Assert.True(Estimate.Measure(double.BitIncrement(0.2), 0, 0.2).MaterialError);
        Assert.False(Estimate.UpperTail(1, 100).MaterialError);
        Assert.False(Estimate.UpperTail(4, 100).MaterialError);
        Assert.True(Estimate.UpperTail(0, 100).MaterialError);
        Assert.True(Estimate.UpperTail(5, 100).MaterialError);
    }

    [Fact]
    public void NonfiniteDrawsKeepTheFitWithoutClaimingAccuracy()
    {
        var fit = new StationaryNormal(2, 6, 0).Measure(17, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, double.NaN, 11]);
        Assert.NotNull(fit.Failure);
        Assert.Null(fit.Accuracy);
        using var json = JsonDocument.Parse(fit.ToJson());
        Assert.Equal(17, json.RootElement.GetProperty("Seed").GetInt32());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Accuracy").ValueKind);
    }

    [Fact]
    public void DevelopmentRecordsRepeatWithoutClaimingNutsChecks()
    {
        var process = new StationaryNormal(4, 250, 0.6);
        var fit = process.Simulate(700001);
        var line = fit.ToJson();
        Assert.Equal(line, process.Simulate(700001).ToJson());
        Assert.NotEqual(fit.Diagnostics, process.Simulate(700002).Diagnostics);
        Assert.DoesNotContain('\n', line);
        using var json = JsonDocument.Parse(line);
        var row = json.RootElement;
        Assert.Equal(["Divergences", "MaximumDepthHits", "Ebfmi"],
            row.GetProperty("UnavailableChecks").EnumerateArray().Select(check => check.GetString()));
        Assert.Equal(fit.Process.FiniteMeanEss, row.GetProperty("Process").GetProperty("FiniteMeanEss").GetDouble());
        Assert.Equal(fit.Diagnostics.MeanEss, row.GetProperty("Diagnostics").GetProperty("MeanEss").GetDouble());
        Assert.Equal(fit.QuantityWarnings.Any, row.GetProperty("QuantityWarnings").GetProperty("Any").GetBoolean());
        var accuracy = row.GetProperty("Accuracy");
        Assert.Equal(fit.Accuracy!.MaterialError, accuracy.GetProperty("MaterialError").GetBoolean());
    }
}
