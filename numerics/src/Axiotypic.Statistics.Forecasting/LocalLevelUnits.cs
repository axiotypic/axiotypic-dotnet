// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Observation units for estimating and averaging the variances of a changing level.</summary>
internal readonly record struct LocalLevelUnits(double Origin, int Exponent)
{
    internal static LocalLevelUnits FromHistory(ReadOnlySpan<double> history, int minimumCount, out int count)
    {
        History.ThrowIfInfinite(history, nameof(history));
        count = 0;
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        foreach (var reading in history)
        {
            if (!double.IsNaN(reading))
            {
                count++;
                minimum = Math.Min(minimum, reading);
                maximum = Math.Max(maximum, reading);
            }
        }

        if (count < minimumCount)
        {
            throw new ArgumentException($"The fit needs at least {minimumCount} known values.", nameof(history));
        }

        if (minimum == maximum)
        {
            throw new InvalidOperationException("A constant history has no positive scale.");
        }

        // An exact shift of all the readings must not change the units or the tolerance for a likelihood tie.
        var range = maximum - minimum;
        return new LocalLevelUnits(minimum, double.IsFinite(range) ? Math.ILogB(range) : 1024);
    }

    internal double Center(double value, int periods)
    {
        if (!double.IsFinite(value))
        {
            return value;
        }

        var sum = new ExactProductSum();
        sum.AddProduct(value, 1, -Exponent);
        sum.AddProduct(Origin, -periods, -Exponent);
        return sum.GetSum();
    }

    internal double Restore(double value, int periods)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(Origin, periods);
        sum.AddProduct(value, 1, Exponent);
        var result = sum.GetSum();
        return double.IsFinite(result) ? result : throw new OverflowException("The prediction is too large for a double.");
    }

    internal double RestoreVariance(double value, int divisorExponent = 0)
    {
        var power = 2 * Exponent - divisorExponent;
        var result = Math.ScaleB(value, power);
        if (!double.IsFinite(result) || Math.Abs(Math.ScaleB(result, -power) - value) > 1e-12 * value)
        {
            throw new OverflowException("The posterior variance cannot be represented with sufficient precision.");
        }

        return result;
    }

    private LevelInterval Restore(LevelInterval interval, int periods) =>
        new(Restore(interval.Mean, periods), Restore(interval.Lower, periods), Restore(interval.Upper, periods));

    internal LocalLevelRound Restore(LocalLevelRound round) => round with
    {
        LevelVariance = RestoreVariance(round.LevelVariance),
        MeasurementVariance = RestoreVariance(round.MeasurementVariance),
        Month = Restore(round.Month, 1),
        Year = Restore(round.Year, 12),
    };
}
