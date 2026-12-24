// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>The log density of a Student t value with a location of zero and a scale of one, and its derivatives.</summary>
/// <remarks>
/// The formula has a difference of two log gamma values, which loses its digits as the degrees of freedom ν grow. The
/// parts here are differences that stay small, so the density stays accurate up to the normal limit.
/// </remarks>
internal static class StudentTDensity
{
    // The series below are accurate from this argument up.
    private const double SmallestSeriesArgument = 20;

    // Beyond this ratio of the size to √ν, 1 + ratio² rounds to ratio². Squaring a much larger one could overflow.
    private const double LargestRatio = 1e8;

    private const double LogSqrtTwoPi = 0.91893853320467274;

    private static readonly Terms s_ofValue = new(ofLogSize: false);
    private static readonly Terms s_ofLogSize = new(ofLogSize: true);
    private static readonly MeanSizeFunction s_mean = new(isSize: false,
        "The mean of a Student t distribution needs more than 1 degree of freedom in every draw.");
    private static readonly MeanSizeFunction s_meanSize = new(isSize: true,
        "The mean of a half-Student t distribution needs more than 1 degree of freedom in every draw.");
    private static readonly MeanSizeFunction s_cauchyMeanSize = new(isSize: true, "A half-Cauchy distribution has no mean.");

    /// <summary>Returns the log density of each value.</summary>
    internal static Expr OfValue(Expr values, Expr degreesOfFreedom) =>
        s_ofValue.Of(Math.Max(values.Length, degreesOfFreedom.Length), values, degreesOfFreedom);

    /// <summary>Returns the log density of <c>w = ln |t|</c>, including the change of variables.</summary>
    internal static Expr OfLogSize(Expr logSizes, Expr degreesOfFreedom) =>
        s_ofLogSize.Of(Math.Max(logSizes.Length, degreesOfFreedom.Length), logSizes, degreesOfFreedom);

    /// <summary>Returns the mean, which is zero, or no value for 1 degree of freedom or fewer.</summary>
    internal static Expr Mean(Expr degreesOfFreedom) => s_mean.Of(degreesOfFreedom.Length, degreesOfFreedom);

    /// <summary>Returns the mean of <c>|t|</c>, which has no value for 1 degree of freedom or fewer.</summary>
    internal static Expr MeanSize(Expr degreesOfFreedom) => s_meanSize.Of(degreesOfFreedom.Length, degreesOfFreedom);

    /// <summary>Returns the mean of the size of a Cauchy value, which never has a value. An error gives the reason.</summary>
    internal static Expr CauchyMeanSize() => s_cauchyMeanSize.Of(1, 1);

    /// <summary>
    /// Draws half the logarithm of a chi-squared value over its degrees of freedom. A normal value over the exponential
    /// of it is a Student t value.
    /// </summary>
    internal static double NextLogDivisor(IRandomSource rng, double degreesOfFreedom)
    {
        var shape = 0.5 * degreesOfFreedom;
        var (center, deviation) = rng.NextLogGamma(shape);
        return 0.5 * (BetaDensity.LogRatio(shape, center - shape, center) + deviation);
    }

    /// <summary>Gets the log density at zero, <c>ln Γ((ν + 1) / 2) - ln Γ(ν / 2) - ln(π ν) / 2</c>.</summary>
    private static double LogPeak(double degreesOfFreedom)
    {
        // With a = ν / 2, this is g(a) - ln(2π) / 2, where g(a) is ln Γ(a + 1/2) - ln Γ(a) - ln(a) / 2. Each step up
        // from a adds ln(a (a + 1) / (a + 1/2)²) / 2, which is never positive.
        var sum = 0.0;
        var a = 0.5 * degreesOfFreedom;
        for (; a < SmallestSeriesArgument; a++)
        {
            var odd = (2 * a) + 1;
            sum += a < 0.5 ? (0.5 * Math.Log(4 * a * (a + 1))) - Math.Log(odd)
                : 0.5 * GammaFunctions.LogOnePlus(-1 / (odd * odd));
        }

        // The terms of DLMF 5.11.8, https://dlmf.nist.gov/5.11.E8, with h = 1/2 less those with h = 0.
        var r = 1 / a;
        var s = r * r;
        var series = 691.0 / 180_224;
        series = (31.0 / 18_432) - (s * series);
        series = (17.0 / 14_336) - (s * series);
        series = (1.0 / 640) - (s * series);
        series = (1.0 / 192) - (s * series);
        series = (1.0 / 8) - (s * series);
        return sum - (r * series) - LogSqrtTwoPi;
    }

    /// <summary>Gets the derivative of <see cref="LogPeak"/>, which falls to zero as <c>1 / (4 ν²)</c>.</summary>
    private static double LogPeakDerivative(double degreesOfFreedom)
    {
        // Half the derivative of g. Each step up from a adds 1 / (2 a (a + 1) (2 a + 1)) to it, so no terms cancel.
        var sum = 0.0;
        var a = 0.5 * degreesOfFreedom;
        for (; a < SmallestSeriesArgument; a++)
        {
            sum += 1 / (2 * a * (a + 1) * ((2 * a) + 1));
        }

        var r = 1 / a;
        var s = r * r;
        var series = 691.0 / 16_384;
        series = (31.0 / 2_048) - (s * series);
        series = (17.0 / 2_048) - (s * series);
        series = (1.0 / 128) - (s * series);
        series = (1.0 / 64) - (s * series);
        series = (1.0 / 8) - (s * series);
        return 0.5 * (sum + (s * series));
    }

    private static bool IsValid(double degreesOfFreedom) => degreesOfFreedom is > 0 and < double.PositiveInfinity;

    private sealed class Terms(bool ofLogSize) : RowFunction
    {
        internal override void Evaluate(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
            Span<double> output)
        {
            double root = 0, peak = 0;
            for (var i = 0; i < output.Length; i++)
            {
                var nu = y[y.Length == 1 ? 0 : i];
                if (!IsValid(nu))
                {
                    output[i] = double.NaN;
                    continue;
                }

                if (i == 0 || y.Length != 1)
                {
                    (root, peak) = (Math.Sqrt(nu), LogPeak(nu));
                }

                var value = x[x.Length == 1 ? 0 : i];
                var ratio = Size(value) / root;
                var density = peak - (((0.5 * nu) + 0.5) * LogTail(value, nu, ratio));
                output[i] = ofLogSize ? density + value + Math.Log(2) : density;
            }
        }

        internal override void AddDerivatives(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
            ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
        {
            double root = 0, peak = 0;
            for (var i = 0; i < upstream.Length; i++)
            {
                var nu = y[y.Length == 1 ? 0 : i];
                if (i == 0 || y.Length != 1)
                {
                    (root, peak) = (Math.Sqrt(nu), dy.IsEmpty ? 0 : LogPeakDerivative(nu));
                }

                var value = x[x.Length == 1 ? 0 : i];
                var size = Size(value);
                var ratio = size / root;
                // Below 1 this is the squared ratio, and above it the reciprocal, so neither overflows.
                var near = ratio <= 1;
                var square = near ? ratio * ratio : 1 / ratio / ratio;
                if (!dx.IsEmpty)
                {
                    var slope = ofLogSize ? (near ? 1 - (nu * square) : square - nu) / (1 + square)
                        : near ? -(nu + 1) / nu * value / (1 + square)
                        : -(nu + 1) / value / (1 + square);
                    dx[x.Length == 1 ? 0 : i] += upstream[i] * slope;
                }

                if (!dy.IsEmpty)
                {
                    // The share is ratio² / (1 + ratio²). The logarithm of the tail less the share is never negative,
                    // and it is far smaller than either for a large ν.
                    var share = (near ? square : 1) / (1 + square);
                    var deviance = near ? GammaFunctions.Deviance(-share, 1 / (1 + square))
                        : LogTail(value, nu, ratio) - share;
                    dy[y.Length == 1 ? 0 : i] += upstream[i] * ((0.5 * share / nu) - (0.5 * deviance) + peak);
                }
            }
        }

        private double Size(double value) => ofLogSize ? Math.Exp(value) : Math.Abs(value);

        /// <summary>Gets <c>ln(1 + t² / ν)</c>, where the ratio is <c>|t| / √ν</c>.</summary>
        private double LogTail(double value, double nu, double ratio) => ratio <= LargestRatio
            ? GammaFunctions.LogOnePlus(ratio * ratio)
            : (2 * (ofLogSize ? value : Math.Log(Math.Abs(value)))) - Math.Log(nu);
    }

    // Only a prediction uses this, so it has no derivatives.
    private sealed class MeanSizeFunction(bool isSize, string reason) : RowFunction
    {
        internal override string MissingReason => reason;

        internal override void Evaluate(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
            Span<double> output)
        {
            for (var i = 0; i < output.Length; i++)
            {
                var nu = x[i];
                output[i] = !(nu > 1 && IsValid(nu)) ? double.NaN : !isSize ? 0 : 2 * Math.Exp(LogPeak(nu)) * (nu / (nu - 1));
            }
        }

        internal override void AddDerivatives(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
            ReadOnlySpan<double> y, Span<double> dx, Span<double> dy) => throw new NotSupportedException();
    }
}
