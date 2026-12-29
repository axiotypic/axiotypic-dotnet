// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Computes the covariance of a random curve at two positions on a line.</summary>
/// <remarks>
/// <para>
/// A Gaussian process assigns a joint normal distribution to the curve's values at any finite set of inputs.
/// The covariance tells you how two values tend to vary together about their means. Here it is stationary,
/// so shifting both inputs by the same amount leaves the covariance unchanged.
/// </para>
/// <para>
/// Each <see cref="GaussianProcessKernel"/> starts at <see cref="Variance"/> when the inputs coincide and
/// falls toward zero as their distance grows. A larger <see cref="LengthScale"/> keeps values correlated
/// over longer distances. These covariances describe the curve before observing data. They exclude measurement
/// noise and any small diagonal adjustment used to stabilize a calculation (jitter).
/// </para>
/// <para>
/// The exponential covariance has a cusp where two inputs coincide, so it has no derivative there with respect to an
/// input. The derivatives of every family with respect to the length scale and the variance exist everywhere.
/// </para>
/// <para>
/// Use <see cref="Kernels"/> for inputs with several features or to add kernels.
/// For the formulas, see Rasmussen and Williams (2006),
/// <see href="https://gaussianprocess.org/gpml/chapters/RW4.pdf">chapter 4 of
/// Gaussian Processes for Machine Learning</see>.
/// </para>
/// </remarks>
/// <example>
/// For the default squared exponential kernel, points one length scale apart have correlation
/// exp(−½), about 0.607. Multiply by the variance to get their covariance.
/// <code>
/// using Axiotypic.Statistics.GaussianProcesses;
///
/// var curve = new StationaryCovariance(lengthScale: 3, variance: 2);
/// double same = curve.Evaluate(0, 0);     // 2
/// double apart = curve.Evaluate(0, 3);    // About 1.21306
/// double shifted = curve.Evaluate(7, 10); // Same distance, same covariance
/// </code>
/// </example>
public sealed class StationaryCovariance
{
    /// <summary>Creates a covariance function for a single real input.</summary>
    /// <param name="lengthScale">A finite, positive distance in the same units as the inputs.</param>
    /// <param name="variance">The finite, positive variance of the curve at any input.
    /// Square the standard deviation to get this value.</param>
    /// <param name="kernel">The shape of the covariance function. The default is squared exponential.</param>
    /// <remarks>
    /// Name both arguments, as in <c>new StationaryCovariance(lengthScale: 3, variance: 2)</c>.
    /// <see cref="Kernels.SquaredExponential"/> and <see cref="Kernels.Exponential"/> take the variance first.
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

    /// <summary>Gets the length scale in input units. Larger values make covariance fall more slowly.</summary>
    public double LengthScale { get; }

    /// <summary>Gets the variance of the curve at each input, excluding observation noise and jitter.</summary>
    public double Variance { get; }

    /// <summary>Gets the choice of covariance function.</summary>
    public GaussianProcessKernel Kernel { get; }

    /// <summary>Evaluates the covariance of the curve at two inputs.</summary>
    /// <param name="x">The first input position.</param>
    /// <param name="y">The second input position, in the same units as <paramref name="x"/>.</param>
    /// <returns>The covariance, between zero and <see cref="Variance"/> inclusive.
    /// For very distant inputs it can round to zero.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    public double Evaluate(double x, double y)
    {
        CheckInput(x, nameof(x));
        CheckInput(y, nameof(y));
        return EvaluateFinite(x, y);
    }

    /// <summary>Writes the symmetric covariance matrix for all pairs of inputs.</summary>
    /// <param name="inputs">The n input positions, in the order to use for both rows and columns.</param>
    /// <param name="destination">An n × n matrix. Entry [i, j] receives <c>Evaluate(inputs[i], inputs[j])</c>.
    /// Every diagonal entry is <see cref="Variance"/>, even when some inputs repeat.</param>
    /// <remarks>The matrix must have separate storage for each entry and share no elements with the inputs.
    /// All arguments are checked before writing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination has the wrong shape, repeats an element or
    /// overlaps the inputs.</exception>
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

    /// <summary>Writes the covariances between two sets of inputs, for example prediction and training positions.</summary>
    /// <param name="first">The m positions that index the rows.</param>
    /// <param name="second">The n positions that index the columns.</param>
    /// <param name="destination">An m × n matrix. Entry [i, j] receives <c>Evaluate(first[i], second[j])</c>.</param>
    /// <remarks>The matrix must have separate storage for each entry and share no elements with either input.
    /// All arguments are checked before writing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination has the wrong shape, repeats an element or
    /// overlaps an input.</exception>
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

    /// <summary>Writes just the diagonal of the matrix that <see cref="Fill"/> would produce.</summary>
    /// <param name="inputs">The input positions.</param>
    /// <param name="destination">A span with at least one element per input. The first <c>inputs.Length</c>
    /// elements receive <see cref="Variance"/>. Any remaining elements stay unchanged.</param>
    /// <remarks>Only the part written must be disjoint from the inputs. All arguments are checked before writing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite.</exception>
    /// <exception cref="ArgumentException">The destination is too short or the part to write overlaps
    /// the inputs.</exception>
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
            GaussianProcessKernel.Exponential => r,
            GaussianProcessKernel.Matern32 => Math.Sqrt(3) * r,
            _ => Math.Sqrt(5) * r,
        };
        if (exponent <= 700)
        {
            var decay = Math.Exp(-exponent);
            return Variance * (Kernel is GaussianProcessKernel.SquaredExponential or GaussianProcessKernel.Exponential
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
            GaussianProcessKernel.SquaredExponential or GaussianProcessKernel.Exponential => 1,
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

    // Return the correlation (covariance divided by variance) and its derivative with respect
    // to log(scale). By the chain rule, dr / d log(scale) = −r for r = |x − y| / scale.
    internal static double Correlation(GaussianProcessKernel kernel, double x, double y, double scale, out double derivative)
    {
        var decay = double.NaN;
        return Correlation(kernel, x, y, scale, ref decay, out derivative);
    }

    // Pass NaN to compute the exponential factor, or reuse it for the same kernel, inputs and scale.
    // The early return for distant inputs leaves decay unchanged.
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

        if (kernel == GaussianProcessKernel.Exponential)
        {
            decay = double.IsNaN(decay) ? Math.Exp(-r) : decay;
            derivative = r * decay;
            return decay;
        }

        var t = (kernel == GaussianProcessKernel.Matern32 ? Math.Sqrt(3) : Math.Sqrt(5)) * r;
        decay = double.IsNaN(decay) ? Math.Exp(-t) : decay;
        derivative = kernel == GaussianProcessKernel.Matern32 ? t * t * decay : t * t * (1 + t) * decay / 3;
        return MaternCorrelation(kernel, t, decay);
    }

    // For smoothness 3/2 and 5/2. For nearby inputs, rounding can take the second product just above 1. Limit both.
    private static double MaternCorrelation(GaussianProcessKernel kernel, double t, double decay) =>
        Math.Min(1, (kernel == GaussianProcessKernel.Matern32 ? 1 + t : 1 + t + t * t / 3) * decay);
}
