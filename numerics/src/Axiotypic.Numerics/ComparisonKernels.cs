// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>
/// Element-wise comparisons by operator that compare several elements at a time.
/// </summary>
/// <remarks>
/// The vector comparisons give exactly what the scalar operators give for the element types of a vector, which are
/// the primitive integers, float and double. Integer comparisons are exact. IEEE comparisons are ordered, so NaN
/// compares false and unequal, and the two zeros compare equal. <see cref="NaFloat{T}"/> operators compare the wrapped
/// double or float values, so its spans run the same kernels over those values. <see cref="NaInt{T}"/> of int
/// runs them over the wrapped integers and clears the lanes that hold the NA sentinel. Any other element type is
/// compared with its operators. That includes <see cref="NaInt{T}"/> of long, because a vector of 128 bits holds only
/// two of its elements and saves no time.
/// </remarks>
internal static class ComparisonKernels
{
    internal interface IComparison
    {
        static abstract bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool>;

        static abstract Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y);

        static abstract Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y);
    }

    /// <summary>
    /// Writes <c>x[i] op y[i]</c> to the leading elements that fill whole vectors, and returns how many it wrote. That
    /// is none for a type without a vector form. The caller compares the rest with the operator.
    /// </summary>
    public static int Compare<T, TOperation>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<bool> destination)
        where TOperation : IComparison
    {
        Debug.Assert(x.Length == y.Length);
        return Compare<T, TOperation, Elements>(x, y, destination);
    }

    /// <summary>Writes <c>x[i] op y</c> in the same way.</summary>
    public static int Compare<T, TOperation>(ReadOnlySpan<T> x, T y, Span<bool> destination)
        where TOperation : IComparison
    {
        return Compare<T, TOperation, Broadcast>(x, new ReadOnlySpan<T>(in y), destination);
    }

    private static int Compare<T, TOperation, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<bool> destination)
        where TOperation : IComparison
        where TRight : IRight
    {
        Debug.Assert(x.Length == destination.Length);
        return typeof(T) == typeof(NaFloat<double>)
            ? CompareVectors<double, TOperation, TRight>(
                SpanViews.As<T, double>(x), SpanViews.As<T, double>(y), destination)
            : typeof(T) == typeof(NaFloat<float>)
            ? CompareVectors<float, TOperation, TRight>(
                SpanViews.As<T, float>(x), SpanViews.As<T, float>(y), destination)
            : typeof(T) == typeof(NaInt<int>)
            ? CompareVectors<int, Known<TOperation>, TRight>(
                SpanViews.As<T, int>(x), SpanViews.As<T, int>(y), destination)
            : CompareVectors<T, TOperation, TRight>(x, y, destination);
    }

    /// <summary>Returns whether <c>x[i] == y[i]</c> for every element, or for any element.</summary>
    /// <param name="x">The left operands.</param>
    /// <param name="y">The right operands.</param>
    /// <param name="all">Whether to require every element, rather than any one, to compare equal.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrAny<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool all)
        where T : IEqualityOperators<T, T, bool>
    {
        Debug.Assert(x.Length == y.Length);
        return EqualsAllOrAny<T, Elements>(x, y, all);
    }

    /// <summary>Returns whether <c>x[i] == y</c> for every element, or for any element.</summary>
    /// <param name="x">The left operands.</param>
    /// <param name="y">The right operand.</param>
    /// <param name="all">Whether to require every element, rather than any one, to compare equal.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrAny<T>(ReadOnlySpan<T> x, T y, bool all)
        where T : IEqualityOperators<T, T, bool>
    {
        return EqualsAllOrAny<T, Broadcast>(x, new ReadOnlySpan<T>(in y), all);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool EqualsAllOrAny<T, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool all)
        where T : IEqualityOperators<T, T, bool>
        where TRight : IRight
    {
        return typeof(T) == typeof(NaFloat<double>)
            ? EqualsValues<double, TRight>(SpanViews.As<T, double>(x), SpanViews.As<T, double>(y), all)
            : typeof(T) == typeof(NaFloat<float>)
            ? EqualsValues<float, TRight>(SpanViews.As<T, float>(x), SpanViews.As<T, float>(y), all)
            : EqualsValues<T, TRight>(x, y, all);
    }

    // Each vector step compares as many elements as a vector has bytes. Narrowing the all-ones or all-zeros lane
    // masks keeps one all-ones or zero byte per element, and the low bit of that byte is the bool.
    private static int CompareVectors<T, TOperation, TRight>(
        ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<bool> destination)
        where TOperation : IComparison
        where TRight : IRight
    {
        if (!Vector128<T>.IsSupported)
        {
            return 0;
        }

        var bytes = Bytes(destination);
        var i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var right = TRight.IsScalar ? Vector256.Create(y[0]) : default;
            for (; i <= x.Length - Vector256<byte>.Count; i += Vector256<byte>.Count)
            {
                var block = TRight.IsScalar ? default : y[i..];
                var mask = Pack(
                    Mask<T, TOperation, TRight>(x[i..], block, right, 0),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 1),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 2),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 3),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 4),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 5),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 6),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 7));
                (mask & Vector256<byte>.One).CopyTo(bytes[i..]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var right = TRight.IsScalar ? Vector128.Create(y[0]) : default;
            for (; i <= x.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                var block = TRight.IsScalar ? default : y[i..];
                var mask = Pack(
                    Mask<T, TOperation, TRight>(x[i..], block, right, 0),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 1),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 2),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 3),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 4),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 5),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 6),
                    Mask<T, TOperation, TRight>(x[i..], block, right, 7));
                (mask & Vector128<byte>.One).CopyTo(bytes[i..]);
            }
        }

        return i;
    }

    // Compares the k-th vector of a block. A block holds as many elements as a vector has bytes, so wider
    // elements need more vectors. Masks past the end of the block are never read.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<T> Mask<T, TOperation, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y,
        Vector256<T> scalar, int k)
        where TOperation : IComparison
        where TRight : IRight
    {
        var offset = k * Vector256<T>.Count;
        if (offset >= Vector256<byte>.Count)
        {
            return default;
        }

        var right = TRight.IsScalar ? scalar : Vector256.Create(y[offset..]);
        return TOperation.Invoke(Vector256.Create(x[offset..]), right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<T> Mask<T, TOperation, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y,
        Vector128<T> scalar, int k)
        where TOperation : IComparison
        where TRight : IRight
    {
        var offset = k * Vector128<T>.Count;
        if (offset >= Vector128<byte>.Count)
        {
            return default;
        }

        var right = TRight.IsScalar ? scalar : Vector128.Create(y[offset..]);
        return TOperation.Invoke(Vector128.Create(x[offset..]), right);
    }

    // Narrows the lane masks of one block, in element order, to one byte per element.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> Pack<T>(Vector256<T> m0, Vector256<T> m1, Vector256<T> m2, Vector256<T> m3,
        Vector256<T> m4, Vector256<T> m5, Vector256<T> m6, Vector256<T> m7)
    {
        if (Vector256<T>.Count == Vector256<byte>.Count)
        {
            return m0.AsByte();
        }

        if (Vector256<T>.Count == Vector256<ushort>.Count)
        {
            return Vector256.Narrow(m0.AsUInt16(), m1.AsUInt16());
        }

        if (Vector256<T>.Count == Vector256<uint>.Count)
        {
            return Vector256.Narrow(
                Vector256.Narrow(m0.AsUInt32(), m1.AsUInt32()),
                Vector256.Narrow(m2.AsUInt32(), m3.AsUInt32()));
        }

        return Vector256.Narrow(
            Vector256.Narrow(
                Vector256.Narrow(m0.AsUInt64(), m1.AsUInt64()),
                Vector256.Narrow(m2.AsUInt64(), m3.AsUInt64())),
            Vector256.Narrow(
                Vector256.Narrow(m4.AsUInt64(), m5.AsUInt64()),
                Vector256.Narrow(m6.AsUInt64(), m7.AsUInt64())));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Pack<T>(Vector128<T> m0, Vector128<T> m1, Vector128<T> m2, Vector128<T> m3,
        Vector128<T> m4, Vector128<T> m5, Vector128<T> m6, Vector128<T> m7)
    {
        if (Vector128<T>.Count == Vector128<byte>.Count)
        {
            return m0.AsByte();
        }

        if (Vector128<T>.Count == Vector128<ushort>.Count)
        {
            return Vector128.Narrow(m0.AsUInt16(), m1.AsUInt16());
        }

        if (Vector128<T>.Count == Vector128<uint>.Count)
        {
            return Vector128.Narrow(
                Vector128.Narrow(m0.AsUInt32(), m1.AsUInt32()),
                Vector128.Narrow(m2.AsUInt32(), m3.AsUInt32()));
        }

        return Vector128.Narrow(
            Vector128.Narrow(
                Vector128.Narrow(m0.AsUInt64(), m1.AsUInt64()),
                Vector128.Narrow(m2.AsUInt64(), m3.AsUInt64())),
            Vector128.Narrow(
                Vector128.Narrow(m4.AsUInt64(), m5.AsUInt64()),
                Vector128.Narrow(m6.AsUInt64(), m7.AsUInt64())));
    }

    // Stops at the first vector that settles the result, as the scalar loop stops at the first element. The public methods
    // pass a constant for all, so inlining leaves one comparison for each element.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool EqualsValues<T, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool all)
        where T : IEqualityOperators<T, T, bool>
        where TRight : IRight
    {
        var i = 0;
        if (Vector256.IsHardwareAccelerated && Vector256<T>.IsSupported)
        {
            var broadcast = TRight.IsScalar ? Vector256.Create(y[0]) : default;
            var settled = all ? Vector256<byte>.AllBitsSet : Vector256<byte>.Zero;
            for (; i <= x.Length - Vector256<T>.Count; i += Vector256<T>.Count)
            {
                var right = TRight.IsScalar ? broadcast : Vector256.Create(y[i..]);
                if (Vector256.Equals(Vector256.Create(x[i..]), right).AsByte() != settled)
                {
                    return !all;
                }
            }
        }
        else if (Vector128.IsHardwareAccelerated && Vector128<T>.IsSupported)
        {
            var broadcast = TRight.IsScalar ? Vector128.Create(y[0]) : default;
            var settled = all ? Vector128<byte>.AllBitsSet : Vector128<byte>.Zero;
            for (; i <= x.Length - Vector128<T>.Count; i += Vector128<T>.Count)
            {
                var right = TRight.IsScalar ? broadcast : Vector128.Create(y[i..]);
                if (Vector128.Equals(Vector128.Create(x[i..]), right).AsByte() != settled)
                {
                    return !all;
                }
            }
        }

        for (; i < x.Length; i++)
        {
            if ((x[i] == y[TRight.IsScalar ? 0 : i]) != all)
            {
                return !all;
            }
        }

        return all;
    }

    private static Span<byte> Bytes(Span<bool> destination)
    {
        // SAFETY: a bool is one byte, and the kernels write only 0 or 1 through the view. The view keeps the
        // span's bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<bool, byte>(destination);
        }
    }

    // Selects at compile time whether the right operand has one value for each element or one for all of them.
    private interface IRight
    {
        static abstract bool IsScalar { get; }
    }

    private readonly struct Elements : IRight
    {
        public static bool IsScalar => false;
    }

    private readonly struct Broadcast : IRight
    {
        public static bool IsScalar => true;
    }

    /// <summary>
    /// Compares the int values that <see cref="NaInt{T}"/> wraps. The largest is NA, which compares false.
    /// </summary>
    private readonly struct Known<TOperation> : IComparison
        where TOperation : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => throw new NotSupportedException();

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y)
        {
            var na = Vector128.Create(int.MaxValue).As<int, T>();
            return Vector128.AndNot(TOperation.Invoke(x, y), Vector128.Equals(x, na) | Vector128.Equals(y, na));
        }

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y)
        {
            var na = Vector256.Create(int.MaxValue).As<int, T>();
            return Vector256.AndNot(TOperation.Invoke(x, y), Vector256.Equals(x, na) | Vector256.Equals(y, na));
        }
    }

    internal readonly struct Equal : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => x == y;

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y) => Vector128.Equals(x, y);

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y) => Vector256.Equals(x, y);
    }

    internal readonly struct GreaterThan : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => x > y;

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y) => Vector128.GreaterThan(x, y);

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y) => Vector256.GreaterThan(x, y);
    }

    internal readonly struct GreaterThanOrEqual : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => x >= y;

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y) => Vector128.GreaterThanOrEqual(x, y);

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y) => Vector256.GreaterThanOrEqual(x, y);
    }

    internal readonly struct LessThan : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => x < y;

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y) => Vector128.LessThan(x, y);

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y) => Vector256.LessThan(x, y);
    }

    internal readonly struct LessThanOrEqual : IComparison
    {
        public static bool Invoke<T>(T x, T y)
            where T : IComparisonOperators<T, T, bool> => x <= y;

        public static Vector128<T> Invoke<T>(Vector128<T> x, Vector128<T> y) => Vector128.LessThanOrEqual(x, y);

        public static Vector256<T> Invoke<T>(Vector256<T> x, Vector256<T> y) => Vector256.LessThanOrEqual(x, y);
    }
}
