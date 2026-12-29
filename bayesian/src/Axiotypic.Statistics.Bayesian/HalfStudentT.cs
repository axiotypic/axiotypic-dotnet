// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent magnitudes of Student t values centered at zero.</summary>
/// <remarks>
/// One degree of freedom gives a half-Cauchy distribution. A prior uses the logarithm as its coordinate.
/// An observation can be zero. PredictExpectedResponse throws <see cref="ArithmeticException"/> for one degree of freedom
/// or fewer, where there is no finite mean. Simulate needs no mean.
/// </remarks>
public sealed class HalfStudentT : RealDistribution
{
    private readonly StudentT _student;

    /// <summary>Specifies the degrees of freedom and scale, each common to all values or one per value.</summary>
    /// <param name="degreesOfFreedom">A positive number. Smaller values give heavier tails.</param>
    /// <param name="scale">The positive scale before the sign is dropped.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant is not positive.</exception>
    public HalfStudentT(DistributionInput degreesOfFreedom, DistributionInput scale)
        : base(degreesOfFreedom.Named(nameof(degreesOfFreedom)), scale.Named(nameof(scale)))
        => _student = new StudentT(Inputs[0], 0, Inputs[1]);

    internal override string Name => "HalfStudentT";
    internal override Support Support => Support.Positive;
    internal override string Range => "0 or more";
    internal override Expr Mean => Expr.Binary(Operation.HalfStudentTMean, Inputs[0], Inputs[1]);
    internal override string InputName => _student.InputName;

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = _student.Terms(coordinates, Operation.HalfStudentTLog);
        // Keep the factor of two for the positive half on both scales.
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override bool Contains(double value) => value >= 0;
    internal override Expr ObservedTerms(Expr observed) => _student.ObservedTerms(observed) + Math.Log(2);
    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.Log(Math.Abs(NormalDistribution.Standard.Sample(rng))) + StudentT.LogScale(inputs[0], inputs[1], rng);
}
