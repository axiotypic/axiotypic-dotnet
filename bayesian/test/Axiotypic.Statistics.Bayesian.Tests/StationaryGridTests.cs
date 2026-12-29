// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.WarningStudy;

public sealed class StationaryGridTests
{
    [Fact]
    public void EveryPrefixUsesTheStartOfEachStoredChain()
    {
        using var paths = new MemoryStream();
        var first = StationaryGrid.WritePath(paths, 17, 2, 0.5, [6, 10]);
        var rows = StationaryGrid.WritePath(paths, 18, 4, 0.6, [6, 8, 10]);
        Assert.Equal(0, first[0].ByteOffset);
        Assert.Equal(60 * sizeof(double), paths.Length);
        var full = new double[40];
        new StationaryNormal(4, 10, 0.6).Fill(full, new Philox(18));
        var bytes = paths.ToArray();
        Assert.Equal(3, rows.Length);
        foreach (var row in rows)
        {
            var process = row.Fit.Process;
            Assert.Equal(20 * sizeof(double), row.ByteOffset);
            var data = new double[process.Chains * process.Draws];
            using var packed = new MemoryStream();
            for (var i = 0; i < data.Length; i++)
            {
                var index = i / process.Draws * 10 + i % process.Draws;
                var word = bytes.AsSpan((int)row.ByteOffset + index * sizeof(double), sizeof(double));
                data[i] = BinaryPrimitives.ReadDoubleLittleEndian(word);
                Assert.Equal(full[index], data[i]);
                packed.Write(word);
            }

            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(packed.ToArray())), row.DrawsSha256);
            Assert.Equal(process.Measure(18, data).ToJson(), row.Fit.ToJson());
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(row, GridJson.Default.GridFit));
            Assert.Equal(row.Band, json.RootElement.GetProperty("Band").GetString());
        }
    }

    [Fact]
    public void BandsUseUnroundedValuesAndKeepMissingResultsSeparate()
    {
        var fit = new StationaryNormal(2, 10, 0).Simulate(18);
        string Band(double value) => GridSummary.BandOf(fit with
        {
            Diagnostics = fit.Diagnostics with { RankRHat = value },
        });

        Assert.Equal("Below 1", Band(double.BitDecrement(1)));
        Assert.Equal("[1, 1.01]", Band(1));
        Assert.Equal("[1, 1.01]", Band(1.01));
        Assert.Equal("(1.01, 1.05]", Band(double.BitIncrement(1.01)));
        Assert.Equal("(1.01, 1.05]", Band(1.05));
        Assert.Equal("Above 1.05", Band(double.BitIncrement(1.05)));
        Assert.Equal("Undefined", Band(double.NaN));
        Assert.Equal("Infinite", Band(double.PositiveInfinity));
        Assert.Equal("Unavailable", GridSummary.BandOf(new StationaryNormal(2, 3, 0).Simulate(19)));
    }

    [Fact]
    public void SummariesKeepBudgetsSeparateAndCountEachFitOncePerBreakdown()
    {
        var fit = new StationaryNormal(2, 10, 0).Simulate(18);
        var failing = fit with { Accuracy = null, Failure = "Nonfinite draw" };
        var fits = new[]
        {
            fit with { QuantityWarnings = new(true, false, false) },
            fit with { QuantityWarnings = new(true, true, false) },
            fit with { QuantityWarnings = new(false, true, true) },
            failing with { QuantityWarnings = new(true, true, true) },
            new StationaryNormal(2, 3, 0).Simulate(19),
            new StationaryNormal(4, 10, 0.5).Simulate(20),
        };
        var summaries = GridSummary.Group(fits).ToArray();
        var cells = summaries.Where(x => x.Band is null).ToArray();
        Assert.Equal(3, cells.Length);
        Assert.Equal(fits.Length, cells.Sum(x => x.Fits));
        Assert.Equal(fits.Length, summaries.Where(x => x.Band is not null).Sum(x => x.Quantities));
        var cell = Assert.Single(cells, x => x.Draws == 10 && x.Chains == 2);
        Assert.Equal(new WarningCounts(4, 4, 3, 3, 2, 2, 1, 2, 1, 1), cell.Warnings);
        Assert.Equal(1, cell.Failures);
        Assert.Equal(1, cell.UnknownAccuracy);
        Assert.Equal(3, cell.OnAccurate.Checked + cell.OnMaterialError.Checked);
        Assert.Equal(3, cell.Quantile95.Count);
        Assert.Equal(fit.Accuracy!.UpperTail.AbsoluteError, cell.UpperTail.MeanAbsoluteError!.Value, 14);
        var unavailable = Assert.Single(cells, x => x.Draws == 3);
        Assert.Equal(0, unavailable.Warnings.Checked);
        Assert.Null(unavailable.RankRHat.Median);
    }

    [Fact]
    public void AnUnscoredCellHasNoErrorEstimate()
    {
        var failed = new StationaryNormal(2, 6, 0).Measure(42, Enumerable.Repeat(double.NaN, 12).ToArray());
        var cell = Assert.Single(GridSummary.Group([failed]), x => x.Band is null);
        Assert.Equal(0, cell.Mean.Count);
        Assert.Null(cell.Mean.MeanAbsoluteError);
        Assert.Null(cell.UpperTail.Bias);
        Assert.Equal(1, cell.Warnings.AllThree);
    }
}
