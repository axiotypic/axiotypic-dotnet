// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the quantile of a non-empty sequence at <paramref name="probability"/>. With the default
    /// method, a probability of 0.5 gives the median.
    /// </summary>
    /// <inheritdoc cref="Quantile{T, TResult}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    public static T Quantile<T>(
        ReadOnlySpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantile<T, T>(span, probability, method);
    }

    /// <summary>
    /// Gets the quantile of a non-empty sequence at <paramref name="probability"/>, computed in
    /// <typeparamref name="TResult"/>. With the default method, a probability of 0.5 gives the median.
    /// </summary>
    /// <remarks>
    /// Sorts a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>. If a value is missing, the
    /// result is NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside 0 to 1, or the method is
    /// not a named method.</exception>
    public static TResult Quantile<T, TResult>(
        ReadOnlySpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateProbability(probability, nameof(probability));

        var result = default(TResult);
        Quantiles(span, new ReadOnlySpan<double>(in probability), new Span<TResult>(ref result), method);
        return result;
    }

    /// <summary>
    /// Divides the data into <c>destination.Length + 1</c> continuous intervals with equal
    /// probability and writes the cut points separating the intervals to
    /// <paramref name="destination"/>. A destination of three elements receives the quartiles.
    /// </summary>
    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    [OverloadResolutionPriority(1)] // The form with a result type fits the same arguments.
    public static void Quantiles<T>(
        ReadOnlySpan<T> span,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <summary>
    /// Divides the data into <c>destination.Length + 1</c> continuous intervals with equal
    /// probability and writes the cut points separating the intervals to
    /// <paramref name="destination"/>, computed in <typeparamref name="TResult"/>. A destination of three
    /// elements receives the quartiles.
    /// </summary>
    /// <remarks>
    /// Sorts a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.
    /// The destination may overlap the input. If a value is missing, every cut point is NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentException">The destination is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named method.</exception>
    public static void Quantiles<T, TResult>(
        ReadOnlySpan<T> span,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateQuantileMethod(method);

        if (destination.IsEmpty)
        {
            throw new ArgumentException("The destination must hold at least one cut point.", nameof(destination));
        }

        var rented = RentSorted<T, TResult>(span);

        try
        {
            var sorted = rented.AsSpan(0, span.Length);

            for (var i = 0; i < destination.Length; i++)
            {
                // The probability stays a fraction, so that a cut point that falls on a value is exact.
                destination[i] = QuantileOfSorted<TResult>(sorted, i + 1.0, destination.Length + 1.0, method);
            }
        }
        finally
        {
            ReturnRented(rented);
        }
    }

    /// <summary>
    /// Writes the quantile of a non-empty sequence at each of <paramref name="probabilities"/> to the same
    /// position in <paramref name="destination"/>.
    /// </summary>
    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>
    [OverloadResolutionPriority(1)] // The form with a result type fits the same arguments.
    public static void Quantiles<T>(
        ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, probabilities, destination, method);
    }

    /// <summary>
    /// Writes the quantile of a non-empty sequence at each of <paramref name="probabilities"/> to the same
    /// position in <paramref name="destination"/>, computed in <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Sorts a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>. The destination may overlap
    /// the input but not the probabilities. If a value is missing, every result is NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="NumericsArgumentException">The destination and the probabilities differ in
    /// length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A probability is NaN or outside 0 to 1, or the method is
    /// not a named method.</exception>
    public static void Quantiles<T, TResult>(
        ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateQuantileMethod(method);

        if (probabilities.Length != destination.Length)
        {
            NumericsArgumentException.Throw("The destination must be as long as the probabilities.");
        }

        foreach (var probability in probabilities)
        {
            ValidateProbability(probability, nameof(probabilities));
        }

        var rented = RentSorted<T, TResult>(span);

        try
        {
            var sorted = rented.AsSpan(0, span.Length);

            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = QuantileOfSorted<TResult>(sorted, probabilities[i], 1.0, method);
            }
        }
        finally
        {
            ReturnRented(rented);
        }
    }

    /// <summary>
    /// Copies <paramref name="span"/> into a rented array, converted and sorted. NaN sorts first. The array
    /// can be longer than the input and must go back through <see cref="ReturnRented{T}(T[])"/>.
    /// </summary>
    private static TResult[] RentSorted<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var rented = ArrayPool<TResult>.Shared.Rent(span.Length);

        try
        {
            for (var i = 0; i < span.Length; i++)
            {
                rented[i] = NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]);
            }

            rented.AsSpan(0, span.Length).Sort();
        }
        catch
        {
            ReturnRented(rented);
            throw;
        }

        return rented;
    }

    private static void ReturnRented<T>(T[] rented)
    {
        // A number type can hold a reference, and the pool would keep it alive.
        ArrayPool<T>.Shared.Return(rented, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
    }

    /// <summary>
    /// Gets the quantile at the probability <c>numerator / denominator</c> of a non-empty sorted sample.
    /// </summary>
    private static T QuantileOfSorted<T>(
        ReadOnlySpan<T> sorted,
        double numerator,
        double denominator,
        QuantileMethod method)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (T.IsNaN(sorted[0]))
        {
            return T.NaN;
        }

        // Index arithmetic is done in double to avoid overflowing narrow FP types (e.g. Half) when the length
        // exceeds the type's max finite value. Only the final interpolation is performed in T.
        var length = (double)sorted.Length;
        var share = numerator * length / denominator;

        switch (method)
        {
            case QuantileMethod.InvertedCdf:
                return ValueAt(sorted, Math.Ceiling(share) - 1.0);

            case QuantileMethod.AveragedInvertedCdf:
                var whole = Math.Floor(share);
                return share == whole
                    ? Interpolate(ValueAt(sorted, whole - 1.0), ValueAt(sorted, whole), 0.5)
                    : ValueAt(sorted, whole);

            case QuantileMethod.ClosestObservation:
                // The even position counts from one, so the subtraction comes after the rounding.
                return ValueAt(sorted, Math.Round(share, MidpointRounding.ToEven) - 1.0);

            case QuantileMethod.InterpolatedInvertedCdf:
                return InterpolateAt(sorted, share - 1.0);

            case QuantileMethod.Hazen:
                return InterpolateAt(sorted, share - 0.5);

            case QuantileMethod.Weibull:
                return InterpolateAt(sorted, (numerator * (length + 1.0) / denominator) - 1.0);

            case QuantileMethod.MedianUnbiased:
                return InterpolateAt(sorted, (numerator * (length + (1.0 / 3.0)) / denominator) - (2.0 / 3.0));

            case QuantileMethod.NormalUnbiased:
                return InterpolateAt(sorted, (numerator * (length + 0.25) / denominator) - 0.625);

            default:
                return InterpolateAt(sorted, numerator * (length - 1.0) / denominator);
        }
    }

    private static T ValueAt<T>(ReadOnlySpan<T> sorted, double index)
    {
        return sorted[(int)Math.Clamp(index, 0.0, sorted.Length - 1.0)];
    }

    private static T InterpolateAt<T>(ReadOnlySpan<T> sorted, double index)
        where T : struct, IFloatingPointIeee754<T>
    {
        var whole = Math.Floor(index);

        // Outside the sample both neighbours are the same end of it.
        return Interpolate(ValueAt(sorted, whole), ValueAt(sorted, whole + 1.0), index - whole);
    }

    private static T Interpolate<T>(T a, T b, double fraction)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a == b || fraction == 0.0)
        {
            return a;
        }

        if (!T.IsFinite(a) || !T.IsFinite(b))
        {
            // Interior weights can round to 0 or 1 in Half. Avoid
            // multiplying a lone infinity by zero in that case.
            return a + b;
        }

        if (fraction == 0.5)
        {
            // Rounds as Median does, so that the two agree.
            return MeanOfTwo(a, b);
        }

        var w = T.CreateChecked(fraction);
        var diff = b - a;
        return T.IsFinite(diff) ? a + (w * diff) : ((T.One - w) * a) + (w * b);
    }

    private static void ValidateProbability(double probability, string parameterName)
    {
        // The pattern also refuses NaN.
        if (probability is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(parameterName, probability, "A probability must be from 0 to 1.");
        }
    }

    private static void ValidateQuantileMethod(QuantileMethod method)
    {
        if ((uint)method > (uint)QuantileMethod.NormalUnbiased)
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "Invalid quantile method.");
        }
    }
}
