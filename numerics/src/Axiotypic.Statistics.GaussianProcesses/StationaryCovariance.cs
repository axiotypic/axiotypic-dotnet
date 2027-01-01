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
        LengthScaling.Validate(lengthScale, variance);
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

    // Training and prediction must use the same covariance. Keep the exponential factor for the
    // derivative during training, except in the tail where exp(−t) alone loses significant digits.
    internal double EvaluateFinite(double x, double y) =>
        EvaluateFinite(Kernel, x, y, LengthScale, Variance, out _);

    internal static double EvaluateFinite(GaussianProcessKernel kernel, double x, double y, double scale,
        double variance, out double decay)
    {
        var t = Exponent(kernel, x, y, scale, out var r);
        if (t <= 700)
        {
            decay = Math.Exp(-t);
            return variance * Math.Min(1, Polynomial(kernel, t) * decay);
        }

        decay = double.NaN;
        return Tail(kernel, r, t, variance, out _);
    }

    private static double Exponent(GaussianProcessKernel kernel, double x, double y, double scale, out double r)
    {
        r = Math.Abs(LengthScaling.Difference(x, y, scale));
        return kernel switch
        {
            GaussianProcessKernel.SquaredExponential => 0.5 * r * r,
            GaussianProcessKernel.Exponential => r,
            GaussianProcessKernel.Matern32 => Math.Sqrt(3) * r,
            _ => Math.Sqrt(5) * r,
        };
    }

    internal static double Polynomial(GaussianProcessKernel kernel, double t) => kernel switch
    {
        GaussianProcessKernel.Matern32 => 1 + t,
        GaussianProcessKernel.Matern52 => 1 + t + t * t / 3,
        _ => 1,
    };

    // The correlation is P(t) exp(−t). The chain rule gives its derivative with respect to log(scale)
    // as (P(t) − P′(t)) exp(−t) times t, or times 2t for the squared exponential.
    private static double Slope(GaussianProcessKernel kernel, double r, double t, double decay) => kernel switch
    {
        // r² can be representable even if t = r²/2 rounds to zero.
        GaussianProcessKernel.SquaredExponential => r * r * decay,
        GaussianProcessKernel.Exponential => t * decay,
        GaussianProcessKernel.Matern32 => t * t * decay,
        _ => t * t * (1 + t) * decay / 3,
    };

    private static double Tail(GaussianProcessKernel kernel, double r, double t, double variance, out double derivative)
    {
        // Even the largest variance rounds to zero past this point. Exclude infinite t from the polynomials.
        if (t > 1500)
        {
            derivative = 0;
            return 0;
        }

        // exp(−t) alone can round to zero before multiplication by the variance or a polynomial.
        var root = Math.Exp(-0.25 * t);
        derivative = Slope(kernel, r, t, root) * root * root * root;
        return variance * root * Polynomial(kernel, t) * root * root * root;
    }

    // In the tail, even the sensitivity times the correlation can underflow before
    // the variance and inverse length scale enter the derivative. Keep the powers
    // of two separate until each derivative has all its factors.
    internal static (double LengthScale, double Variance) TailDerivatives(GaussianProcessKernel kernel,
        double x, double y, double scale, double variance, double sensitivity)
    {
        var t = Exponent(kernel, x, y, scale, out var r);
        // Eight factors cover the range of three doubles and a subnormal result.
        // If even this root rounds to zero, no finite factors can restore the tail.
        var root = new Scaled(Math.Exp(-t / 8), 0).Normalize();
        if (root.Value == 0 || sensitivity == 0)
        {
            return default;
        }

        var square = root.Value * root.Value;
        var fourth = square * square;
        var weight = new Scaled(sensitivity, 0).Normalize();
        var decay = weight.Value * (fourth * fourth);
        var power = weight.Exponent + 8 * root.Exponent;
        var amplitude = new Scaled(variance, 0).Normalize();
        var slope = new Scaled(Slope(kernel, r, t, decay) * amplitude.Value, power + amplitude.Exponent);
        return (slope.Ratio(new Scaled(scale, 0)), Math.ScaleB(Polynomial(kernel, t) * decay, power));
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

    // Pass NaN to compute the exponential, or reuse it for the same kernel, inputs and scale.
    internal static double Correlation(GaussianProcessKernel kernel, double x, double y, double scale, ref double decay,
        out double derivative)
    {
        var t = Exponent(kernel, x, y, scale, out var r);
        if (t > 700)
        {
            return Tail(kernel, r, t, 1, out derivative);
        }

        decay = double.IsNaN(decay) ? Math.Exp(-t) : decay;
        derivative = Slope(kernel, r, t, decay);
        // Near coincident inputs the rounded Matérn polynomial times the exponential can exceed 1.
        return Math.Min(1, Polynomial(kernel, t) * decay);
    }
}
