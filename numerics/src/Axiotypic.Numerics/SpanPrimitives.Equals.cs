// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Span kernels that the BCL does not provide: descriptive statistics with stated tie-breaking, divisor
/// and result-type rules, checked sums, and element-wise equality by operator. A result goes to a
/// caller's span or comes back as a scalar. For element-wise maths over spans, call
/// <see cref="System.Numerics.Tensors.TensorPrimitives"/> directly.
/// </summary>
/// <remarks>
/// The equality members use <see cref="IEqualityOperators{TSelf,TOther,Boolean}"/> rather than
/// <see cref="IEquatable{T}"/>, which is what <c>SequenceEqual</c> uses.
/// </remarks>
public static partial class SpanPrimitives
{
    /// <summary>Reserved — call the typed <c>Equals</c> overloads instead.</summary>
    [Obsolete("Not supported", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static new bool Equals(object? a, object? b)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Compares the elements of two spans for equality using the equality operator provided by the
    /// <see cref="IEqualityOperators{TSelf,TOther,Boolean}"/> implementation for <typeparamref name="T"/>
    /// and writes the results to <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type.
    /// </remarks>
    public static void Equals<T>(
        scoped in ReadOnlySpan<T> x,
        scoped in ReadOnlySpan<T> y,
        in Span<bool> destination)
        where T : IEqualityOperators<T, T, bool>
    {
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length && y.Length == destination.Length);
        if (ComparisonKernels.TryCompare<T, ComparisonKernels.Equal>(x, y, destination))
        {
            return;
        }

        for (var i = 0; i < x.Length; i++)
        {
            destination[i] = x[i] == y[i];
        }
    }

    /// <summary>
    /// Compares each element of <paramref name="x"/> with <paramref name="y"/> and writes the results to <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type.
    /// </remarks>
    public static void Equals<T>(
        scoped in ReadOnlySpan<T> x,
        in T y,
        in Span<bool> destination)
        where T : IEqualityOperators<T, T, bool>
    {
        NumericsArgumentException.ThrowIfNot(x.Length == destination.Length);
        var scalar = y;
        if (ComparisonKernels.TryCompare<T, ComparisonKernels.Equal>(x, scalar, destination))
        {
            return;
        }

        for (var i = 0; i < x.Length; i++)
        {
            destination[i] = x[i] == scalar;
        }
    }

    /// <summary>
    /// Returns whether every pair of corresponding elements compares equal using the equality operator.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type. Therefore, the result of this method
    /// may differ from the result of <c>SequenceEqual</c> on <see cref="MemoryExtensions"/>.
    /// </remarks>
    public static bool EqualsAll<T>(in ReadOnlySpan<T> x, in ReadOnlySpan<T> y)
        where T : IEqualityOperators<T, T, bool>
    {
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        if (ComparisonKernels.TryEqual(x, y, all: true, out var result))
        {
            return result;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (!(x[i] == y[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns whether every element of <paramref name="x"/> compares equal to <paramref name="y"/> using the equality operator.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type.
    /// </remarks>
    public static bool EqualsAll<T>(scoped in ReadOnlySpan<T> x, in T y)
        where T : IEqualityOperators<T, T, bool>
    {
        var scalar = y;
        if (ComparisonKernels.TryEqual(x, scalar, all: true, out var result))
        {
            return result;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (!(x[i] == scalar))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns whether any pair of corresponding elements compares equal using the equality operator.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type.
    /// </remarks>
    public static bool EqualsAny<T>(in ReadOnlySpan<T> x, in ReadOnlySpan<T> y)
        where T : IEqualityOperators<T, T, bool>
    {
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        if (ComparisonKernels.TryEqual(x, y, all: false, out var result))
        {
            return result;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] == y[i])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether any element of <paramref name="x"/> compares equal to <paramref name="y"/> using the equality operator.
    /// </summary>
    /// <remarks>
    /// For types that can represent <see langword="null"/>, <c>NA</c> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>,
    /// the result of <see cref="IEqualityOperators{TSelf, TOther, Boolean}"/> may be different from the result
    /// of <see cref="IEquatable{T}.Equals(T)"/> provided by the type.
    /// </remarks>
    public static bool EqualsAny<T>(scoped in ReadOnlySpan<T> x, in T y)
        where T : IEqualityOperators<T, T, bool>
    {
        var scalar = y;
        if (ComparisonKernels.TryEqual(x, scalar, all: false, out var result))
        {
            return result;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] == scalar)
            {
                return true;
            }
        }

        return false;
    }
}
