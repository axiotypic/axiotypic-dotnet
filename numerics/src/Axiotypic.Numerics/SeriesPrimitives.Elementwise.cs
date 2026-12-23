// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

// The steps that the element-wise members share: check the arguments, allocate the result, run the kernel and
// carry the name across. Map is inlined so that a series that does not outlive its caller, such as one in the
// middle of an expression, need not be allocated.
public static partial class SeriesPrimitives
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Series<T> Map<T>(IReadOnlySeries<T> x, Action<ReadOnlySpan<T>, Span<T>> kernel)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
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
        var result = new T[x.Length];
        kernel(x.AsReadOnlySpan(), y.AsReadOnlySpan(), result);
        return new Series<T>(result, x.Name);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Series<T> Map<T>(IReadOnlySeries<T> x, T y, Action<ReadOnlySpan<T>, T, Span<T>> kernel)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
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
        var result = new T[values.Length];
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

        if (!ComparisonKernels.TryCompare<T, TOperation>(left, right, result))
        {
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = TOperation.Invoke(left[i], right[i]);
            }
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

        if (!ComparisonKernels.TryCompare<T, TOperation>(left, y, result))
        {
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = TOperation.Invoke(left[i], y);
            }
        }

        return new Series<bool>(result, x.Name);
    }

    // The kernels take a scalar only on the right, so they run the mirrored operation: x > y[i] is y[i] < x for
    // every type that they accept. Another type can define its operators in any way, so its own operator is used.
    private static Series<bool> Compare<T, TOperation, TMirrored>(T x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
        where TOperation : ComparisonKernels.IComparison
        where TMirrored : ComparisonKernels.IComparison
    {
        ArgumentNullException.ThrowIfNull(y);
        var right = y.AsReadOnlySpan();
        var result = new bool[right.Length];

        if (!ComparisonKernels.TryCompare<T, TMirrored>(right, x, result))
        {
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = TOperation.Invoke(x, right[i]);
            }
        }

        return new Series<bool>(result, y.Name);
    }
}
