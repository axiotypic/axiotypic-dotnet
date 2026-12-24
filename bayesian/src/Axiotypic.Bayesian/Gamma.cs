// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values with a gamma distribution.</summary>
/// <remarks>
/// With shape a and rate b the mean is a / b and the variance is a / b². The rate is one over the scale, so pass 1 / s to
/// set a scale s, and a / m to set a mean m. As a prior, the unconstrained coordinate is the logarithm. An observed value
/// cannot be 0, where the density can be 0, finite or infinite, which depends on the shape.
/// </remarks>
public sealed class Gamma : RealDistribution
{
    private readonly Expr _shape;
    private readonly Expr _rate;

    /// <summary>Specifies a fixed positive shape and rate.</summary>
    /// <param name="shape">The shape a. The standard deviation is the mean divided by its square root.</param>
    /// <param name="rate">The rate b, which is one over the scale. Raising it lowers the values.</param>
    public Gamma(double shape, double rate)
        : this(DistributionInputs.Constant(shape, nameof(shape)), DistributionInputs.Constant(rate, nameof(rate)))
    {
    }

    /// <summary>Specifies a positive shape and rate that can depend on other parameters.</summary>
    /// <param name="shape">The shape a. The standard deviation is the mean divided by its square root.</param>
    /// <param name="rate">The rate b, which is one over the scale. Raising it lowers the values.</param>
    public Gamma(Expr shape, Expr rate) : base(shape, rate)
    {
        DistributionInputs.CheckPositive(shape, nameof(shape));
        DistributionInputs.CheckPositive(rate, nameof(rate));
        _shape = shape;
        _rate = rate;
    }

    internal override string Name => "Gamma";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override Expr Mean => _shape / _rate;
    internal override string InputName => "shape or rate";

    // A small shape often gives values that are too small for a double. A 0 would look like a value that cannot occur.
    internal override bool RefusesRoundingToZero => true;

    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(LogTerms(coordinates));

    internal override bool Contains(double value) => value > 0;

    internal override Expr ObservedTerms(Expr observed)
    {
        // The density of x is that of its logarithm times 1 / x.
        var logs = Expr.Constant(Array.ConvertAll(observed.Data!, Math.Log));
        return LogTerms(logs) - logs;
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var (center, deviation) = rng.NextLogGamma(inputs[0]);
        return Math.Log(center) + deviation - Math.Log(inputs[1]);
    }

    // The product of the rate and the value has a rate of 1.
    private Expr LogTerms(Expr logs)
    {
        var products = logs + Functions.Log(_rate);
        return GammaDensity.Instance.Of(Math.Max(products.Length, _shape.Length), products, _shape);
    }
}

/// <summary>
/// The log density of <c>w = ln x</c>, where x has a gamma distribution with a rate of one, and its derivatives.
/// </summary>
/// <remarks>
/// The formula a w - exp(w) - ln Γ(a) loses its digits as the shape a grows. With µ = x / a - 1 it is also
/// -a (µ - ln(1 + µ)) less what Stirling's formula leaves of ln Γ(a), and neither part has terms that cancel.
/// </remarks>
internal sealed class GammaDensity : RowFunction
{
    internal static readonly GammaDensity Instance = new();

    private GammaDensity()
    {
    }

    internal override void Evaluate(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        Span<double> output)
    {
        var remainder = 0.0;
        for (var i = 0; i < output.Length; i++)
        {
            var shape = y[y.Length == 1 ? 0 : i];
            if (shape is not (> 0 and < double.PositiveInfinity))
            {
                output[i] = double.NaN;
                continue;
            }

            if (i == 0 || y.Length != 1)
            {
                remainder = GammaFunctions.LogGammaRemainder(shape);
            }

            var log = x[x.Length == 1 ? 0 : i];
            var value = Math.Exp(log);
            var mu = (value - shape) / shape;
            output[i] = (IsNear(mu) ? -shape * GammaFunctions.Deviance(mu, value / shape)
                : shape - value + (shape * (log - Math.Log(shape)))) - remainder;
        }
    }

    internal override void AddDerivatives(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
    {
        var error = 0.0;
        for (var i = 0; i < upstream.Length; i++)
        {
            var shape = y[y.Length == 1 ? 0 : i];
            var log = x[x.Length == 1 ? 0 : i];
            var value = Math.Exp(log);
            if (!dx.IsEmpty)
            {
                dx[x.Length == 1 ? 0 : i] += upstream[i] * (shape - value);
            }

            if (!dy.IsEmpty)
            {
                if (i == 0 || y.Length != 1)
                {
                    error = GammaFunctions.DigammaError(shape);
                }

                var mu = (value - shape) / shape;
                var ratio = IsNear(mu) ? GammaFunctions.LogOnePlus(mu) : log - Math.Log(shape);
                dy[y.Length == 1 ? 0 : i] += upstream[i] * (ratio + error);
            }
        }
    }

    private static bool IsNear(double mu) => Math.Abs(mu) <= 0.5;
}
