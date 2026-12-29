// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Fixed sine waves on an interval whose weighted sum approximates a squared exponential Gaussian process.</summary>
/// <remarks>
/// <para>
/// For center c, half-width L and count m, basis function j = 1, …, m is
/// φⱼ(x) = sin(ωⱼ(x − c + L)) / √L with angular frequency ωⱼ = jπ / (2L). If z₁, …, zₘ are independent
/// standard normal values, the curve f(x) = Σⱼ wⱼ zⱼ φⱼ(x) has approximately the covariance of
/// <see cref="StationaryCovariance"/> with the length scale and variance that gave the weights w.
/// </para>
/// <para>
/// <b>Coefficient order.</b> Element j − 1 of the weights and column j − 1 of the basis matrix belong to ωⱼ, so
/// frequencies rise from the lowest. The first function has no zero inside the interval and is positive
/// there. Every function rises from zero at the lower end. Saved coefficients depend on this order and these signs,
/// and on the center, half-width and count. Saved values of z also need the length scale and variance of the same draw,
/// or the weights. If the count grows, the earlier functions stay the same.
/// </para>
/// <para>
/// <b>Error.</b> Let the inputs lie within r of the center, with r &lt; L. For length scale ℓ, the covariance differs
/// from the exact one by at most 2 × variance × (erfc(mπℓ / (√8 L)) + Σₙ exp(−2((L − r + 2nL) / ℓ)²)) for n = 0, 1, ….
/// A half-width of at least r + 2ℓ with a count of at least 2L / ℓ keeps this below 0.5% of the variance.
/// A half-width of at least r + 3ℓ with a count of at least 4L / ℓ keeps it below 10⁻⁷ of the variance.
/// These limits hold in exact arithmetic. Rounding adds an error that is usually far smaller, but it can exceed the
/// variance if the weights are subnormal.
/// </para>
/// <para>
/// <b>Where it fails.</b> If the length scale is short for the count, the waves are too slow to follow the
/// curve, and variance is lost. At a count of L / (2ℓ) the average variance over the interval is less than 57% of
/// the exact one. If the length scale is long for the gap between the inputs and the ends of the interval, the
/// curve is pulled to zero, because every function is zero at both ends. More functions do not correct that. When the
/// length scale is unknown, choose the half-width for the longest plausible value and the count for the shortest.
/// </para>
/// <para>
/// The functions and weights follow Riutort-Mayol, Bürkner, Andersen, Solin and Vehtari (2023), Practical Hilbert
/// space approximate Bayesian Gaussian processes for probabilistic programming, Statistics and Computing 33:17,
/// arXiv:2004.11408. The error bound adds two terms: the integral of the density above the last frequency, and the
/// copies of the kernel reflected in the ends that the Poisson summation formula gives for an unlimited count.
/// </para>
/// </remarks>
public sealed class HilbertSpaceBasis
{
    private const double HalfPi = Math.PI / 2;

    // (2π)^¼
    private const double RootPeriod = 1.5832334870861595;

    private readonly double _lower;
    private readonly double _upper;
    private readonly double _amplitude;

    /// <summary>Creates a basis on the interval from center − half-width to center + half-width.</summary>
    /// <param name="center">The middle of the interval, in input units.</param>
    /// <param name="halfWidth">The distance from the center to each end. Make it larger than the distance to the
    /// farthest input, including inputs for later predictions.</param>
    /// <param name="count">The number of basis functions.</param>
    /// <exception cref="ArgumentOutOfRangeException">The center or half-width is not finite, the half-width or count is
    /// not positive, or double precision cannot represent both ends or tell them from the center.</exception>
    public HilbertSpaceBasis(double center, double halfWidth, int count)
    {
        if (!double.IsFinite(center))
        {
            throw new ArgumentOutOfRangeException(nameof(center), center, "The center must be finite.");
        }

        _lower = center - halfWidth;
        _upper = center + halfWidth;
        if (!(_lower < center && center < _upper) || !double.IsFinite(_lower) || !double.IsFinite(_upper))
        {
            throw new ArgumentOutOfRangeException(nameof(halfWidth), halfWidth,
                "The half-width must be positive, and both ends must be finite and differ from the center.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        Center = center;
        HalfWidth = halfWidth;
        Count = count;
        _amplitude = 1 / Math.Sqrt(halfWidth);
    }

    /// <summary>Gets the middle of the interval.</summary>
    public double Center { get; }
    /// <summary>Gets the distance from the center to each end of the interval.</summary>
    public double HalfWidth { get; }
    /// <summary>Gets the number of basis functions.</summary>
    public int Count { get; }

    /// <summary>Evaluates the spectral density of the one-dimensional squared exponential kernel.</summary>
    /// <remarks>
    /// The density is S(ω) = variance × √(2π) × ℓ × exp(−½(ℓω)²), where ω is in radians per input unit and
    /// k(d) = (1/2π) ∫ S(ω) cos(ωd) dω over all real ω.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The frequency is not finite, or the length scale or variance is not
    /// finite and positive.</exception>
    /// <exception cref="OverflowException">The density exceeds the range of double precision.</exception>
    public static double SpectralDensity(double angularFrequency, double lengthScale, double variance)
    {
        if (!double.IsFinite(angularFrequency))
        {
            throw new ArgumentOutOfRangeException(nameof(angularFrequency), angularFrequency, "The frequency must be finite.");
        }

        CheckParameters(lengthScale, variance);

        // Riutort-Mayol et al., spectral density of the squared exponential kernel, in one dimension.
        // √S stays in the normal range wherever S does not round to zero.
        var root = Damp(RootPeriod * Math.Sqrt(variance), Math.Sqrt(lengthScale), Decay(lengthScale * angularFrequency));
        var density = root * root;
        return double.IsFinite(density) ? density : CheckResult(ExactDensity(angularFrequency, lengthScale, variance));
    }

    /// <summary>Writes the basis matrix, with one row per input and one column per basis function.</summary>
    /// <remarks>The destination can have any layout with separate storage for every element, such as a transposed view.
    /// Nothing is written if an argument is refused.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not a number or lies outside the interval. The ends,
    /// rounded to double precision, are inside it.</exception>
    /// <exception cref="ArgumentException">The destination has another shape, repeats an element or overlaps the inputs.</exception>
    public void Evaluate(ReadOnlySpan<double> inputs, TensorSpan<double> destination)
    {
        MatrixOutput.Validate(destination, inputs.Length, Count);
        if (inputs.IsEmpty)
        {
            return;
        }

        MatrixOutput.Disjoint(new ReadOnlyTensorSpan<double>(inputs, [inputs.Length, 1]), destination);
        foreach (var input in inputs)
        {
            if (!(input >= _lower && input <= _upper))
            {
                throw new ArgumentOutOfRangeException(nameof(inputs), input,
                    $"Every input must lie between {_lower:R} and {_upper:R}.");
            }
        }

        for (var i = 0; i < inputs.Length; i++)
        {
            // Near the center both distances to the ends can round to L, which would make every even-numbered
            // wave zero. Expand sin(jπ/2 + ωⱼ(x − c)) from the center. The waves repeat as cos, −sin, −cos, sin.
            var offset = inputs[i] - Center;
            if (Math.Abs(offset) <= HalfWidth / 2)
            {
                var relative = offset / HalfWidth;
                for (var j = 0; j < Count; j++)
                {
                    var angle = (j + 1.0) * relative / 2;
                    var value = (j & 3) switch
                    {
                        0 => double.CosPi(angle),
                        1 => -double.SinPi(angle),
                        2 => -double.CosPi(angle),
                        _ => double.SinPi(angle),
                    };
                    destination[i, j] = _amplitude * value;
                }

                continue;
            }

            // Near an end, measure from that end. By reflection, φⱼ(c + d) = (−1)ʲ⁺¹ φⱼ(c − d).
            var distance = DistanceToNearerEnd(inputs[i], out var isUpper) / HalfWidth;
            for (var j = 0; j < Count; j++)
            {
                var value = _amplitude * double.SinPi((j + 1.0) * distance / 2);
                destination[i, j] = isUpper && (j & 1) == 1 ? -value : value;
            }
        }
    }

    /// <summary>Writes the weight of each basis function, which is the standard deviation of its coefficient.</summary>
    /// <remarks>The weight is wⱼ = √S(ωⱼ), the square root of <see cref="SpectralDensity"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length scale or variance is not finite and positive.</exception>
    /// <exception cref="ArgumentException">The destination does not have one element per basis function.</exception>
    public void Weights(double lengthScale, double variance, Span<double> weights)
    {
        CheckParameters(lengthScale, variance);
        CheckLength(weights);
        var (scale, root) = (RootPeriod * Math.Sqrt(variance), Math.Sqrt(lengthScale));
        for (var j = 0; j < weights.Length; j++)
        {
            // At a given half-width the weight is largest where ℓω₁ = 1. That stays below 1.77e308 for any
            // variance and half-width, so a weight cannot overflow.
            weights[j] = Damp(scale, root, Decay(ScaledFrequency(j, lengthScale)));
        }
    }

    /// <summary>Writes the weights and their partial derivatives with respect to the length scale and the variance.</summary>
    /// <remarks>The derivatives are those of the weight √S(ωⱼ), not of its logarithm or of the density.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length scale or variance is not finite and positive.</exception>
    /// <exception cref="ArgumentException">A destination does not have one element per basis function, or two overlap.</exception>
    /// <exception cref="OverflowException">A derivative exceeds the range of double precision, or is within a few
    /// roundings of its end. The contents of the destinations are then unspecified.</exception>
    public void Weights(double lengthScale, double variance, Span<double> weights,
        Span<double> lengthScaleDerivatives, Span<double> varianceDerivatives)
    {
        CheckParameters(lengthScale, variance);
        CheckLength(weights);
        CheckLength(lengthScaleDerivatives);
        CheckLength(varianceDerivatives);
        if (weights.Overlaps(lengthScaleDerivatives) || weights.Overlaps(varianceDerivatives) ||
            lengthScaleDerivatives.Overlaps(varianceDerivatives))
        {
            throw new ArgumentException("The destinations must not overlap.", nameof(weights));
        }

        var deviation = Math.Sqrt(variance);
        var root = Math.Sqrt(lengthScale);
        for (var j = 0; j < weights.Length; j++)
        {
            // With t = ℓω, the weight is (2π)^¼ σ √ℓ exp(−t²/4). Its derivatives are w(1 − t²) / (2ℓ) and w / (2σ²).
            // Form each from its own factors, because w can round to zero when a derivative does not.
            var t = ScaledFrequency(j, lengthScale);
            var decay = Decay(t);
            weights[j] = Damp(RootPeriod * deviation, root, decay);
            lengthScaleDerivatives[j] =
                CheckResult(Damp(RootPeriod / 2 * deviation * ((1 - t) * (1 + t)), 1 / root, decay));
            varianceDerivatives[j] = CheckResult(Damp(RootPeriod / 2 * root, 1 / deviation, decay));
        }
    }

    // An end can round to a value just outside the interval. Its distance is zero.
    private double DistanceToNearerEnd(double input, out bool isUpper)
    {
        // The offset and its error add up to input − center exactly (Knuth's two-sum). Beside an end, the error can be
        // most of the distance.
        var offset = input - Center;
        var subtracted = input - offset;
        var error = input - (offset + subtracted) + (subtracted - Center);
        isUpper = offset > 0;
        return Math.Max(0, isUpper ? HalfWidth - offset - error : HalfWidth + offset + error);
    }

    // Roundings can take a density just below the largest double above it, so calculate such a density to 107 bits.
    private static double ExactDensity(double angularFrequency, double lengthScale, double variance)
    {
        var squared = new ExactProductSum();
        squared.AddProduct(lengthScale, angularFrequency);
        squared.Multiply(squared);
        var density = new ExponentialArgument(squared, ExactProductSum.FromFixedPoint(2, 0)).ExpNegative(128);

        // √(2π) as the sum of two doubles.
        var rootTwoPi = new ExactProductSum();
        rootTwoPi.AddProduct(2.5066282746310007, 1);
        rootTwoPi.AddProduct(-1.8328579980459167e-16, 1);
        density.Multiply(rootTwoPi);
        density.Multiply(lengthScale);
        density.Multiply(variance);
        return density.GetSum();
    }

    // Riutort-Mayol et al., approximate covariance and linear model: k(x, y) ≈ Σⱼ S(ωⱼ) φⱼ(x) φⱼ(y), so the
    // coefficient of φⱼ has standard deviation √S(ωⱼ). This is ℓωⱼ. The ratio of the length scale to the
    // half-width stays in range when ωⱼ itself does not.
    private double ScaledFrequency(int index, double lengthScale) => (index + 1.0) * HalfPi * (lengthScale / HalfWidth);

    // The square root of exp(−t²/4). It rounds to zero only for a result far below the double range.
    private static double Decay(double t) => Math.Exp(-0.125 * t * t);

    // x × y × decay², where only a result outside the double range overflows. If x × y is subnormal, so is the result.
    private static double Damp(double x, double y, double decay)
    {
        if (decay == 0)
        {
            return 0;
        }

        var product = x * y;
        return double.IsFinite(product) ? product * decay * decay : x * decay * (y * decay);
    }

    private static void CheckParameters(double lengthScale, double variance)
    {
        CheckParameter(lengthScale);
        CheckParameter(variance);
    }

    private static void CheckParameter(double value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!(value > 0) || !double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be finite and positive.");
        }
    }

    private void CheckLength(Span<double> destination, [CallerArgumentExpression(nameof(destination))] string? name = null)
    {
        if (destination.Length != Count)
        {
            throw new ArgumentException($"Supply {Count} elements, one per basis function.", name);
        }
    }

    private static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("The result exceeded the range of double precision.");
}
