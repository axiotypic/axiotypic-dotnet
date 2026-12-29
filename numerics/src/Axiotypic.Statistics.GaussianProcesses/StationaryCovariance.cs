// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>A one-dimensional stationary kernel parameterized by length scale and marginal variance.</summary>
/// <remarks>Rasmussen and Williams (2006), Gaussian Processes for Machine Learning, chapter 4.</remarks>
public sealed class StationaryCovariance
{
    /// <summary>Creates a kernel with finite, strictly positive scale and variance.</summary>
    /// <param name="lengthScale">The distance scale in input units.</param>
    /// <param name="variance">The covariance of a point with itself. It must be greater than zero.</param>
    /// <param name="kernel">The covariance family. The default is squared exponential.</param>
    /// <remarks>
    /// Name both arguments, as in <c>new StationaryCovariance(lengthScale: 3, variance: 2)</c>.
    /// <see cref="Kernels.SquaredExponential"/> takes the variance first.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length scale or variance is not finite and positive, or
    /// the kernel is not a defined value.</exception>
    public StationaryCovariance(double lengthScale, double variance,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential)
    {
        LengthScaling.Validate(lengthScale);
        if (!double.IsFinite(variance) || variance <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variance), variance, "Variance must be finite and positive.");
        }

        if (!Enum.IsDefined(kernel))
        {
            throw new ArgumentOutOfRangeException(nameof(kernel), kernel, "The covariance family is not supported.");
        }

        LengthScale = lengthScale;
        Variance = variance;
        Kernel = kernel;
    }

    /// <summary>Gets the distance scale in input units.</summary>
    public double LengthScale { get; }
    /// <summary>Gets the latent marginal variance, excluding noise and jitter.</summary>
    public double Variance { get; }
    /// <summary>Gets the covariance family.</summary>
    public GaussianProcessKernel Kernel { get; }

    /// <summary>Evaluates the covariance between two finite input coordinates.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    public double Evaluate(double x, double y)
    {
        CheckInput(x, nameof(x));
        CheckInput(y, nameof(y));
        return EvaluateFinite(x, y);
    }

    /// <summary>Fills a symmetric training covariance without observation noise or jitter.</summary>
    /// <remarks>The destination must have one row and one column per input and cannot overlap the inputs.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination has another shape, repeats an element or overlaps the inputs.</exception>
    public void Fill(ReadOnlySpan<double> inputs, TensorSpan<double> destination)
    {
        CheckInputs(inputs, nameof(inputs));
        MatrixOutput.Validate(destination, inputs.Length, inputs.Length);
        CheckOverlap(inputs, destination);
        for (var i = 0; i < inputs.Length; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                destination[i, j] = destination[j, i] = EvaluateFinite(inputs[i], inputs[j]);
            }
        }
    }

    /// <summary>Fills the rectangular cross-covariance indexed by [first, second].</summary>
    /// <remarks>The destination cannot overlap either set of inputs.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination has another shape, repeats an element or overlaps an input.</exception>
    public void Cross(ReadOnlySpan<double> first, ReadOnlySpan<double> second, TensorSpan<double> destination)
    {
        CheckInputs(first, nameof(first));
        CheckInputs(second, nameof(second));
        MatrixOutput.Validate(destination, first.Length, second.Length);
        CheckOverlap(first, destination);
        CheckOverlap(second, destination);
        for (var i = 0; i < first.Length; i++)
        {
            for (var j = 0; j < second.Length; j++)
            {
                destination[i, j] = EvaluateFinite(first[i], second[j]);
            }
        }
    }

    /// <summary>Writes the latent marginal variances without constructing a square matrix.</summary>
    /// <remarks>The destination must have at least one element per input and cannot overlap the inputs.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the inputs.</exception>
    public void Diagonal(ReadOnlySpan<double> inputs, Span<double> destination)
    {
        if (destination.Length < inputs.Length)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        CheckInputs(inputs, nameof(inputs));
        destination = destination[..inputs.Length];
        if (!inputs.IsEmpty)
        {
            MatrixOutput.Disjoint(new ReadOnlyTensorSpan<double>(inputs, [inputs.Length, 1]), destination);
        }

        destination.Fill(Variance);
    }

    // Both inputs must already have been checked for finiteness.
    internal double EvaluateFinite(double x, double y)
    {
        var r = Math.Abs(LengthScaling.Difference(x, y, LengthScale));
        var exponent = Kernel switch
        {
            GaussianProcessKernel.SquaredExponential => 0.5 * r * r,
            GaussianProcessKernel.Matern32 => Math.Sqrt(3) * r,
            _ => Math.Sqrt(5) * r,
        };
        if (exponent <= 700)
        {
            var decay = Math.Exp(-exponent);
            return Variance * (Kernel == GaussianProcessKernel.SquaredExponential
                ? decay : MaternCorrelation(Kernel, exponent, decay));
        }

        // Even the largest variance rounds to zero here. This also keeps an infinite distance out of the product below.
        if (exponent > 1500)
        {
            return 0;
        }

        // The exponential can lose precision or round to zero, but a large variance can bring the covariance back into
        // range. Multiply by its fourth root four times. A product before the last leaves the normal range only when the
        // covariance rounds to zero.
        var root = Math.Exp(-0.25 * exponent);
        var polynomial = Kernel switch
        {
            GaussianProcessKernel.SquaredExponential => 1,
            GaussianProcessKernel.Matern32 => 1 + exponent,
            _ => 1 + exponent + exponent * exponent / 3,
        };
        return Variance * root * polynomial * root * root * root;
    }

    private static void CheckInput(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The input must be finite.");
        }
    }

    private static void CheckInputs(ReadOnlySpan<double> values, string name)
    {
        foreach (var value in values)
        {
            CheckInput(value, name);
        }
    }

    private static void CheckOverlap(ReadOnlySpan<double> inputs, TensorSpan<double> destination)
    {
        // A tensor cannot view an empty span that has no storage.
        if (!inputs.IsEmpty)
        {
            MatrixOutput.Disjoint(new ReadOnlyTensorSpan<double>(inputs, [inputs.Length, 1]), destination);
        }
    }

    // Return d correlation / d log(length scale) alongside the correlation.
    internal static double Correlation(GaussianProcessKernel kernel, double x, double y, double scale, out double derivative)
    {
        var decay = double.NaN;
        return Correlation(kernel, x, y, scale, ref decay, out derivative);
    }

    // The exponential takes most of the time. Give NaN to compute it, or the one from a call with the same arguments.
    internal static double Correlation(GaussianProcessKernel kernel, double x, double y, double scale, ref double decay,
        out double derivative)
    {
        var r = Math.Abs(LengthScaling.Difference(x, y, scale));
        if (r > 800)
        {
            derivative = 0;
            return 0;
        }

        if (kernel == GaussianProcessKernel.SquaredExponential)
        {
            decay = double.IsNaN(decay) ? Math.Exp(-0.5 * r * r) : decay;
            derivative = r * r * decay;
            return decay;
        }

        var t = (kernel == GaussianProcessKernel.Matern32 ? Math.Sqrt(3) : Math.Sqrt(5)) * r;
        decay = double.IsNaN(decay) ? Math.Exp(-t) : decay;
        derivative = kernel == GaussianProcessKernel.Matern32 ? t * t * decay : t * t * (1 + t) * decay / 3;
        return MaternCorrelation(kernel, t, decay);
    }

    // For nearby inputs, rounding can take the Matérn 5/2 product just above 1. Limit both.
    private static double MaternCorrelation(GaussianProcessKernel kernel, double t, double decay) =>
        Math.Min(1, (kernel == GaussianProcessKernel.Matern32 ? 1 + t : 1 + t + t * t / 3) * decay);
}
