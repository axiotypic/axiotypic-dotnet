// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values that are the sizes of Student t values with a location of zero.</summary>
/// <remarks>
/// The degrees of freedom ν say how heavy the upper tail is. With 1 this is <see cref="HalfCauchy"/>, and as ν grows it
/// approaches <see cref="HalfNormal"/>. The scale is that of the Student t distribution before the sign is dropped. The
/// mean exists if ν is more than 1, and the variance if ν is more than 2. As a prior, the unconstrained coordinate is
/// the logarithm. An observed value can be exactly 0, where the density is highest.
/// </remarks>
public sealed class HalfStudentT : RealDistribution
{
    private readonly Expr _degreesOfFreedom;
    private readonly Expr _scale;

    /// <summary>Specifies fixed degrees of freedom and a positive scale.</summary>
    /// <param name="degreesOfFreedom">The degrees of freedom ν, which are positive and can be a fraction.</param>
    /// <param name="scale">The scale, which is not the standard deviation.</param>
    public HalfStudentT(double degreesOfFreedom, double scale)
        : this(DistributionInputs.Constant(degreesOfFreedom, nameof(degreesOfFreedom)),
            DistributionInputs.Constant(scale, nameof(scale)))
    {
    }

    /// <summary>Specifies degrees of freedom and a scale that can depend on other parameters.</summary>
    /// <param name="degreesOfFreedom">The degrees of freedom ν, which are positive and can be a fraction.</param>
    /// <param name="scale">The scale, which is not the standard deviation.</param>
    public HalfStudentT(Expr degreesOfFreedom, Expr scale) : base(degreesOfFreedom, scale)
    {
        DistributionInputs.CheckPositive(degreesOfFreedom, nameof(degreesOfFreedom));
        DistributionInputs.CheckPositive(scale, nameof(scale));
        _degreesOfFreedom = degreesOfFreedom;
        _scale = scale;
    }

    internal override string Name => "HalfStudentT";
    internal override Support Support => Support.Positive;
    internal override string Range => "0 or more";
    internal override string InputName => "degrees of freedom or scale";
    internal override Expr Mean => _scale * StudentTDensity.MeanSize(_degreesOfFreedom);

    // The logarithm of a value over the scale keeps its digits where the ratio itself would overflow or round to zero.
    internal override Expr LogDensity(Expr coordinates, Expr values) =>
        Functions.Sum(StudentTDensity.OfLogSize(coordinates - Functions.Log(_scale), _degreesOfFreedom));

    // The density at 0 is finite, because it is twice that of the Student t distribution.
    internal override bool Contains(double value) => value >= 0;

    internal override Expr ObservedTerms(Expr observed) =>
        StudentTDensity.OfValue(observed / _scale, _degreesOfFreedom) - Functions.Log(_scale) + Math.Log(2);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var size = Math.Abs(NormalDistribution.Standard.Sample(rng));
        return Math.Log(inputs[1]) + Math.Log(size) - StudentTDensity.NextLogDivisor(rng, inputs[0]);
    }
}
