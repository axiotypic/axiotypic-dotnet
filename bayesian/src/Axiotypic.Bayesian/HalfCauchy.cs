// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values that are the sizes of Cauchy values with a location of zero.</summary>
/// <remarks>
/// This is <see cref="HalfStudentT"/> with 1 degree of freedom. Half of the values are above the scale, and very large
/// values are common enough that neither the mean nor the variance exists. As a prior, the unconstrained coordinate is
/// the logarithm. An observed value can be exactly 0, where the density is highest.
/// </remarks>
public sealed class HalfCauchy : RealDistribution
{
    private readonly HalfStudentT _distribution;

    /// <summary>Specifies a fixed positive scale.</summary>
    /// <param name="scale">The scale, which is the median.</param>
    public HalfCauchy(double scale) : this(DistributionInputs.Constant(scale, nameof(scale)))
    {
    }

    /// <summary>Specifies a scale that can depend on other parameters.</summary>
    /// <param name="scale">The scale, which is the median.</param>
    public HalfCauchy(Expr scale) : this(new HalfStudentT(1, scale))
    {
    }

    private HalfCauchy(HalfStudentT distribution) : base(distribution.Inputs) => _distribution = distribution;

    internal override string Name => "HalfCauchy";
    internal override Support Support => _distribution.Support;
    internal override string Range => _distribution.Range;
    internal override string InputName => "scale";
    internal override Expr Mean => Inputs[1] * StudentTDensity.CauchyMeanSize();

    internal override Expr LogDensity(Expr coordinates, Expr values) => _distribution.LogDensity(coordinates, values);

    internal override bool Contains(double value) => _distribution.Contains(value);

    internal override Expr ObservedTerms(Expr observed) => _distribution.ObservedTerms(observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => _distribution.Accepts(inputs);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => _distribution.Draw(inputs, rng);
}
