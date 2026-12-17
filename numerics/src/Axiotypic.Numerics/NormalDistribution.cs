// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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
        Scale = standardDeviation;
    }

    /// <summary>Gets the distribution with a mean of zero and a standard deviation of one.</summary>
    public static NormalDistribution Standard { get; } = new(0.0, 1.0);

    /// <inheritdoc/>
    public override double Mean { get; }

    /// <inheritdoc/>
    public override double Variance => Scale * Scale;

    private double Scale { get; }

    private protected override double GetDensity(double x)
    {
        return NormalFunctions.Gaussian((x - Mean) / Scale) / NormalFunctions.SqrtTwoPi / Scale;
    }

    private protected override (double Lower, double Upper) GetTails(double x)
    {
        var z = (x - Mean) / Scale;
        var beyond = NormalFunctions.Tail(Math.Abs(z));
        return z > 0.0 ? (1.0 - beyond, beyond) : (beyond, 1.0 - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var z = NormalFunctions.UpperQuantile(probability);
        return Mean + (Scale * (upper ? z : -z));
    }
}
