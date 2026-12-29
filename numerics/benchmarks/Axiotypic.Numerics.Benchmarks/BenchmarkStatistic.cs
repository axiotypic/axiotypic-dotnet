// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Numerics.Benchmarks;

internal static class BenchmarkStatistic
{
    internal static double MeanDifference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Stats.Mean(x) - Stats.Mean(y);
}
