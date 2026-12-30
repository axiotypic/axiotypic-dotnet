// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent positive values whose logarithms are Gaussian.</summary>
/// <remarks>
/// For X with this distribution, ln(X) has mean μ and standard deviation σ. For example,
/// <c>new LogNormal(0, 1)</c> has median 1 and mean exp(1/2), about 1.65. Large values pull the mean upward.
/// In general the median is exp(μ), the mean is exp(μ + σ² / 2) and the variance is (exp(σ²) − 1) exp(2 μ + σ²).
/// A prior uses ln(X) as its coordinate. Observations must be strictly positive.
/// </remarks>
public sealed class LogNormal : RealDistribution
{
    private readonly Normal _normal;
    private readonly Expr _logMean;
    private readonly Expr _logStandardDeviation;

    /// <summary>Specifies the mean and positive standard deviation of the logarithm.</summary>
    /// <param name="logMean">The mean μ of the logarithm.</param>
    /// <param name="logStandardDeviation">The standard deviation σ of the logarithm.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or the constant standard deviation is not positive.
    /// </exception>
    public LogNormal(DistributionInput logMean, DistributionInput logStandardDeviation)
        : base(logMean.Named(nameof(logMean)), logStandardDeviation.Named(nameof(logStandardDeviation)))
    {
        _logMean = Inputs[0];
        _logStandardDeviation = Inputs[1];
        DistributionInputs.CheckPositive(_logStandardDeviation, nameof(logStandardDeviation));
        _normal = new Normal(_logMean, _logStandardDeviation);
    }

    internal override string Name => "LogNormal";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override Expr Mean => Functions.Exp(_logMean + ((0.5 * _logStandardDeviation) * _logStandardDeviation));
    internal override string InputName => "scale";

    // The density of x has a factor 1 / x, and the change of variables d exp(u) / du = exp(u) cancels it.
    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = _normal.LogTerms(coordinates);
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override bool Contains(double value) => value > 0;

    internal override Expr ObservedTerms(Expr observed)
    {
        // The density of x is that of its logarithm times 1 / x.
        var logs = observed.Operation == Operation.Constant
            ? Expr.Constant(Array.ConvertAll(observed.Data!, Math.Log)) : Functions.Log(observed);
        return _normal.LogTerms(logs) - logs;
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => _normal.Accepts(inputs);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => _normal.Draw(inputs, rng);
}
