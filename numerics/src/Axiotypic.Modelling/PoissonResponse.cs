// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modelling;

public abstract partial class Response
{
    /// <summary>Copies non-negative counts, one per observation.</summary>
    public static PoissonResponse Poisson(ReadOnlySpan<int> counts) => Poisson<int>(counts);

    /// <summary>Copies integral counts and retains their missing coordinates.</summary>
    public static PoissonResponse Poisson<T>(ReadOnlySpan<T> counts) where T : struct, INumberBase<T>
        => new(Counts.Read("counts", counts));

    /// <summary>Snapshots a numeric series of counts.</summary>
    public static PoissonResponse Poisson<T>(IReadOnlySeries<T> counts) where T : struct, INumberBase<T>
        => new(Counts.Read("counts", counts));
}

/// <summary>Owned non-negative event counts with an independent missing-value mask.</summary>
public sealed class PoissonResponse : Response
{
    private readonly Counts _observations;

    internal PoissonResponse(Counts counts) : base(Family.Poisson, counts.Values.Length, counts.Name)
    {
        ArgumentOutOfRangeException.ThrowIfZero(Count);
        _observations = counts;
    }

    /// <summary>Gets event counts in row order. Consult Missing before using an entry.</summary>
    public ReadOnlySpan<int> Counts => _observations.Values;
    /// <summary>Gets the missing-count mask in row order.</summary>
    public ReadOnlySpan<bool> Missing => _observations.Missing;

    /// <summary>Returns log(y!) for a row, or NaN for a missing count.</summary>
    public double LogFactorial(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
        if (Missing[row])
        {
            return double.NaN;
        }

        var y = Counts[row];
        return y < 32 ? SmallLogFactorial(y) : y * (Math.Log(y) - 1) - LargeSaturated(y);
    }

    /// <summary>Returns the row log likelihood at the observed count, including the limit at zero.</summary>
    public double SaturatedLogLikelihood(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
        var y = (double)Counts[row];
        if (Missing[row])
        {
            return double.NaN;
        }

        return y >= 32 ? LargeSaturated(y)
            : y == 0 ? 0 : y * (Math.Log(y) - 1) - SmallLogFactorial((int)y);
    }

    private static double SmallLogFactorial(int count)
    {
        var value = 0.0;
        for (var j = 2; j <= count; j++)
        {
            value += Math.Log(j);
        }

        return value;
    }

    private static double LargeSaturated(double y)
    {
        // Cancel the leading terms of Stirling's expansion algebraically for large y.
        var q = 1 / (y * y);
        var correction = (1.0 / 12 - q * (1.0 / 360 - q * (1.0 / 1260 - q / 1680))) / y;
        return -0.5 * Math.Log(2 * Math.PI * y) - correction;
    }
}
