// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent positive values with a gamma distribution.</summary>
/// <remarks>
/// For example, <c>new Gamma(shape: 2, rate: 4)</c> has mean 0.5. Doubling the rate halves the mean for the same shape.
/// For shape a and rate b, the mean is a / b and the variance is a / b². The scale is 1 / b. If you have a scale, use
/// <see cref="FromShapeAndScale"/>. A prior uses the logarithm as its coordinate. Observations must be positive because
/// the density at zero depends on the shape.
/// </remarks>
public sealed class Gamma : RealDistribution
{
    // The scale that the caller gave, or null if the caller gave the rate.
    private readonly Expr? _scale;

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

    /// <summary>Specifies the shape and scale, each common to all values or one per value.</summary>
    /// <param name="shape">The positive shape. A shape of one gives an <see cref="Exponential"/> distribution.</param>
    /// <param name="scale">
    /// The positive scale, in the units of the values. Doubling it doubles the mean. It is the reciprocal of the rate.
    /// </param>
    /// <returns>A gamma distribution with the given shape and a rate of 1 / scale.</returns>
    /// <remarks>
    /// For example, <c>Gamma.FromShapeAndScale(shape: 2, scale: 0.25)</c> is <c>new Gamma(shape: 2, rate: 4)</c>. Both
    /// have mean 0.5 and variance 0.125. For shape a and scale s, the mean is a s and the variance is a s².
    /// <para>
    /// The density uses the rate 1 / s, rounded to a double. The reciprocal of a scale below about 5.6e-309 is too large
    /// for a double. A constant scale that small throws. For an expression, a fit rejects the position, and a prior draw,
    /// a prediction or an update throws <see cref="ArithmeticException"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite, a constant is not positive, or the reciprocal of a constant scale is too large for a double.
    /// </exception>
    public static Gamma FromShapeAndScale(DistributionInput shape, DistributionInput scale) =>
        new(shape.Named(nameof(shape)), scale.Named(nameof(scale)));

    private Gamma((string Name, Expr Value) shape, (string Name, Expr Value) scale)
        : base([shape.Value, Rate(scale.Value, nameof(scale))], shape, scale)
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(shape));
        _scale = scale.Value;
    }

    private static Expr Rate(Expr scale, string parameter)
    {
        DistributionInputs.CheckPositive(scale, parameter);
        if (scale.Operation != Operation.Constant)
        {
            return 1 / scale;
        }

        // A constant rate gives the same graph as the constructor. The largest double has a reciprocal above zero, so only
        // overflow needs a check.
        var rates = Array.ConvertAll(scale.Data!, value => 1 / value);
        return Array.TrueForAll(rates, double.IsFinite)
            ? new Expr(Operation.Constant, rates.Length, data: rates)
            : throw new ArgumentOutOfRangeException(parameter, "The reciprocal of the scale is too large for a double.");
    }

    internal override string Name => "Gamma";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override Expr Mean => _scale is null ? Inputs[0] / Inputs[1] : Inputs[0] * _scale;
    internal override string InputName => _scale is null ? "shape or rate" : "shape or scale";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = Terms(coordinates, Operation.GammaLog);
        // The sampler adds log(x) for each positive value. Remove it before summing the declared density.
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override bool Contains(double value) => value > 0;

    internal override Expr ObservedTerms(Expr observed) => Terms(observed, Operation.GammaData);

    internal Expr Terms(Expr x, Operation operation) =>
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

/// <summary>Evaluates gamma and inverse gamma densities without subtracting large log gamma terms near the mean.</summary>
internal static class GammaKernels
{
    // For a prior, x holds u = log(value). The change of variables adds u to the log density.
    // Write z = rate * value. The transformed density is -R(a) - (z - a - a log(z/a)),
    // where R(a) = log Γ(a) - a log(a) + a. Both terms stay small near z = a.
    // An observed inverse gamma value has a gamma reciprocal, so it uses the same formula with z = b / value.
    // Each observed value then subtracts log(value) from the transformed density.
    internal static void Evaluate(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> inputs, Span<double> output,
        ReadOnlySpan<double> upstream = default, Span<double> dx = default, Span<double> derivatives = default)
    {
        var prior = node.Operation == Operation.GammaLog;
        var inverse = node.Operation == Operation.InverseGammaData;
        var split = node.Right!.Left!.Length;
        // The first valid row sets the terms that a common shape shares.
        var remainder = double.NaN;
        var digammaError = double.NaN;
        // A constant shape has a slot for a derivative too, but nothing reads it.
        var shapeVaries = !derivatives.IsEmpty && node.Right.Left.Operation != Operation.Constant;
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
            var z = inverse ? b / value : b * value;
            var excess = inverse ? InverseExcess(a, b, value, z) : Math.FusedMultiplyAdd(b, value, -a);
            var logRatio = 0.0;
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
            else if (shapeVaries || (upstream.IsEmpty && a != 1))
            {
                logRatio = double.IsNormal(z) ? BetaDensity.LogRatio(a, excess, z)
                    : (prior ? x[i] : inverse ? -Math.Log(value) : Math.Log(value)) + Math.Log(b) - Math.Log(a);
            }

            if (upstream.IsEmpty)
            {
                if (a != 1 && (double.IsNaN(remainder) || split != 1))
                {
                    remainder = GammaFunctions.LogGammaRemainder(a);
                }

                // At shape one this also gives the density at zero for an exponential observation.
                output[i] = a == 1 ? Math.Log(b) - z + (prior ? x[i] : inverse ? -2 * Math.Log(value) : 0)
                    : -remainder - BetaDensity.Misfit(a, excess, logRatio)
                        - (prior ? 0 : Math.Log(value));
                continue;
            }

            if (!dx.IsEmpty)
            {
                dx[i] -= upstream[i] * excess;
            }

            if (!derivatives.IsEmpty)
            {
                derivatives[k] -= VectorKernels.WeightedRatio(upstream[i], excess, b);
            }

            if (shapeVaries)
            {
                if (double.IsNaN(digammaError) || split != 1)
                {
                    digammaError = GammaFunctions.DigammaError(a);
                }

                derivatives[j] += upstream[i] * (logRatio + digammaError);
            }
        }
    }

    // Gets b / x - a, where z is the rounded b / x. When z is close to a, few digits of z - a are correct, but b - a x
    // rounds only once.
    private static double InverseExcess(double a, double b, double x, double z)
    {
        var excess = z - a;
        if (!(Math.Abs(excess) <= 0.5 * a))
        {
            return excess;
        }

        // Scale x to between 1/4 and 1/2. The product then cannot overflow, and b - a x is not lost below the smallest
        // double. A power of two changes no digits.
        var power = -Math.ILogB(x) - 2;
        x = Math.ScaleB(x, power);
        return Math.FusedMultiplyAdd(-a, x, Math.ScaleB(b, power)) / x;
    }
}
