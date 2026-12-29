// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Repeats each step of a proof from the margins alone, with public members only.</summary>
internal static class SupportProof
{
    /// <summary>Requires the witness and the weights to settle every active cell in opposite ways.</summary>
    internal static void Check(SupportResult.Found found, TableAxis[] axes, IReadOnlyCollection<int> active, params CountTable[] margins)
    {
        var shape = CountTable.Create(axes, new long[axes.Aggregate(1, (size, axis) => size * axis.LevelCount)]);
        var size = shape.Counts.Length;
        Assert.Equal(size, found.Cells.Length);
        Assert.Equal(size, found.Witness.Length);
        Assert.True(found.WitnessScale > 0);
        foreach (var margin in margins)
        {
            var sums = new BigInteger[margin.Counts.Length];
            for (var cell = 0; cell < size; cell++)
                sums[IndexOf(shape, cell, margin.Axes)] += found.Witness[cell];
            for (var i = 0; i < sums.Length; i++)
                Assert.Equal(found.WitnessScale * margin.Counts[i], sums[i]);
        }

        var weights = Weigh(shape, found.Exclusion, margins, out var total);
        Assert.Equal(0, total);
        var forced = new List<int>();
        for (var cell = 0; cell < size; cell++)
        {
            Assert.True(found.Witness[cell] >= 0);
            if (!active.Contains(cell))
            {
                Assert.Equal(CellSupport.Inactive, found.Cells[cell]);
                Assert.Equal(0, found.Witness[cell]);
                continue;
            }

            Assert.True(weights[cell] >= 0);
            Assert.NotEqual(found.Witness[cell] > 0, weights[cell] > 0);
            Assert.Equal(found.Witness[cell] > 0 ? CellSupport.Supported : CellSupport.ForcedZero, found.Cells[cell]);
            if (weights[cell] > 0)
                forced.Add(cell);
        }

        Assert.Equal(forced, found.ForcedZeros.ToArray());
        Assert.Equal(forced.Count == 0, found.Exclusion.Count == 0);
    }

    /// <summary>Requires a negative weighted total although no active cell has a negative weight.</summary>
    internal static void Check(SupportResult.Infeasible result, TableAxis[] axes, IReadOnlyCollection<int> active,
        params CountTable[] margins)
    {
        var shape = CountTable.Create(axes, new long[axes.Aggregate(1, (size, axis) => size * axis.LevelCount)]);
        var weights = Weigh(shape, result.Contradiction, margins, out var total);
        Assert.True(total < 0);
        Assert.All(active, cell => Assert.True(weights[cell] >= 0));
    }

    private static BigInteger[] Weigh(CountTable shape, IReadOnlyList<MarginWeight> proof, CountTable[] margins, out BigInteger total)
    {
        total = 0;
        var weights = new BigInteger[shape.Counts.Length];
        foreach (var item in proof)
        {
            Assert.NotEqual(0, item.Weight);
            var names = item.Axes.Select(axis => axis.Name).ToHashSet();
            // Two margins with the same axes can disagree. The total shows which of them the proof uses.
            var sources = names.Count == 0 ? margins[..1]
                : Array.FindAll(margins, margin => names.SetEquals(margin.Axes.Select(axis => axis.Name)));
            Assert.Contains(item.Total, sources.Select(margin => margin.Margin([.. item.Axes])[item.Cell]));
            total += item.Weight * item.Total;
            for (var cell = 0; cell < weights.Length; cell++)
            {
                if (IndexOf(shape, cell, item.Axes) == item.Cell)
                    weights[cell] += item.Weight;
            }
        }

        return weights;
    }

    private static int IndexOf(CountTable shape, int cell, IReadOnlyList<TableAxis> axes)
    {
        var levels = shape.GetCoordinates(cell);
        var index = 0;
        foreach (var axis in axes)
            index = (index * axis.LevelCount) + levels[shape.Axes.ToList().FindIndex(other => other.Name == axis.Name)];
        return index;
    }
}
