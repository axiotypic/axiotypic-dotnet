// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent real values with heavier tails than a normal distribution, also called Student's t.</summary>
/// <remarks>
/// The degrees of freedom ν say how heavy the tails are. With 1 this is a Cauchy distribution, and as ν grows it
/// approaches a normal distribution. The location is the center and the median. The scale s is not the standard
/// deviation. The mean is the location if ν is more than 1, and does not exist otherwise. The variance is
/// s² ν / (ν − 2) if ν is more than 2.
/// </remarks>
public sealed class StudentT : RealDistribution
{
    private readonly Expr _degreesOfFreedom;
    private readonly Expr _location;
    private readonly Expr _scale;

    /// <summary>Specifies fixed degrees of freedom, a location and a positive scale.</summary>
    /// <param name="degreesOfFreedom">The degrees of freedom ν, which are positive and can be a fraction.</param>
    /// <param name="location">The center of the values.</param>
    /// <param name="scale">The scale s, which is not the standard deviation.</param>
    public StudentT(double degreesOfFreedom, double location, double scale)
        : this(DistributionInputs.Constant(degreesOfFreedom, nameof(degreesOfFreedom)),
            DistributionInputs.Constant(location, nameof(location)), DistributionInputs.Constant(scale, nameof(scale)))
    {
    }

    /// <summary>Specifies degrees of freedom, a location and a scale that can depend on other parameters.</summary>
    /// <param name="degreesOfFreedom">The degrees of freedom ν, which are positive and can be a fraction.</param>
    /// <param name="location">The center of the values.</param>
    /// <param name="scale">The scale s, which is not the standard deviation.</param>
    public StudentT(Expr degreesOfFreedom, Expr location, Expr scale) : base(degreesOfFreedom, location, scale)
    {
        DistributionInputs.CheckPositive(degreesOfFreedom, nameof(degreesOfFreedom));
        ArgumentNullException.ThrowIfNull(location);
        DistributionInputs.CheckPositive(scale, nameof(scale));
        _degreesOfFreedom = degreesOfFreedom;
        _location = location;
        _scale = scale;
    }

    internal override string Name => "StudentT";
    internal override Support Support => Support.Real;
    internal override string Range => "finite";
    internal override string InputName => "degrees of freedom or scale";

    // Adding zero times the mean size gives the location, or no value where the mean does not exist.
    internal override Expr Mean => _location + (0 * StudentTDensity.MeanSize(_degreesOfFreedom));

    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(LogTerms(values));

    internal override bool Contains(double value) => true;

    internal override Expr ObservedTerms(Expr observed) => LogTerms(observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[2] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var z = NormalDistribution.Standard.Sample(rng);
        return Math.FusedMultiplyAdd(inputs[2], z * Math.Exp(-StudentTDensity.NextLogDivisor(rng, inputs[0])), inputs[1]);
    }

    private Expr LogTerms(Expr values) =>
        StudentTDensity.OfValue((values - _location) / _scale, _degreesOfFreedom) - Functions.Log(_scale);
}
