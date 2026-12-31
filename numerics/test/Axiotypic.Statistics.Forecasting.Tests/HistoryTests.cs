// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace Axiotypic.Statistics.Forecasting;

public sealed class HistoryTests
{
    [Fact]
    public void TheTotalKeepsSmallValuesWithoutAllocatingWhenTwoDoublesSuffice()
    {
        double[] values = [1e16, 1, -1e16];
        var before = AllocationCounter.Start();
        var result = History.Sum(values);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(1, result);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void ASubtotalCanOverflowWhenTheTotalFits()
    {
        const double Max = double.MaxValue;
        Assert.Equal(double.Epsilon, History.Sum([Max, Max, double.Epsilon, -Max, -Max]));
        Assert.Equal(double.PositiveInfinity, History.Sum([Max, Max]));
        Assert.True(double.IsNaN(History.Sum([Max, Max, double.NaN])));
    }
}
