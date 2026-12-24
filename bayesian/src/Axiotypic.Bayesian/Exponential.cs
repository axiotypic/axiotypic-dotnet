// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values with an exponential distribution, such as waiting times.</summary>
/// <remarks>
/// This is <see cref="Gamma"/> with a shape of 1. With rate b the mean is 1 / b and the variance is 1 / b². The rate is one
/// over the scale. As a prior, the unconstrained coordinate is the logarithm. An observed value can be exactly 0, where
/// the density is highest.
/// </remarks>
public sealed class Exponential : RealDistribution
{
    private readonly Expr _rate;

    /// <summary>Specifies a fixed positive rate.</summary>
    /// <param name="rate">The rate b, which is one over the mean.</param>
    public Exponential(double rate) : this(DistributionInputs.Constant(rate, nameof(rate)))
    {
    }

    /// <summary>Specifies a rate that can depend on other parameters.</summary>
    /// <param name="rate">The rate b, which is one over the mean.</param>
    public Exponential(Expr rate) : base(rate)
    {
        DistributionInputs.CheckPositive(rate, nameof(rate));
        _rate = rate;
    }

    internal override string Name => "Exponential";
    internal override Support Support => Support.Positive;
    internal override string Range => "0 or more";
    internal override Expr Mean => 1 / _rate;
    internal override string InputName => "rate";

    // Each value has its own change of variables, d exp(u) / du = exp(u).
    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(ObservedTerms(values) + coordinates);

    internal override bool Contains(double value) => value >= 0;

    internal override Expr ObservedTerms(Expr observed) => Functions.Log(_rate) - (_rate * observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.Log(-Math.Log(rng.NextOpenDouble())) - Math.Log(inputs[0]);
}
