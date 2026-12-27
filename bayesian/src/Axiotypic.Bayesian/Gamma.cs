// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent positive values with a gamma distribution.</summary>
/// <remarks>
/// For shape a and rate b, the mean is a / b and the variance is a / b². The scale is 1 / b. A prior uses the
/// logarithm as its coordinate. Observations must be positive because the density at zero depends on the shape.
/// </remarks>
public sealed class Gamma : RealDistribution
{
    /// <summary>Specifies the shape and rate, each common to all values or one per value.</summary>
    /// <param name="shape">The positive shape. A shape of one gives an <see cref="Exponential"/> distribution.</param>
    /// <param name="rate">The positive rate, the reciprocal of the scale.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant is not positive.</exception>
    public Gamma(DistributionInput shape, DistributionInput rate)
        : base(shape.Named(nameof(shape)), rate.Named(nameof(rate)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(shape));
        DistributionInputs.CheckPositive(Inputs[1], nameof(rate));
    }

    internal override string Name => "Gamma";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override Expr Mean => Inputs[0] / Inputs[1];
    internal override string InputName => "shape or rate";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = Terms(coordinates, Operation.GammaLog);
        // The sampler adds log(x) for each positive value. Remove it before summing the declared density.
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override bool Contains(double value) => value > 0;

    internal override Expr ObservedTerms(Expr observed) => Terms(observed, Operation.GammaData);

    private Expr Terms(Expr x, Operation operation) =>
        new(operation, x.Length, x, Expr.Join(Inputs[0], Inputs[1]));

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        DrawLog(inputs[0], inputs[1], rng);

    internal static double DrawLog(double shape, double rate, IRandomSource rng)
    {
        var (center, deviation) = rng.NextLogGamma(shape);
        return BetaDensity.LogRatio(rate, center - rate, center) + deviation;
    }
}

/// <summary>Independent waiting times with a constant rate.</summary>
/// <remarks>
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

/// <summary>Evaluates gamma densities without subtracting large log gamma terms near the mean.</summary>
internal static class GammaKernels
{
    // For a prior, x holds u = log(value). The change of variables adds u to the log density.
    // Write z = rate * value. The transformed density is -R(a) - (z - a - a log(z/a)),
    // where R(a) = log Γ(a) - a log(a) + a. Both terms stay small near z = a.
    internal static void Evaluate(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> inputs, Span<double> output,
        ReadOnlySpan<double> upstream = default, Span<double> dx = default, Span<double> derivatives = default)
    {
        var prior = node.Operation == Operation.GammaLog;
        var split = node.Right!.Left!.Length;
        for (var i = 0; i < x.Length; i++)
        {
            var j = split == 1 ? 0 : i;
            var k = inputs.Length - split == 1 ? split : split + i;
            var a = inputs[j];
            var b = inputs[k];
            if (!(a > 0 && b > 0))
            {
                output[i] = double.NaN;
                continue;
            }

            var value = prior ? Math.Exp(x[i]) : x[i];
            var z = b * value;
            var excess = Math.FusedMultiplyAdd(b, value, -a);
            var logRatio = BetaDensity.LogRatio(a, excess, z);
            if (prior && (!double.IsNormal(value) || Math.Abs(excess) <= 0.5 * a))
            {
                // exp(u) can round to one, zero or infinity while the product or its logarithm still matters.
                logRatio = x[i] + BetaDensity.LogRatio(a, b - a, b);
                if (!double.IsNormal(value))
                {
                    z = Math.Exp(x[i] + Math.Log(b));
                }

                // exp(d) - 1 = 2 sinh(d/2) exp(d/2), even for d too small to change one.
                excess = Math.Abs(logRatio) < 1
                    ? a * (2 * Math.Sinh(0.5 * logRatio) * Math.Exp(0.5 * logRatio)) : z - a;
            }
            else if (!double.IsNormal(z))
            {
                logRatio = (prior ? x[i] : Math.Log(value)) + Math.Log(b) - Math.Log(a);
            }

            if (upstream.IsEmpty)
            {
                // At shape one this also gives the density at zero for an exponential observation.
                output[i] = a == 1 ? Math.Log(b) - z + (prior ? x[i] : 0)
                    : -GammaFunctions.LogGammaRemainder(a) - BetaDensity.Misfit(a, excess, logRatio)
                        - (prior ? 0 : Math.Log(value));
                continue;
            }

            if (!dx.IsEmpty)
            {
                dx[i] -= upstream[i] * excess;
            }

            if (!derivatives.IsEmpty)
            {
                derivatives[j] += upstream[i] * (logRatio + GammaFunctions.DigammaError(a));
                derivatives[k] -= upstream[i] * (excess / b);
            }
        }
    }
}
