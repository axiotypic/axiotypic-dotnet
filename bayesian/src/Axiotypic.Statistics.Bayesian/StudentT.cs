// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent real values with heavier tails than a normal distribution.</summary>
/// <remarks>
/// Extreme observations are more likely than under a normal distribution with the same center and scale.
/// This can reduce the influence of an unusual observation on a fitted location. The scale sets the unit of distance.
/// With ν degrees of freedom and scale s, the mean is the location for ν &gt; 1 and the variance is s² ν / (ν − 2)
/// for ν &gt; 2. One degree of freedom gives a Cauchy distribution. PredictExpectedResponse throws
/// <see cref="ArithmeticException"/> if any row has no mean. Simulate needs no mean.
/// </remarks>
public sealed class StudentT : RealDistribution
{
    /// <summary>Specifies the degrees of freedom, location and scale, each common to all values or one per value.</summary>
    /// <param name="degreesOfFreedom">A positive number. Smaller values give heavier tails.</param>
    /// <param name="location">The median.</param>
    /// <param name="scale">The positive unit of distance from the median.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or the constant degrees of freedom or scale are not positive.
    /// </exception>
    public StudentT(DistributionInput degreesOfFreedom, DistributionInput location, DistributionInput scale)
        : base(degreesOfFreedom.Named(nameof(degreesOfFreedom)), location.Named(nameof(location)), scale.Named(nameof(scale)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(degreesOfFreedom));
        DistributionInputs.CheckPositive(Inputs[2], nameof(scale));
    }

    internal override string Name => "StudentT";
    internal override Support Support => Support.Real;
    internal override string Range => "finite";
    internal override Expr Mean => Expr.Binary(Operation.StudentTMean, Inputs[0], Inputs[1]);
    internal override string InputName => "degrees of freedom or scale";

    // The model compares the names of the inputs with those of the values, and not with any names of the sampled values.
    internal override (RealDistribution Standard, Expr Location, Expr Scale)? Standardize() =>
        (new StudentT(Inputs[0].WithoutDimension(), 0, 1), Inputs[1], Inputs[2]);

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(ObservedTerms(values));
        return (density, density);
    }

    internal override bool Contains(double value) => true;
    internal override Expr ObservedTerms(Expr observed) => Terms(observed, Operation.StudentT);

    internal Expr Terms(Expr x, Operation operation) =>
        new(operation, x.Length, x, Expr.Join(Inputs[0], Expr.Join(Inputs[1], Inputs[2])));

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[2] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var z = NormalDistribution.Standard.Sample(rng);
        return Math.FusedMultiplyAdd(z, Math.Exp(LogScale(inputs[0], inputs[2], rng)), inputs[1]);
    }

    // Divide a standard normal by the square root of an independent chi-square divided by ν.
    // The ratio under the root is gamma with shape and rate both ν / 2.
    internal static double LogScale(double degrees, double scale, IRandomSource rng)
    {
        var half = 0.5 * degrees;
        return Math.Log(scale) - (0.5 * Gamma.DrawLog(half, half, rng));
    }
}

internal static class StudentTKernels
{
    // These two operations occur only in the forward plan for expected responses.
    internal static void Mean(bool half, ReadOnlySpan<double> degrees, ReadOnlySpan<double> input, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var v = degrees[degrees.Length == 1 ? 0 : i];
            var value = input[input.Length == 1 ? 0 : i];
            output[i] = !(v > 1) ? double.NaN : half
                ? value * (2 * new StudentTFunction(v).Peak * (v / (v - 1))) : value;
        }
    }

    internal static void Evaluate(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> inputs, Span<double> output,
        ReadOnlySpan<double> upstream = default, Span<double> dx = default, Span<double> derivatives = default)
    {
        var log = node.Operation == Operation.HalfStudentTLog;
        var degrees = node.Right!.Left!.Length;
        var locations = node.Right.Right!.Left!.Length;
        var scales = degrees + locations;
        // The first valid row sets the terms that common degrees of freedom share.
        var peak = double.NaN;
        var peakSlope = double.NaN;
        // Constant degrees of freedom have a slot for a derivative too, but nothing reads it.
        var degreesVary = !derivatives.IsEmpty && node.Right.Left.Operation != Operation.Constant;
        for (var i = 0; i < x.Length; i++)
        {
            var j = degrees == 1 ? 0 : i;
            var k = locations == 1 ? degrees : degrees + i;
            var l = inputs.Length - scales == 1 ? scales : scales + i;
            var v = inputs[j];
            var s = inputs[l];
            if (!(v > 0 && s > 0))
            {
                output[i] = double.NaN;
                continue;
            }

            // For the half-t prior, x is the logarithm of the distance. If opposite signs make the
            // subtraction overflow, divide both operands by two and restore the factor after scaling.
            var distance = log ? Math.Exp(x[i]) : x[i] - inputs[k];
            var overflow = !log && double.IsInfinity(distance);
            if (overflow)
            {
                distance = (0.5 * x[i]) - (0.5 * inputs[k]);
            }

            var t = distance / s;
            if (overflow)
            {
                t *= 2;
            }

            var ratio = t / Math.Sqrt(v);
            var square = ratio * ratio;
            double tail, share, complement;
            if (log && !double.IsNormal(distance))
            {
                var power = (2 * (x[i] - Math.Log(s))) - Math.Log(v);
                var small = Math.Exp(-Math.Abs(power));
                tail = Math.Max(power, 0) + GammaFunctions.LogOnePlus(small);
                share = (power < 0 ? small : 1) / (1 + small);
                complement = (power < 0 ? 1 : small) / (1 + small);
            }
            else if (double.IsInfinity(square))
            {
                var logDistance = log ? x[i] : Math.Log(Math.Abs(distance)) + (overflow ? Math.Log(2) : 0);
                tail = (2 * (logDistance - Math.Log(s))) - Math.Log(v);
                share = 1;
                complement = 0;
            }
            else
            {
                share = square / (1 + square);
                complement = 1 / (1 + square);
                tail = upstream.IsEmpty || (degreesVary && share >= 0.5) ? GammaFunctions.LogOnePlus(square) : 0;
            }

            if (upstream.IsEmpty)
            {
                if (double.IsNaN(peak) || degrees != 1)
                {
                    // At the smallest ν, halving ν or forming its reciprocal can leave the range of a double.
                    peak = v < 1e-300 ? (0.5 * Math.Log(v)) - Math.Log(2) : Math.Log(new StudentTFunction(v).Peak);
                }

                output[i] = peak - Math.Log(s) - (0.5 * (v + 1) * tail) + (log ? x[i] + Math.Log(2) : 0);
                continue;
            }

            // share = t² / (ν + t²). The change of variables for the half-t adds one to the derivative.
            // Subtract the complement so a small ν still contributes when share rounds to one.
            var scaleScore = (v * share) - complement;
            var slope = square <= 1 ? ((t + (t / v)) * complement) / s
                : (v + 1) * share / distance * (overflow ? 0.5 : 1);
            if (!dx.IsEmpty)
            {
                dx[i] -= upstream[i] * (log ? scaleScore : slope);
            }

            if (!derivatives.IsEmpty)
            {
                derivatives[k] += upstream[i] * (log ? 0 : slope);
                derivatives[l] += VectorKernels.WeightedRatio(upstream[i], scaleScore, s);
            }

            if (degreesVary)
            {
                if (double.IsNaN(peakSlope) || degrees != 1)
                {
                    // The derivative of log(peak) is (ψ((ν+1)/2) - ψ(ν/2) - 1/ν) / 2.
                    // Keep both small differences when ν is large.
                    peakSlope = 0.5 * (GammaFunctions.DigammaErrorDifference(0.5 * v, 0.5)
                        - GammaFunctions.Deviance(1 / v, 1 + (1 / v)));
                }

                var difference = share < 0.5 ? -GammaFunctions.Deviance(-share, 1 - share) : share - tail;
                derivatives[j] += upstream[i] * (peakSlope + (0.5 * (difference + (share / v))));
            }
        }
    }
}
