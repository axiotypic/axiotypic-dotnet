// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The distribution of the absolute value of a normal draw with mean zero.</summary>
/// <remarks>
/// This is useful as a prior for an unknown standard deviation when small values are plausible.
/// The scale s is the standard deviation of the normal distribution before the sign is dropped. The mean is
/// s √(2 / π) and the variance is s² (1 − 2 / π). As a prior, the unconstrained coordinate is the logarithm. An observed
/// value can be exactly 0, where the density is highest.
/// </remarks>
public sealed class HalfNormal : RealDistribution
{
    private readonly Normal _normal;

    /// <summary>Specifies a positive scale.</summary>
    /// <param name="scale">The standard deviation before the sign is dropped.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or the constant scale is not positive.
    /// </exception>
    public HalfNormal(DistributionInput scale)
        : base(scale.Named(nameof(scale)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(scale));
        _normal = new Normal(0, Inputs[0]);
    }

    internal override string Name => "HalfNormal";
    internal override Support Support => Support.Positive;
    internal override string Range => "0 or more";
    internal override Expr Mean => Math.Sqrt(2 / Math.PI) * Inputs[0];
    internal override string InputName => "scale";

    // Each value has its own factor of two and its own change of variables, d exp(u) / du = exp(u).
    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(_normal.LogTerms(values)) + (coordinates.Length * Math.Log(2));
        return (density + Functions.Sum(coordinates), density);
    }

    // The density at 0 is finite, because it is twice that of the normal distribution.
    internal override bool Contains(double value) => value >= 0;

    internal override Expr ObservedTerms(Expr observed) => _normal.LogTerms(observed) + Math.Log(2);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.Log(inputs[0] * Math.Abs(NormalDistribution.Standard.Sample(rng)));
}
