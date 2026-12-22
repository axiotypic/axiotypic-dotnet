// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Numerics;

namespace Axiotypic.Numerics;

// Uses IEqualityOperators{T,T,bool} rather than IEquatable<T> so NA/NaN semantics match
// SpanPrimitives.Equals (see SpanPrimitives.Equals for details).
public static partial class SeriesPrimitives
{
    /// <summary>Reserved — call the typed <c>Equals</c> overloads instead.</summary>
    [Obsolete("Not supported", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static new bool Equals(object? a, object? b)
    {
        throw new NotSupportedException();
    }

    /// <summary>Element-wise <c>x == y</c> comparison.</summary>
    public static Series<bool> Equals<T>(IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var result = new bool[x.Length];
        SpanPrimitives.Equals(x.AsReadOnlySpan(), y.AsReadOnlySpan(), result);
        return new Series<bool>(result, x.Name);
    }

    /// <summary>Element-wise <c>x == y</c> comparison.</summary>
    public static Series<bool> Equals<T>(IReadOnlySeries<T> x, T y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        var span = x.AsReadOnlySpan();
        var result = new bool[x.Length];
        SpanPrimitives.Equals(in span, in y, result);
        return new Series<bool>(result, x.Name);
    }

    /// <summary>Returns <see langword="true"/> when every element equals the corresponding element of the other sequence (or scalar).</summary>
    public static bool EqualsAll<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var xSpan = x.AsReadOnlySpan();
        var ySpan = y.AsReadOnlySpan();
        return SpanPrimitives.EqualsAll(in xSpan, in ySpan);
    }

    /// <summary>Returns <see langword="true"/> when every element equals the corresponding element of the other sequence (or scalar).</summary>
    public static bool EqualsAll<T>(this IReadOnlySeries<T> x, T y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        var xSpan = x.AsReadOnlySpan();
        return SpanPrimitives.EqualsAll(in xSpan, in y);
    }

    /// <summary>Returns <see langword="true"/> when any element equals the corresponding element of the other sequence (or scalar).</summary>
    public static bool EqualsAny<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var xSpan = x.AsReadOnlySpan();
        var ySpan = y.AsReadOnlySpan();
        return SpanPrimitives.EqualsAny(in xSpan, in ySpan);
    }

    /// <summary>Returns <see langword="true"/> when any element equals the corresponding element of the other sequence (or scalar).</summary>
    public static bool EqualsAny<T>(this IReadOnlySeries<T> x, T y)
        where T : IEquatable<T>, IEqualityOperators<T, T, bool>
    {
        ArgumentNullException.ThrowIfNull(x);
        var xSpan = x.AsReadOnlySpan();
        return SpanPrimitives.EqualsAny(in xSpan, in y);
    }
}
