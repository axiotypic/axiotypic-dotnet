// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>A two-sided normal test of equality and an unpooled Wald interval without a continuity correction.</summary>
public sealed class ProportionDifference
{
    internal ProportionDifference(int a, int b, int c, int d, bool pooled, double level)
    {
        var critical = NormalDistribution.Standard.GetInterval(level).Upper;
        var first = (double)a + b;
        var second = (double)c + d;
        var total = first + second;
        Difference = (((long)a * d) - ((long)b * c)) / (first * second);
        var unpooled = Math.Sqrt(((a / first) * (b / first) / first) + ((c / second) * (d / second) / second));
        StandardError = pooled
            ? Math.Sqrt(((double)a + c) * ((double)b + d) / (total * first * second))
            : unpooled;
        Z = StandardError > 0 ? Difference / StandardError : double.NaN;
        PValue = double.IsNaN(Z) ? double.NaN : 2 * NormalDistribution.Standard.UpperProbability(Math.Abs(Z));
        var halfWidth = unpooled > 0 ? critical * unpooled : double.NaN;
        Interval = (Difference - halfWidth, Difference + halfWidth);
    }

    /// <summary>Gets the first proportion minus the second, or NaN for an empty row.</summary>
    public double Difference { get; }

    /// <summary>Gets the selected standard error under the test, or NaN for an empty row.</summary>
    public double StandardError { get; }

    /// <summary>Gets the signed normal statistic, or NaN for a missing or zero standard error.</summary>
    public double Z { get; }

    /// <summary>Gets the probability of an absolute statistic at least this large, or NaN when undefined.</summary>
    public double PValue { get; }

    /// <summary>Gets the unpooled interval, without clipping. Both limits are NaN for missing or zero variance.</summary>
    public (double Lower, double Upper) Interval { get; }
}
