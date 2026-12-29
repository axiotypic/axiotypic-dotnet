// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent waiting times with a constant rate.</summary>
/// <remarks>
/// For example, if events occur independently at a constant rate of four per hour, the waiting time until
/// the next event has mean 1/4 hour, or 15 minutes.
/// This is <see cref="Gamma"/> with shape one. For rate b the mean is 1 / b and the variance is 1 / b².
/// A prior uses the logarithm as its coordinate. An observation can be zero, where the density is b.
/// </remarks>
public sealed class Exponential : RealDistribution
{
    private readonly Gamma _gamma;

    /// <summary>Specifies a rate, common to all values or one per value.</summary>
    /// <param name="rate">The positive rate, the reciprocal of the mean.</param>
    /// <exception cref="ArgumentNullException">The rate is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant is not positive.</exception>
    public Exponential(DistributionInput rate) : base(rate.Named(nameof(rate))) => _gamma = new Gamma(1, Inputs[0]);

    internal override string Name => "Exponential";
    internal override Support Support => Support.Positive;
    internal override string Range => "0 or more";
    internal override Expr Mean => _gamma.Mean;
    internal override string InputName => "rate";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values) =>
        _gamma.PriorTerms(coordinates, values);
    internal override bool Contains(double value) => value >= 0;
    internal override Expr ObservedTerms(Expr observed) => _gamma.ObservedTerms(observed);
    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0;
    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => Gamma.DrawLog(1, inputs[0], rng);
}
