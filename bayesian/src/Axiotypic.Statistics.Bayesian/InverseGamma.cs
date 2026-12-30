// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent positive values whose reciprocals have a gamma distribution.</summary>
/// <remarks>
/// For shape a and scale b, the density at x is proportional to x^(−a − 1) exp(−b / x). It falls to zero very fast as x
/// approaches zero, so this is a useful prior for a length scale that cannot be tiny. The other tail is long. Beyond a
/// large x, the probability falls only as x^(−a).
/// <para>
/// The mode is b / (a + 1). The mean is b / (a − 1) for a &gt; 1, and the variance is b² / ((a − 1)² (a − 2)) for a &gt; 2.
/// With a smaller shape that moment does not exist, because its integral is infinite. PredictExpectedResponse then throws
/// <see cref="ArithmeticException"/>. Simulate needs no mean. An average of draws is always a number, but without a mean
/// it does not settle as you add draws. Use quantiles instead.
/// </para>
/// <para>
/// With a shape far below one, a draw can be too large for a double. It then throws <see cref="ArithmeticException"/>.
/// For a shape of 0.01 and a scale of 1, that happens for about one draw in 1,200.
/// </para>
/// <para>
/// For example, <c>new InverseGamma(3, 1)</c> has mean 0.5 and variance 0.25. The reciprocal of a value is
/// <see cref="Gamma"/> with the same shape, and with b as its rate. A prior uses the logarithm as its coordinate.
/// Observations must be strictly positive.
/// </para>
/// </remarks>
public sealed class InverseGamma : RealDistribution
{
    private readonly Gamma _reciprocal;

    /// <summary>Specifies the shape and scale, each common to all values or one per value.</summary>
    /// <param name="shape">The positive shape. A larger shape makes the upper tail shorter.</param>
    /// <param name="scale">The positive scale, in the units of the values. Doubling it doubles every quantile.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant is not positive.</exception>
    public InverseGamma(DistributionInput shape, DistributionInput scale)
        : base(shape.Named(nameof(shape)), scale.Named(nameof(scale)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(shape));
        DistributionInputs.CheckPositive(Inputs[1], nameof(scale));
        _reciprocal = new Gamma(Inputs[0], Inputs[1]);
    }

    internal override string Name => "InverseGamma";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";

    // At a shape of one or less the maximum is zero, and the division gives infinity, which a prediction refuses.
    internal override Expr Mean => Inputs[1] / Functions.Max(Inputs[0] - 1, 0);
    internal override string InputName => "shape or scale";

    // With a larger shape the mean exists, but it can be too large for a double. A shape that is not a number says nothing.
    internal override string? WhyNoMean(ReadOnlySpan<double> inputs) =>
        inputs[0] <= 1 ? "An inverse gamma distribution has a mean only if its shape is more than 1." : null;

    // The logarithm of the reciprocal is minus the coordinate. A change of sign does not stretch the scale, so both
    // logarithms have the same density.
    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = _reciprocal.Terms(-coordinates, Operation.GammaLog);
        // The sampler adds log(x) for each positive value. Remove it before summing the declared density.
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override bool Contains(double value) => value > 0;

    // Keep the values. Their reciprocals can overflow, and close values can share a logarithm.
    internal override Expr ObservedTerms(Expr observed) => _reciprocal.Terms(observed, Operation.InverseGammaData);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => _reciprocal.Accepts(inputs);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => -_reciprocal.Draw(inputs, rng);
}
