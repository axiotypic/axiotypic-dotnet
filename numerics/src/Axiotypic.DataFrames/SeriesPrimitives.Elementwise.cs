// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Operations over <see cref="IReadOnlySeries{T}"/>. An element-wise member allocates a new series for the result and
/// calls the matching <see cref="TensorPrimitives"/> method, except where that method is inaccurate, overflows or
/// depends on the memory address: <c>Sinh</c>, <c>Cosh</c>, <c>Tanh</c>, <c>Exp</c>, <c>Sin</c>, <c>Cos</c>, <c>Tan</c>,
/// <c>Sigmoid</c> and <c>SoftMax</c>. The result has the name of the series, or of the left one of two. It has no
/// categories or value labels, which need not fit the new values. To write into an existing buffer or to work in place,
/// call <see cref="TensorPrimitives"/> with the spans of the series. For means and other statistics, call
/// <c>SeriesStatistics</c>, in Axiotypic.Statistics.
/// </summary>
/// <remarks>
/// <para>
/// Two series must have the same length, or the member throws <see cref="NumericsArgumentException"/>.
/// If a series cannot hold the result type, the member throws <see cref="ArgumentException"/> before calculation.
/// </para>
/// <para>
/// Element-wise arithmetic is unchecked, so an integer sum, difference, product or negation that overflows wraps. An
/// integer division by zero throws. For the smallest signed integer, <c>Abs</c>, <c>CopySign</c> with a positive sign
/// and, in 32 bits or more, division by -1 throw. For <see cref="NaInt{T}"/>, a division by zero gives NA, and a result
/// that is the value that marks NA throws. <c>Difference</c> compares rows of one series, and it is checked.
/// </para>
/// <para>
/// <c>Exp</c>, <c>Sin</c>, <c>Cos</c>, <c>Tan</c>, <c>Sigmoid</c> and <c>SoftMax</c> give the same bits at any memory
/// address, on the same processor and runtime. The TensorPrimitives methods with these names can give different last bits
/// at another address, and so from one run to the next. They choose a method for several neighboring elements at once, and
/// the address decides which ones. The last bits of <c>Sin</c> and <c>Cos</c> can still change while a process runs,
/// when .NET recompiles its own code.
/// </para>
/// </remarks>
public static partial class SeriesPrimitives
{
    // The element-wise members share these steps: check the arguments, allocate the result, run the kernel and carry
    // the name across. Map is inlined so that a series that does not outlive its caller, such as one in the middle of
    // an expression, need not be allocated.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Series<T> Map<T>(IReadOnlySeries<T> x, Action<ReadOnlySpan<T>, Span<T>> kernel)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = Series.NewArray<T>(x.Length);
        kernel(x.AsReadOnlySpan(), result);
        return new Series<T>(result, x.Name);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Series<T> Map<T>(
        IReadOnlySeries<T> x, IReadOnlySeries<T> y, Action<ReadOnlySpan<T>, ReadOnlySpan<T>, Span<T>> kernel)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var result = Series.NewArray<T>(x.Length);
        kernel(x.AsReadOnlySpan(), y.AsReadOnlySpan(), result);
        return new Series<T>(result, x.Name);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Series<T> Map<T>(IReadOnlySeries<T> x, T y, Action<ReadOnlySpan<T>, T, Span<T>> kernel)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = Series.NewArray<T>(x.Length);
        kernel(x.AsReadOnlySpan(), y, result);
        return new Series<T>(result, x.Name);
    }

    /// <summary>
    /// Applies a function to one value at a time. It is for a function that TensorPrimitives computes less accurately
    /// than the type does.
    /// </summary>
    private static Series<T> MapEach<T>(IReadOnlySeries<T> x, Func<T, T> function)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var values = x.AsReadOnlySpan();
        var result = Series.NewArray<T>(values.Length);
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = function(values[i]);
        }

        return new Series<T>(result, x.Name);
    }

    private static Series<bool> Compare<T, TOperation>(IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
        where TOperation : ComparisonKernels.IComparison
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var left = x.AsReadOnlySpan();
        var right = y.AsReadOnlySpan();
        var result = new bool[left.Length];

        for (var i = ComparisonKernels.Compare<T, TOperation>(left, right, result); i < result.Length; i++)
        {
            result[i] = TOperation.Invoke(left[i], right[i]);
        }

        return new Series<bool>(result, x.Name);
    }

    private static Series<bool> Compare<T, TOperation>(IReadOnlySeries<T> x, T y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
        where TOperation : ComparisonKernels.IComparison
    {
        ArgumentNullException.ThrowIfNull(x);
        var left = x.AsReadOnlySpan();
        var result = new bool[left.Length];

        for (var i = ComparisonKernels.Compare<T, TOperation>(left, y, result); i < result.Length; i++)
        {
            result[i] = TOperation.Invoke(left[i], y);
        }

        return new Series<bool>(result, x.Name);
    }

    // The kernels take a scalar only on the right, so they run the mirrored operation: x > y[i] is y[i] < x for
    // every type that they accept. Another type can define its operators in any way, so the rest use its own operator.
    private static Series<bool> Compare<T, TOperation, TMirrored>(T x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
        where TOperation : ComparisonKernels.IComparison
        where TMirrored : ComparisonKernels.IComparison
    {
        ArgumentNullException.ThrowIfNull(y);
        var right = y.AsReadOnlySpan();
        var result = new bool[right.Length];

        for (var i = ComparisonKernels.Compare<T, TMirrored>(right, x, result); i < result.Length; i++)
        {
            result[i] = TOperation.Invoke(x, right[i]);
        }

        return new Series<bool>(result, y.Name);
    }
}
