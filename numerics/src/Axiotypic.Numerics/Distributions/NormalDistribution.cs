// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>The normal distribution, also called the Gaussian distribution.</summary>
public sealed class NormalDistribution : ContinuousDistribution
{
    /// <summary>Initializes a normal distribution from its mean and standard deviation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not finite, or the standard deviation is not positive
    /// and finite.</exception>
    public NormalDistribution(double mean, double standardDeviation)
    {
        if (!double.IsFinite(mean))
        {
            throw new ArgumentOutOfRangeException(nameof(mean), mean, "The value must be finite.");
        }

        if (!(standardDeviation > 0.0 && double.IsFinite(standardDeviation)))
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardDeviation), standardDeviation, "The value must be positive and finite.");
        }

        Mean = mean;
        StandardDeviation = standardDeviation;
    }

    /// <summary>Gets the distribution with a mean of zero and a standard deviation of one.</summary>
    public static NormalDistribution Standard { get; } = new(0.0, 1.0);

    /// <inheritdoc/>
    public override double Mean { get; }

    /// <inheritdoc/>
    public override double Variance => StandardDeviation * StandardDeviation;

    /// <inheritdoc/>
    public override double StandardDeviation { get; }

    private protected override double GetDensity(double x)
    {
        return NormalFunctions.Density(Standardize(x), StandardDeviation);
    }

    private protected override double GetLogDensity(double x)
    {
        var z = Standardize(x);
        var halfSquare = Math.Abs(z) > NormalFunctions.LargeQuotient ? GetLargeHalfSquare(x) : 0.5 * z * z;
        return -halfSquare - Math.Log(StandardDeviation) - NormalFunctions.LogSqrtTwoPi;
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        var z = Standardize(x);
        var beyond = NormalFunctions.Tail(Math.Abs(z)) * whole;
        return z > 0.0 ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var z = NormalFunctions.UpperQuantile(probability);

        // The product alone can overflow.
        return Math.FusedMultiplyAdd(StandardDeviation, upper ? z : -z, Mean);
    }

    private protected override bool TrySampleMany(Span<double> destination, IRandomSource rng)
    {
        if (!NormalFunctions.HasFastQuantiles)
        {
            return false;
        }

        Span<double> block = stackalloc double[NormalFunctions.QuantileBlock];
        while (!destination.IsEmpty)
        {
            var count = Math.Min(block.Length, destination.Length);
            rng.FillOpen(block[..count]);
            NormalFunctions.UpperQuantiles(block, count);
            for (var i = 0; i < count; i++)
            {
                destination[i] = Math.FusedMultiplyAdd(StandardDeviation, -block[i], Mean);
            }

            destination = destination[count..];
        }

        return true;
    }

    private double GetLargeHalfSquare(double x)
    {
        // Halving everything keeps a difference that overflows in range. It is exact for numbers that large.
        var unit = double.IsInfinity(x - Mean) ? 0.5 : 1.0;
        var (value, mean) = (unit * x, unit * Mean);
        var difference = value - mean;

        // The rounding error of an infinite difference is not a number.
        return double.IsInfinity(difference) ? double.PositiveInfinity : NormalFunctions.LargeHalfSquare(
            difference,
            FloatingPointSummation<double>.RoundingError(value, -mean, difference),
            unit * StandardDeviation);
    }

    private double Standardize(double x)
    {
        var difference = x - Mean;

        return double.IsInfinity(difference)
            ? 2.0 * (((0.5 * x) - (0.5 * Mean)) / StandardDeviation)
            : difference / StandardDeviation;
    }
}
