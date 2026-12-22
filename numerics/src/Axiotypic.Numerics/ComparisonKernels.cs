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
/// The vector comparisons give exactly what the scalar operators give for the primitive integer and IEEE
/// types. Integer comparisons are exact. IEEE comparisons are ordered, so NaN compares false and unequal,
/// and the two zeros compare equal. <see cref="NaFloat{T}"/> operators compare the wrapped double or float
/// values, so its spans run the same kernels over those values. The <c>Try</c> methods return false for
/// any other element type, including <see cref="NaInt{T}"/>, whose operators also test for the NA
/// sentinel, and leave the caller to loop over the operators.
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

    /// <summary>Writes <c>x[i] op y[i]</c> to each element, or returns false for an unsupported type.</summary>
    public static bool TryCompare<T, TOperation>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<bool> destination)
        where TOperation : IComparison
    {
        Debug.Assert(x.Length == y.Length && x.Length == destination.Length);
        if (typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>))
        {
            Compare<double, TOperation>(Values<T, double>(x), Values<T, double>(y), destination);
        }
        else if (typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>))
        {
            Compare<float, TOperation>(Values<T, float>(x), Values<T, float>(y), destination);
        }
        else if (typeof(T) == typeof(long))
        {
            Compare<long, TOperation>(Values<T, long>(x), Values<T, long>(y), destination);
        }
        else if (typeof(T) == typeof(int))
        {
            Compare<int, TOperation>(Values<T, int>(x), Values<T, int>(y), destination);
        }
        else if (typeof(T) == typeof(short))
        {
            Compare<short, TOperation>(Values<T, short>(x), Values<T, short>(y), destination);
        }
        else if (typeof(T) == typeof(sbyte))
        {
            Compare<sbyte, TOperation>(Values<T, sbyte>(x), Values<T, sbyte>(y), destination);
        }
        else if (typeof(T) == typeof(ulong))
        {
            Compare<ulong, TOperation>(Values<T, ulong>(x), Values<T, ulong>(y), destination);
        }
        else if (typeof(T) == typeof(uint))
        {
            Compare<uint, TOperation>(Values<T, uint>(x), Values<T, uint>(y), destination);
        }
        else if (typeof(T) == typeof(ushort))
        {
            Compare<ushort, TOperation>(Values<T, ushort>(x), Values<T, ushort>(y), destination);
        }
        else if (typeof(T) == typeof(byte))
        {
            Compare<byte, TOperation>(Values<T, byte>(x), Values<T, byte>(y), destination);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>Writes <c>x[i] op y</c> to each element, or returns false for an unsupported type.</summary>
    public static bool TryCompare<T, TOperation>(ReadOnlySpan<T> x, T y, Span<bool> destination)
        where TOperation : IComparison
    {
        Debug.Assert(x.Length == destination.Length);
        if (typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>))
        {
            Compare<double, TOperation>(Values<T, double>(x), Value<T, double>(y), destination);
        }
        else if (typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>))
        {
            Compare<float, TOperation>(Values<T, float>(x), Value<T, float>(y), destination);
        }
        else if (typeof(T) == typeof(long))
        {
            Compare<long, TOperation>(Values<T, long>(x), Value<T, long>(y), destination);
        }
        else if (typeof(T) == typeof(int))
        {
            Compare<int, TOperation>(Values<T, int>(x), Value<T, int>(y), destination);
        }
        else if (typeof(T) == typeof(short))
        {
            Compare<short, TOperation>(Values<T, short>(x), Value<T, short>(y), destination);
        }
        else if (typeof(T) == typeof(sbyte))
        {
            Compare<sbyte, TOperation>(Values<T, sbyte>(x), Value<T, sbyte>(y), destination);
        }
        else if (typeof(T) == typeof(ulong))
        {
            Compare<ulong, TOperation>(Values<T, ulong>(x), Value<T, ulong>(y), destination);
        }
        else if (typeof(T) == typeof(uint))
        {
            Compare<uint, TOperation>(Values<T, uint>(x), Value<T, uint>(y), destination);
        }
        else if (typeof(T) == typeof(ushort))
        {
            Compare<ushort, TOperation>(Values<T, ushort>(x), Value<T, ushort>(y), destination);
        }
        else if (typeof(T) == typeof(byte))
        {
            Compare<byte, TOperation>(Values<T, byte>(x), Value<T, byte>(y), destination);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Finds whether <c>x[i] == y[i]</c> for every element or for any element, or returns false for an
    /// unsupported type.
    /// </summary>
    /// <param name="x">The left operands.</param>
    /// <param name="y">The right operands.</param>
    /// <param name="all">Whether to require every element, rather than any one, to compare equal.</param>
    /// <param name="result">Whether every element or any element compares equal.</param>
    public static bool TryEqual<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool all, out bool result)
    {
        Debug.Assert(x.Length == y.Length);
        if (typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>))
        {
            result = EqualsAllOrAny(Values<T, double>(x), Values<T, double>(y), all);
        }
        else if (typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>))
        {
            result = EqualsAllOrAny(Values<T, float>(x), Values<T, float>(y), all);
        }
        else if (typeof(T) == typeof(long))
        {
            result = EqualsAllOrAny(Values<T, long>(x), Values<T, long>(y), all);
        }
        else if (typeof(T) == typeof(int))
        {
            result = EqualsAllOrAny(Values<T, int>(x), Values<T, int>(y), all);
        }
        else if (typeof(T) == typeof(short))
        {
            result = EqualsAllOrAny(Values<T, short>(x), Values<T, short>(y), all);
        }
        else if (typeof(T) == typeof(sbyte))
        {
            result = EqualsAllOrAny(Values<T, sbyte>(x), Values<T, sbyte>(y), all);
        }
        else if (typeof(T) == typeof(ulong))
        {
            result = EqualsAllOrAny(Values<T, ulong>(x), Values<T, ulong>(y), all);
        }
        else if (typeof(T) == typeof(uint))
        {
            result = EqualsAllOrAny(Values<T, uint>(x), Values<T, uint>(y), all);
        }
        else if (typeof(T) == typeof(ushort))
        {
            result = EqualsAllOrAny(Values<T, ushort>(x), Values<T, ushort>(y), all);
        }
        else if (typeof(T) == typeof(byte))
        {
            result = EqualsAllOrAny(Values<T, byte>(x), Values<T, byte>(y), all);
        }
        else
        {
            result = false;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Finds whether <c>x[i] == y</c> for every element or for any element, or returns false for an
    /// unsupported type.
    /// </summary>
    /// <param name="x">The left operands.</param>
    /// <param name="y">The right operand.</param>
    /// <param name="all">Whether to require every element, rather than any one, to compare equal.</param>
    /// <param name="result">Whether every element or any element compares equal.</param>
    public static bool TryEqual<T>(ReadOnlySpan<T> x, T y, bool all, out bool result)
    {
        if (typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>))
        {
            result = EqualsAllOrAny(Values<T, double>(x), Value<T, double>(y), all);
        }
        else if (typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>))
        {
            result = EqualsAllOrAny(Values<T, float>(x), Value<T, float>(y), all);
        }
        else if (typeof(T) == typeof(long))
        {
            result = EqualsAllOrAny(Values<T, long>(x), Value<T, long>(y), all);
        }
        else if (typeof(T) == typeof(int))
        {
            result = EqualsAllOrAny(Values<T, int>(x), Value<T, int>(y), all);
        }
        else if (typeof(T) == typeof(short))
        {
            result = EqualsAllOrAny(Values<T, short>(x), Value<T, short>(y), all);
        }
        else if (typeof(T) == typeof(sbyte))
        {
            result = EqualsAllOrAny(Values<T, sbyte>(x), Value<T, sbyte>(y), all);
        }
        else if (typeof(T) == typeof(ulong))
        {
            result = EqualsAllOrAny(Values<T, ulong>(x), Value<T, ulong>(y), all);
        }
        else if (typeof(T) == typeof(uint))
        {
            result = EqualsAllOrAny(Values<T, uint>(x), Value<T, uint>(y), all);
        }
        else if (typeof(T) == typeof(ushort))
        {
            result = EqualsAllOrAny(Values<T, ushort>(x), Value<T, ushort>(y), all);
        }
        else if (typeof(T) == typeof(byte))
        {
            result = EqualsAllOrAny(Values<T, byte>(x), Value<T, byte>(y), all);
        }
        else
        {
            result = false;
            return false;
        }

        return true;
    }

    private static void Compare<T, TOperation>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<bool> destination)
        where T : struct, IComparisonOperators<T, T, bool>
        where TOperation : IComparison
    {
        Compare<T, TOperation, Elements>(x, y, default, destination);
    }

    private static void Compare<T, TOperation>(ReadOnlySpan<T> x, T y, Span<bool> destination)
        where T : struct, IComparisonOperators<T, T, bool>
        where TOperation : IComparison
    {
        Compare<T, TOperation, Broadcast>(x, default, y, destination);
    }

    // Each vector step compares as many elements as a vector has bytes. Narrowing the all-ones or all-zeros lane
    // masks keeps one all-ones or zero byte per element, and the low bit of that byte is the bool.
    private static void Compare<T, TOperation, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, T scalar,
        Span<bool> destination)
        where T : struct, IComparisonOperators<T, T, bool>
        where TOperation : IComparison
        where TRight : IRight
    {
        var bytes = Bytes(destination);
        var i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var right = Vector256.Create(scalar);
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
            var right = Vector128.Create(scalar);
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

        for (; i < x.Length; i++)
        {
            destination[i] = TOperation.Invoke(x[i], TRight.IsScalar ? scalar : y[i]);
        }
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

    private static bool EqualsAllOrAny<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool all)
        where T : struct, IEqualityOperators<T, T, bool>
    {
        return EqualsAllOrAny<T, Elements>(x, y, default, all);
    }

    private static bool EqualsAllOrAny<T>(ReadOnlySpan<T> x, T y, bool all)
        where T : struct, IEqualityOperators<T, T, bool>
    {
        return EqualsAllOrAny<T, Broadcast>(x, default, y, all);
    }

    // Stops at the first vector that settles the result, as the scalar loop stops at the first element.
    private static bool EqualsAllOrAny<T, TRight>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, T scalar, bool all)
        where T : struct, IEqualityOperators<T, T, bool>
        where TRight : IRight
    {
        var i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var broadcast = Vector256.Create(scalar);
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
        else if (Vector128.IsHardwareAccelerated)
        {
            var broadcast = Vector128.Create(scalar);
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
            if ((x[i] == (TRight.IsScalar ? scalar : y[i])) != all)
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

    private static ReadOnlySpan<TValue> Values<T, TValue>(ReadOnlySpan<T> span)
        where TValue : struct
    {
        Debug.Assert(typeof(T) == typeof(TValue) || typeof(T) == typeof(NaFloat<double>)
            || typeof(T) == typeof(NaFloat<float>));
        // SAFETY: the type checks pair T with TValue itself or with NaFloat<TValue>, a sequential struct whose
        // one field is a TValue, so the two have the same size and layout. The view keeps the span's bounds
        // and lifetime.
        unsafe
        {
            return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, TValue>(ref MemoryMarshal.GetReference(span)),
                span.Length);
        }
    }

    private static TValue Value<T, TValue>(T value)
        where TValue : struct
    {
        return Values<T, TValue>(new ReadOnlySpan<T>(in value))[0];
    }

    // Selects at compile time whether the right operand is a span or one value for every element.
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
