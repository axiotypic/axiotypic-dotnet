// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Approximates a Gaussian process with a squared exponential kernel using a sum of sine waves.</summary>
/// <remarks>
/// <para>
/// <b>From waves to curves.</b> Each basis function is a sine wave. <see cref="Evaluate"/> gives the
/// height of every wave at each input. The weights give the standard deviation of each wave's random
/// coefficient. You can reuse the same matrix of heights as you change the length scale or variance.
/// Only the weights depend on those parameters.
/// </para>
/// <para>
/// To draw one curve, draw one independent standard normal value zⱼ (mean zero, variance one) per wave.
/// Multiply each wave φⱼ by its weight wⱼ and its draw zⱼ, then add the results.
/// Use the <b>same</b> draws at every input so the curve values are correlated. The resulting curve
/// f(x) = Σⱼ wⱼ zⱼ φⱼ(x) has mean zero. Independence makes its covariance
/// Σⱼ wⱼ² φⱼ(x) φⱼ(y), which approximates the squared exponential covariance of
/// <see cref="StationaryCovariance"/> at x and y.
/// </para>
/// <para>
/// <b>Choosing an interval and a count.</b> Let r be the distance from the center to the farthest input,
/// including future predictions. For length scale ℓ, choose a half-width L of at least r + 2ℓ and
/// at least 2L / ℓ waves (round up). This keeps the absolute covariance error below 0.5% of the variance
/// in exact arithmetic. For an error below 10⁻⁷ of the variance, use L ≥ r + 3ℓ and at least 4L / ℓ waves.
/// If ℓ is unknown, choose L for the longest plausible length scale and the count for the shortest.
/// <see cref="ForLengthScales"/> does this calculation. <see cref="GetLengthScaleRange"/> gives the length scales that
/// a basis suits, to compare with an estimate.
/// </para>
/// <para>
/// Every sine wave is zero at both ends of the interval, so the curve has too little variance near the
/// ends. Widen the interval to reduce this effect. Adding waves alone cannot remove it.
/// Too few waves leave out rapid changes.
/// For example, with just L / (2ℓ) waves, the average variance over the interval is below 57% of the target.
/// </para>
/// <para>
/// <b>Wave order.</b> For center c, half-width L and count m, wave j = 1, …, m has angular frequency
/// ωⱼ = jπ / (2L) and height φⱼ(x) = sin(ωⱼ(x − c + L)) / √L. Its column and weight both have
/// zero-based index j − 1. The first wave is positive inside the interval. Every wave rises from zero at the lower end.
/// Increasing the count adds higher frequencies and leaves the earlier waves unchanged.
/// </para>
/// <para>
/// To reconstruct a curve, keep the coefficients wⱼ zⱼ in this order, with their signs, and save the center,
/// half-width and count. If you save only the draws zⱼ, also save their weights or the length scale and
/// variance used to compute them.
/// </para>
/// <para>
/// <b>Error bound.</b> For r &lt; L, the absolute covariance error in exact arithmetic is at most
/// 2 × variance × (erfc(mπℓ / (√8 L)) + Σₙ exp(−2((L − r + 2nL) / ℓ)²)) for n = 0, 1, ….
/// The complementary error function erfc accounts for omitted high frequencies. The sum bounds the effect
/// of the ends, from reflected copies of the kernel in the Poisson summation formula. Rounding usually
/// adds much less error, but it can add more than the variance when weights are so small that a
/// <see cref="double"/> loses significant digits (subnormal values).
/// </para>
/// <para>
/// The functions and weights follow Riutort-Mayol, Bürkner, Andersen, Solin and Vehtari (2023),
/// <see href="https://arxiv.org/abs/2004.11408">Practical Hilbert space approximate Bayesian Gaussian processes
/// for probabilistic programming</see>, Statistics and Computing 33, article 17.
/// </para>
/// </remarks>
/// <example>
/// Estimate the covariance between inputs 0 and 1 without drawing a curve. The farthest input is one
/// unit from the center. With length scale 1, a half-width of 4 and 16 waves meet the tighter bound above.
/// <code>
/// using System.Numerics.Tensors;
/// using Axiotypic.Statistics.GaussianProcesses;
///
/// var basis = new HilbertSpaceBasis(center: 0, halfWidth: 4, count: 16);
/// var waves = new TensorSpan&lt;double&gt;(new double[2 * basis.Count], [2, basis.Count]);
/// basis.Evaluate([0, 1], waves);
/// var weights = new double[basis.Count];
/// basis.Weights(lengthScale: 1, variance: 2, weights);
///
/// double covariance = 0;
/// for (int j = 0; j &lt; basis.Count; j++)
/// {
///     covariance += weights[j] * weights[j] * waves[0, j] * waves[1, j];
/// }
/// var exact = new StationaryCovariance(lengthScale: 1, variance: 2).Evaluate(0, 1);
/// // Both values are about 1.21306.
/// </code>
/// </example>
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
    /// <param name="count">The positive number of waves to include. More waves allow faster variation.</param>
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
        if (!IsInterval(center, halfWidth))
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
    /// <summary>Gets the number of waves, also the number of weights and columns in the basis matrix.</summary>
    public int Count { get; }

    /// <summary>Creates a basis that meets an error limit for a range of inputs and a range of length scales.</summary>
    /// <param name="smallestInput">The smallest input, now or in a later prediction.</param>
    /// <param name="largestInput">The largest input, now or in a later prediction.</param>
    /// <param name="shortestLengthScale">The shortest length scale you expect, in input units. It sets the count.</param>
    /// <param name="longestLengthScale">The longest length scale you expect. It sets the half-width.</param>
    /// <param name="accuracy">The largest covariance error to allow, relative to the variance.</param>
    /// <param name="maximumCount">The most waves to accept. Each one adds a parameter to a model and time to a fit.</param>
    /// <returns>A basis centered halfway between the two inputs. Its <see cref="GetLengthScaleRange"/> for the same
    /// inputs and accuracy contains both length scales.</returns>
    /// <remarks>
    /// Let r be the distance from the center to either input. The half-width L is r plus twice the longest length scale,
    /// and the count is 2L divided by the shortest, rounded up. <see cref="HilbertSpaceAccuracy.Strict"/> takes three
    /// times the longest length scale and 4L. Where rounding would leave a length scale just outside the range, L or the
    /// count is the next larger value. The limits are bounds, so the actual error is usually smaller.
    /// </remarks>
    /// <example>
    /// Inputs run from 0 to 10, and the length scale is probably between 2.5 and 6.5.
    /// <code>
    /// var basis = HilbertSpaceBasis.ForLengthScales(smallestInput: 0, largestInput: 10,
    ///     shortestLengthScale: 2.5, longestLengthScale: 6.5);
    /// // The center is 5, the half-width 5 + 2 × 6.5 = 18, and the count 2 × 18 / 2.5 = 14.4, rounded up to 15.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An input is not finite, or the largest is less than the smallest. A length scale is not finite and positive, or the
    /// longest is less than the shortest. Double precision cannot represent the interval. The accuracy is not defined.
    /// The maximum count is not positive, or the length scales need more waves than that.
    /// </exception>
    public static HilbertSpaceBasis ForLengthScales(double smallestInput, double largestInput, double shortestLengthScale,
        double longestLengthScale, HilbertSpaceAccuracy accuracy = HilbertSpaceAccuracy.Standard, int maximumCount = 1000)
    {
        CheckInputs(smallestInput, largestInput);
        LengthScaling.Validate(shortestLengthScale);
        LengthScaling.Validate(longestLengthScale);
        if (longestLengthScale < shortestLengthScale)
        {
            throw new ArgumentOutOfRangeException(nameof(longestLengthScale), longestLengthScale,
                "The longest length scale must be at least the shortest.");
        }

        var (margin, waves) = Factors(accuracy);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);

        // Halve first, because the sum of two large inputs can overflow.
        var center = (0.5 * smallestInput) + (0.5 * largestInput);
        var reach = Reach(center, smallestInput, largestInput);
        var halfWidth = reach + (margin * longestLengthScale);
        while (Longest(halfWidth, reach, margin) < longestLengthScale)
        {
            halfWidth = Math.BitIncrement(halfWidth);
        }

        if (!IsInterval(center, halfWidth))
        {
            throw new ArgumentOutOfRangeException(nameof(longestLengthScale), longestLengthScale,
                "Double precision cannot represent the interval that these inputs and this length scale need.");
        }

        var count = Math.Ceiling(waves * (halfWidth / shortestLengthScale));
        if (Shortest(halfWidth, count, waves) > shortestLengthScale)
        {
            count++;
        }

        return count <= maximumCount ? new HilbertSpaceBasis(center, halfWidth, (int)count)
            : throw new ArgumentOutOfRangeException(nameof(maximumCount), maximumCount,
                $"These inputs and length scales need {count:R} waves. Raise the maximum or the shortest length scale.");
    }

    /// <summary>Gets the length scales that this basis represents within an error limit, for a range of inputs.</summary>
    /// <param name="smallestInput">The smallest input, now or in a later prediction.</param>
    /// <param name="largestInput">The largest input, now or in a later prediction.</param>
    /// <param name="accuracy">The largest covariance error to allow, relative to the variance.</param>
    /// <returns>The shortest and longest length scale. If the shortest is greater than the longest, the basis is too small
    /// to meet the limit for these inputs at any length scale.</returns>
    /// <remarks>
    /// The shortest is 2L / m, for half-width L and <see cref="Count"/> m. The longest is (L − r) / 2, where r is the
    /// distance from the center to the farther input. <see cref="HilbertSpaceAccuracy.Strict"/> gives 4L / m and
    /// (L − r) / 3. After a fit, find how many draws of the length scale lie outside. Those near an end can still have a
    /// small error, because the limits are bounds.
    /// </remarks>
    /// <example>
    /// Check a basis that was chosen by hand against inputs from 0 to 10.
    /// <code>
    /// var basis = new HilbertSpaceBasis(center: 5, halfWidth: 19, count: 16);
    /// var (shortest, longest) = basis.GetLengthScaleRange(smallestInput: 0, largestInput: 10);
    /// // The range is from 2 × 19 / 16 = 2.375 to (19 − 5) / 2 = 7.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite or lies outside the interval, the largest is
    /// less than the smallest, or the accuracy is not defined.</exception>
    public (double Shortest, double Longest) GetLengthScaleRange(double smallestInput, double largestInput,
        HilbertSpaceAccuracy accuracy = HilbertSpaceAccuracy.Standard)
    {
        CheckInputs(smallestInput, largestInput);
        CheckInside(smallestInput, nameof(smallestInput));
        CheckInside(largestInput, nameof(largestInput));
        var (margin, waves) = Factors(accuracy);
        return (Shortest(HalfWidth, Count, waves), Longest(HalfWidth, Reach(Center, smallestInput, largestInput), margin));
    }

    /// <summary>Evaluates the spectral density of the squared exponential kernel for a single real input.</summary>
    /// <param name="angularFrequency">A finite frequency ω in radians per input unit.
    /// One complete cycle per unit corresponds to 2π.</param>
    /// <param name="lengthScale">The finite, positive distance scale ℓ of the kernel.</param>
    /// <param name="variance">The finite, positive variance of the process at any input.</param>
    /// <returns>The density S(ω) = variance × √(2π) × ℓ × exp(−½(ℓω)²).
    /// Opposite frequencies give the same density. Very small densities can round to zero.</returns>
    /// <remarks>
    /// The density describes how the process distributes its variance across frequencies.
    /// A longer length scale concentrates it near zero, favoring slowly varying waves.
    /// At a basis frequency, S(ω) is the variance of the wave's coefficient.
    /// With this convention the covariance at distance d is
    /// k(d) = (1 / (2π)) ∫ S(ω) cos(ωd) dω over all real ω. At d = 0 the integral divided by 2π gives the variance.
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

        LengthScaling.Validate(lengthScale, variance);

        // Riutort-Mayol et al., spectral density of the squared exponential kernel, in one dimension.
        // √S stays in the normal range wherever S does not round to zero.
        var root = Damp(RootPeriod * Math.Sqrt(variance), Math.Sqrt(lengthScale), Decay(lengthScale * angularFrequency));
        var density = root * root;
        // Rounding can hide an overflow as well as cause one. Check the top exponent in both directions.
        return density < double.MaxValue / 2 ? density : CheckResult(ExactDensity(angularFrequency, lengthScale, variance));
    }

    /// <summary>Writes the heights of the sine waves at the supplied inputs, before applying weights.</summary>
    /// <param name="inputs">Positions inside the interval, including the endpoints rounded to double precision.</param>
    /// <param name="destination">A matrix with one row per input and <see cref="Count"/> columns.
    /// Entry [i, j] is the height of wave j + 1 at <c>inputs[i]</c>, starting with the lowest frequency.</param>
    /// <remarks>Any layout with separate storage for every entry is valid, including a transposed view.
    /// The matrix must share no elements with the inputs. All arguments are checked before writing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">An input is not finite or lies outside the interval.</exception>
    /// <exception cref="ArgumentException">The destination has the wrong shape, repeats an element or
    /// overlaps the inputs.</exception>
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
            CheckInside(input, nameof(inputs));
        }

        for (var i = 0; i < inputs.Length; i++)
        {
            // Near the center both distances to the ends can round to L, which would make every even-numbered
            // wave zero. Expand sin(jπ/2 + ωⱼ(x − c)) from the center. The waves repeat as cos, −sin, −cos, sin.
            var offset = inputs[i] - Center;
            if (Math.Abs(offset) <= HalfWidth / 2)
            {
                var relative = offset / HalfWidth;
                if (offset != 0 && Math.Abs(relative) < 2 * DoubleConstants.SmallestNormal)
                {
                    WriteSmallAngles(destination, i, offset, fromCenter: true);
                    continue;
                }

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
            var gap = DistanceToNearerEnd(inputs[i], out var isUpper);
            var distance = gap / HalfWidth;
            if (gap != 0 && distance < 2 * DoubleConstants.SmallestNormal)
            {
                WriteSmallAngles(destination, i, isUpper ? -gap : gap, fromCenter: false);
                continue;
            }

            for (var j = 0; j < Count; j++)
            {
                var value = _amplitude * double.SinPi((j + 1.0) * distance / 2);
                destination[i, j] = isUpper && (j & 1) == 1 ? -value : value;
            }
        }
    }

    // For angles this small, sin(t) rounds to t and cos(t) to 1. Scale the displacement first
    // so that dividing by the half-width does not lose a subnormal wave before the final rounding.
    private void WriteSmallAngles(TensorSpan<double> destination, int row, double offset, bool fromCenter)
    {
        var step = Math.ScaleB(offset, 512) / HalfWidth * HalfPi * _amplitude;
        for (var j = 0; j < Count; j++)
        {
            var sine = Math.ScaleB((j + 1.0) * step, -512);
            destination[row, j] = fromCenter ? (j & 3) switch
            {
                0 => _amplitude,
                1 => -sine,
                2 => -_amplitude,
                _ => sine,
            } : (j & 1) == 0 ? Math.Abs(sine) : sine;
        }
    }

    /// <summary>Writes the standard deviation of each wave's random coefficient.</summary>
    /// <param name="lengthScale">The finite, positive distance scale of the squared exponential kernel.</param>
    /// <param name="variance">The finite, positive variance of the process to approximate.</param>
    /// <param name="weights">Exactly <see cref="Count"/> elements, in the column order of <see cref="Evaluate"/>.</param>
    /// <remarks>The weight wⱼ is the square root of <see cref="SpectralDensity"/> at frequency ωⱼ.
    /// Multiply a standard normal draw by wⱼ to get a coefficient with variance wⱼ².
    /// The method computes the weight directly, so it can remain representable even when its square cannot.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length scale or variance is not finite and positive.</exception>
    /// <exception cref="ArgumentException">The destination does not have one element per basis function.</exception>
    public void Weights(double lengthScale, double variance, Span<double> weights)
    {
        LengthScaling.Validate(lengthScale, variance);
        CheckLength(weights);
        FillWeights(lengthScale, variance, weights, default, default);
    }

    /// <summary>Writes the weights and how fast each changes with length scale and variance.</summary>
    /// <param name="lengthScale">The finite, positive distance scale ℓ of the squared exponential kernel.</param>
    /// <param name="variance">The finite, positive variance v of the process to approximate.</param>
    /// <param name="weights">The standard deviations wⱼ of the random coefficients.</param>
    /// <param name="lengthScaleDerivatives">The partial derivatives wⱼ (1 − (ℓωⱼ)²) / (2ℓ) with v fixed.</param>
    /// <param name="varianceDerivatives">The partial derivatives wⱼ / (2v) with ℓ fixed.</param>
    /// <remarks>
    /// Supply three nonoverlapping spans of exactly <see cref="Count"/> elements, in the column order of
    /// <see cref="Evaluate"/>. Each derivative measures the change in the weight itself per unit change in
    /// the parameter. For example, for a small increase Δv, the weight changes by about Δv × wⱼ / (2v).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length scale or variance is not finite and positive.</exception>
    /// <exception cref="ArgumentException">A destination has the wrong length or two destinations overlap.</exception>
    /// <exception cref="OverflowException">A derivative exceeds the range of double precision or rounds
    /// out of range during the calculation. The contents of the destinations are then unspecified.</exception>
    public void Weights(double lengthScale, double variance, Span<double> weights,
        Span<double> lengthScaleDerivatives, Span<double> varianceDerivatives)
    {
        LengthScaling.Validate(lengthScale, variance);
        CheckLength(weights);
        CheckLength(lengthScaleDerivatives);
        CheckLength(varianceDerivatives);
        if (weights.Overlaps(lengthScaleDerivatives))
        {
            throw new ArgumentException("The destinations must not overlap.", nameof(lengthScaleDerivatives));
        }

        if (weights.Overlaps(varianceDerivatives) || lengthScaleDerivatives.Overlaps(varianceDerivatives))
        {
            throw new ArgumentException("The destinations must not overlap.", nameof(varianceDerivatives));
        }

        FillWeights(lengthScale, variance, weights, lengthScaleDerivatives, varianceDerivatives);
    }

    private void FillWeights(double lengthScale, double variance, Span<double> weights,
        Span<double> byScale, Span<double> byVariance)
    {
        var deviation = Math.Sqrt(variance);
        var root = Math.Sqrt(lengthScale);
        var relative = lengthScale / HalfWidth;
        var inverseRoot = 1 / root;
        var inverseDeviation = 1 / deviation;
        for (var j = 0; j < weights.Length; j++)
        {
            // With t = ℓω, the weight is (2π)^¼ σ √ℓ exp(−t²/4). Its derivatives are w(1 − t²) / (2ℓ) and w / (2σ²).
            // Form each from its own factors, because w can round to zero when a derivative does not.
            var t = ScaledFrequency(j, relative);
            var decay = Decay(t);
            if (decay == 0)
            {
                // Frequencies increase with j. Once the decay rounds to zero even the largest
                // permitted scale factors leave the weight and both derivatives below range.
                weights[j..].Clear();
                if (!byScale.IsEmpty)
                {
                    byScale[j..].Clear();
                    byVariance[j..].Clear();
                }

                return;
            }

            // The maximum over all waves and length scales occurs at ℓω₁ = 1. Even with the
            // largest variance and half-width, it stays below 1.77e308.
            weights[j] = Damp(RootPeriod * deviation, root, decay);
            if (!byScale.IsEmpty)
            {
                byScale[j] = CheckResult(Damp(RootPeriod / 2 * deviation * ((1 - t) * (1 + t)), inverseRoot, decay));
                byVariance[j] = CheckResult(Damp(RootPeriod / 2 * root, inverseDeviation, decay));
            }
        }
    }

    // The factors of the length scale and of L / ℓ that keep the bound in the remarks within each limit.
    private static (double Margin, double Waves) Factors(HilbertSpaceAccuracy accuracy) => accuracy switch
    {
        HilbertSpaceAccuracy.Standard => (2, 2),
        HilbertSpaceAccuracy.Strict => (3, 4),
        _ => throw new ArgumentOutOfRangeException(nameof(accuracy), accuracy, "The accuracy is not defined."),
    };

    // A new basis and the range that it reports must share these roundings. The number of waves is two or four, so
    // the division by it is exact and the length scale rounds once. Two roundings can lose a third of a tiny one.
    private static double Shortest(double halfWidth, double count, double waves) => halfWidth / (count / waves);

    // An end can round to a value just outside the interval. No length scale is negative.
    private static double Longest(double halfWidth, double reach, double margin) => Math.Max(0, halfWidth - reach) / margin;

    private static double Reach(double center, double smallestInput, double largestInput) =>
        Math.Max(Math.Abs(smallestInput - center), Math.Abs(largestInput - center));

    private static bool IsInterval(double center, double halfWidth) =>
        center - halfWidth < center && center < center + halfWidth &&
        double.IsFinite(center - halfWidth) && double.IsFinite(center + halfWidth);

    private void CheckInside(double input, string parameter)
    {
        if (!(input >= _lower && input <= _upper))
        {
            throw new ArgumentOutOfRangeException(parameter, input, $"Every input must lie between {_lower:R} and {_upper:R}.");
        }
    }

    private static void CheckInputs(double smallestInput, double largestInput)
    {
        if (!double.IsFinite(smallestInput))
        {
            throw new ArgumentOutOfRangeException(nameof(smallestInput), smallestInput, "The input must be finite.");
        }

        if (!double.IsFinite(largestInput) || largestInput < smallestInput)
        {
            throw new ArgumentOutOfRangeException(nameof(largestInput), largestInput,
                "The largest input must be finite and at least the smallest.");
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

    // Recompute near overflow with about 107 bits for √(2π).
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
    private static double ScaledFrequency(int index, double relative) => (index + 1.0) * HalfPi * relative;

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
