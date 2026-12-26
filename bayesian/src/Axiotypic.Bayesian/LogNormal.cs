// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values whose logarithms are Gaussian.</summary>
/// <remarks>
/// With a log mean μ and a log standard deviation σ the median is exp(μ), the mean is exp(μ + σ² / 2) and the variance
/// is (exp(σ²) − 1) exp(2 μ + σ²). As a prior, the unconstrained coordinate is the logarithm. An observed value cannot be
/// 0, because a logarithm is never minus infinity.
/// </remarks>
public sealed class LogNormal : RealDistribution
{
    private readonly Normal _normal;
    private readonly Expr _logMean;
    private readonly Expr _logStandardDeviation;

    /// <summary>Specifies a fixed mean and positive standard deviation of the logarithm.</summary>
    /// <param name="logMean">The mean μ of the logarithm.</param>
    /// <param name="logStandardDeviation">The standard deviation σ of the logarithm.</param>
    public LogNormal(double logMean, double logStandardDeviation)
        : this(DistributionInputs.Constant(logMean, nameof(logMean)),
            DistributionInputs.Constant(logStandardDeviation, nameof(logStandardDeviation)))
    {
    }

    /// <summary>Specifies a mean and standard deviation of the logarithm that can depend on other parameters.</summary>
    /// <param name="logMean">The mean μ of the logarithm.</param>
    /// <param name="logStandardDeviation">The standard deviation σ of the logarithm.</param>
    public LogNormal(Expr logMean, Expr logStandardDeviation)
        : base((nameof(logMean), logMean), (nameof(logStandardDeviation), logStandardDeviation))
    {
        ArgumentNullException.ThrowIfNull(logMean);
        DistributionInputs.CheckPositive(logStandardDeviation, nameof(logStandardDeviation));
        _normal = new Normal(logMean, logStandardDeviation);
        _logMean = logMean;
        _logStandardDeviation = logStandardDeviation;
    }

    internal override string Name => "LogNormal";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override Expr Mean => Functions.Exp(_logMean + ((0.5 * _logStandardDeviation) * _logStandardDeviation));
    internal override string InputName => "scale";

    // The density of x has a factor 1 / x, and the change of variables d exp(u) / du = exp(u) cancels it.
    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(_normal.LogTerms(coordinates));

    internal override bool Contains(double value) => value > 0;

    internal override Expr ObservedTerms(Expr observed)
    {
        // The density of x is that of its logarithm times 1 / x.
        var logs = Expr.Constant(Array.ConvertAll(observed.Data!, Math.Log));
        return _normal.LogTerms(logs) - logs;
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => _normal.Accepts(inputs);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => _normal.Draw(inputs, rng);
}
