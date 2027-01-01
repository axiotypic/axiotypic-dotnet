// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    // Prefer spans to tensors for implicit conversions, then prefer the same-type overload within
    // each pair. This keeps calls with arrays, collection expressions and default literals unambiguous.

    /// <inheritdoc cref="WriteCutPoints{T}(ReadOnlySpan{T}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static void WriteCutPoints<T>(
        this ReadOnlyTensorSpan<T> span,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <inheritdoc cref="WriteCutPoints{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-2)]
    public static void WriteCutPoints<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        Quantiles<T, TResult>(span, destination, method);
    }

    /// <inheritdoc cref="WriteCutPoints{T}(ReadOnlySpan{T}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">A tensor does not have rank one, or the destination repeats an
    /// element.</exception>
    [OverloadResolutionPriority(-3)]
    public static void WriteCutPoints<T>(
        this ReadOnlyTensorSpan<T> span,
        TensorSpan<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <inheritdoc cref="WriteCutPoints{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">A tensor does not have rank one, or the destination repeats an
    /// element.</exception>
    [OverloadResolutionPriority(-4)]
    public static void WriteCutPoints<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        TensorSpan<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        Quantiles<T, TResult>(span, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T}(ReadOnlySpan{T}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Quantiles<T>(
        this ReadOnlyTensorSpan<T> span,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-2)]
    public static void Quantiles<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        Quantiles<T, TResult>(sample.Values, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Quantiles<T>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, probabilities, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-2)]
    public static void Quantiles<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        Quantiles<T, TResult>(sample.Values, probabilities, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T}(ReadOnlySpan{T}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-3)]
    public static void Quantiles<T>(
        this ReadOnlyTensorSpan<T> span,
        TensorSpan<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-4)]
    public static void Quantiles<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        TensorSpan<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        using var output = new TensorOutput<TResult>(destination);
        Quantiles<T, TResult>(sample.Values, output.Values, method);
        output.Commit();
    }

    /// <inheritdoc cref="Quantiles{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-3)]
    public static void Quantiles<T>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlySpan<double> probabilities,
        TensorSpan<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, probabilities, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-4)]
    public static void Quantiles<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlySpan<double> probabilities,
        TensorSpan<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        using var output = new TensorOutput<TResult>(destination);
        Quantiles<T, TResult>(sample.Values, probabilities, output.Values, method);
        output.Commit();
    }

    /// <inheritdoc cref="Quantiles{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-5)]
    public static void Quantiles<T>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlyTensorSpan<double> probabilities,
        TensorSpan<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, probabilities, destination, method);
    }

    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">Each tensor must have rank one.</exception>
    [OverloadResolutionPriority(-6)]
    public static void Quantiles<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        ReadOnlyTensorSpan<double> probabilities,
        TensorSpan<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var levels = new TensorSample<double>(probabilities);
        Quantiles<T, TResult>(span, levels.Values, destination, method);
    }

    /// <summary>
    /// Sorts a rank-one tensor in place with <paramref name="comparer"/> and returns the median in that order. Elements
    /// that the view skips stay where they are. If a value is missing, the values keep their order, and the median is
    /// missing if the result type supports it.
    /// </summary>
    /// <remarks>
    /// The comparer also decides which middle value is the smaller. With a descending comparer,
    /// <see cref="MedianMethod.SmallerOfMiddleTwo"/> gives the larger number.
    /// If the elements are next to each other in memory, they are sorted where they are, and a call that throws can
    /// leave them in another order. Otherwise the call sorts a temporary copy and writes it back only if it succeeds.
    /// </remarks>
    /// <inheritdoc cref="MedianInPlace{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank one, or repeats an
    /// element.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult MedianInPlace<T, TResult, TComparer>(
        TensorSpan<T> span,
        TComparer comparer,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
        where TComparer : IComparer<T>
    {
        return Median<T, TResult, TComparer>(span, comparer, median);
    }

    /// <summary>
    /// Sorts a rank-one tensor in place to compute its median. Prefer
    /// <see cref="MedianInPlace{T, TResult, TComparer}(TensorSpan{T}, TComparer, MedianMethod)"/>, which does the same and
    /// says so in its name.
    /// </summary>
    /// <inheritdoc cref="Median{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank one, or repeats an
    /// element.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Median<T, TResult, TComparer>(
        TensorSpan<T> span,
        TComparer comparer,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
        where TComparer : IComparer<T>
    {
        using var output = new TensorOutput<T>(span, copyInput: true);
        var result = Median<T, TResult, TComparer>(output.Values, comparer, median);
        output.Commit();
        return result;
    }
}
