// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>
/// <see cref="TensorPrimitives"/> calls that also vectorize spans of <see cref="NaFloat{T}"/>, the sums of
/// <see cref="NaInt{T}"/>, and for int and long also its extremes and the addition of two spans.
/// </summary>
/// <remarks>
/// TensorPrimitives vectorizes only primitive element types and loops over any other type one element
/// at a time. <see cref="NaFloat{T}"/> is a sequential struct whose one field is its IEEE value, and its
/// operators apply the same operation to that value, with NaN as NA. Running the kernel on the wrapped
/// double or float values gives the same results several values at a time. The type tests fold away
/// for a concrete value type. The extremes of <see cref="NaInt{T}"/> of long keep its operators unless the hardware has
/// vectors of 256 bits, because a vector of 128 bits holds only two of its elements and takes longer for a long span.
/// </remarks>
internal static class ElementwiseKernels
{
    internal interface IBinary
    {
        static abstract void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T>;

        static abstract void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T>;
    }

    internal interface IUnary
    {
        static abstract void Invoke<T>(ReadOnlySpan<T> x, Span<T> destination)
            where T : INumberBase<T>;
    }

    public static void Binary<T, TOperation>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : struct, INumber<T>
        where TOperation : IBinary
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            TOperation.Invoke(
                SpanViews.As<T, double>(x), SpanViews.As<T, double>(y), SpanViews.As<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(
                SpanViews.As<T, float>(x), SpanViews.As<T, float>(y), SpanViews.As<T, float>(destination));
        }
        else
        {
            TOperation.Invoke(x, y, destination);
        }
    }

    public static void Binary<T, TOperation>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : struct, INumber<T>
        where TOperation : IBinary
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            TOperation.Invoke(SpanViews.As<T, double>(x), Value<T, double>(y), SpanViews.As<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(SpanViews.As<T, float>(x), Value<T, float>(y), SpanViews.As<T, float>(destination));
        }
        else
        {
            TOperation.Invoke(x, y, destination);
        }
    }

    public static void Unary<T, TOperation>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, INumberBase<T>
        where TOperation : IUnary
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            TOperation.Invoke(SpanViews.As<T, double>(x), SpanViews.As<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(SpanViews.As<T, float>(x), SpanViews.As<T, float>(destination));
        }
        else
        {
            TOperation.Invoke(x, destination);
        }
    }

    public static void Clamp<T>(ReadOnlySpan<T> x, T min, T max, Span<T> destination)
        where T : struct, INumber<T>
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            PinnedPrimitives.Clamp(
                SpanViews.As<T, double>(x),
                Value<T, double>(min),
                Value<T, double>(max),
                SpanViews.As<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            PinnedPrimitives.Clamp(
                SpanViews.As<T, float>(x),
                Value<T, float>(min),
                Value<T, float>(max),
                SpanViews.As<T, float>(destination));
        }
        else
        {
            PinnedPrimitives.Clamp(x, min, max, destination);
        }
    }

    public static T Max<T>(ReadOnlySpan<T> x)
        where T : struct, INumber<T>
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            return Wrap<T, double>(TensorPrimitives.Max(SpanViews.As<T, double>(x)));
        }

        if (typeof(T) == typeof(NaFloat<float>))
        {
            return Wrap<T, float>(TensorPrimitives.Max(SpanViews.As<T, float>(x)));
        }

        // The search for NA stops at the first one.
        if (typeof(T) == typeof(NaInt<int>))
        {
            var values = SpanViews.As<T, int>(x);
            return Wrap<T, int>(values.Contains(int.MaxValue) ? int.MaxValue : TensorPrimitives.Max(values));
        }

        if (typeof(T) == typeof(NaInt<long>) && Vector256.IsHardwareAccelerated)
        {
            var values = SpanViews.As<T, long>(x);
            return Wrap<T, long>(values.Contains(long.MaxValue) ? long.MaxValue : TensorPrimitives.Max(values));
        }

        return TensorPrimitives.Max(x);
    }

    public static T Min<T>(ReadOnlySpan<T> x)
        where T : struct, INumber<T>
    {
        if (typeof(T) == typeof(NaFloat<double>))
        {
            return Wrap<T, double>(TensorPrimitives.Min(SpanViews.As<T, double>(x)));
        }

        if (typeof(T) == typeof(NaFloat<float>))
        {
            return Wrap<T, float>(TensorPrimitives.Min(SpanViews.As<T, float>(x)));
        }

        if (typeof(T) == typeof(NaInt<int>))
        {
            var values = SpanViews.As<T, int>(x);
            return Wrap<T, int>(values.Contains(int.MaxValue) ? int.MaxValue : TensorPrimitives.Min(values));
        }

        if (typeof(T) == typeof(NaInt<long>) && Vector256.IsHardwareAccelerated)
        {
            var values = SpanViews.As<T, long>(x);
            return Wrap<T, long>(values.Contains(long.MaxValue) ? long.MaxValue : TensorPrimitives.Min(values));
        }

        return TensorPrimitives.Min(x);
    }

    /// <summary>Sums the values. A floating-point sum adds them in an order that suits the hardware.</summary>
    public static T Sum<T>(ReadOnlySpan<T> x)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
    {
        if (typeof(T) == typeof(NaFloat<double>) || typeof(T) == typeof(double))
        {
            return Wrap<T, double>(SumValues(SpanViews.As<T, double>(x)));
        }

        if (typeof(T) == typeof(NaFloat<float>) || typeof(T) == typeof(float))
        {
            return Wrap<T, float>(SumValues(SpanViews.As<T, float>(x)));
        }

        if (typeof(T) == typeof(NaFloat<Half>) || typeof(T) == typeof(Half))
        {
            return Wrap<T, Half>(SumValues(SpanViews.As<T, Half>(x)));
        }

        // The + operator throws for a partial sum that equals the sentinel, even if the total does not. These are the
        // types that a series holds, apart from DateTime64, whose own addition checks its range.
        return typeof(T) == typeof(NaInt<int>) ? SumNaInt<T, int>(x)
            : typeof(T) == typeof(NaInt<long>) ? SumNaInt<T, long>(x)
            : typeof(T) == typeof(NaInt<short>) ? SumNaInt<T, short>(x)
            : typeof(T) == typeof(NaInt<sbyte>) ? SumNaInt<T, sbyte>(x)
            : typeof(T) == typeof(NaInt<Int128>) ? SumNaInt<T, Int128>(x)
            : typeof(T) == typeof(NaInt<uint>) ? SumNaInt<T, uint>(x)
            : typeof(T) == typeof(NaInt<ulong>) ? SumNaInt<T, ulong>(x)
            : typeof(T) == typeof(NaInt<ushort>) ? SumNaInt<T, ushort>(x)
            : typeof(T) == typeof(NaInt<byte>) ? SumNaInt<T, byte>(x)
            : typeof(T) == typeof(NaInt<UInt128>) ? SumNaInt<T, UInt128>(x)
            : PinnedPrimitives.Sum(x);
    }

    private static T SumNaInt<T, TValue>(ReadOnlySpan<T> x)
        where TValue : struct, IBinaryInteger<TValue>, IMinMaxValue<TValue>
    {
        return Wrap<T, NaInt<TValue>>(NaNumberPrimitives.Sum(SpanViews.As<T, NaInt<TValue>>(x)));
    }

    // TensorPrimitives adds every nth value separately. One of those sums can overflow although the whole sum fits, and
    // two that overflow in opposite directions give NaN, which can mean that a value is missing.
    internal static TValue SumValues<TValue>(ReadOnlySpan<TValue> x)
        where TValue : struct, IFloatingPointIeee754<TValue>
    {
        var sum = PinnedPrimitives.Sum(x);
        if (TValue.IsFinite(sum) || TensorPrimitives.IsNaNAny(x))
        {
            return sum;
        }

        var unbounded = new UnboundedSum<TValue>();
        foreach (var value in x)
        {
            unbounded.Add(value);
        }

        return unbounded.Total;
    }

    private static TValue Value<T, TValue>(T value)
        where T : struct
        where TValue : struct
    {
        return SpanViews.As<T, TValue>(new ReadOnlySpan<T>(in value))[0];
    }

    private static T Wrap<T, TValue>(TValue value)
        where TValue : struct
    {
        Debug.Assert(typeof(T) == typeof(TValue)
            || (typeof(T) == typeof(NaFloat<double>) && typeof(TValue) == typeof(double))
            || (typeof(T) == typeof(NaFloat<float>) && typeof(TValue) == typeof(float))
            || (typeof(T) == typeof(NaFloat<Half>) && typeof(TValue) == typeof(Half))
            || (typeof(T) == typeof(NaInt<int>) && typeof(TValue) == typeof(int))
            || (typeof(T) == typeof(NaInt<long>) && typeof(TValue) == typeof(long)));
        // SAFETY: T is TValue, NaFloat<TValue> or NaInt<TValue>. The last two are sequential structs whose one field is
        // a TValue, so they have the same size and layout as it, and any TValue is a valid T.
        unsafe
        {
            return Unsafe.BitCast<TValue, T>(value);
        }
    }

    internal readonly struct Add : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T>
        {
            if (typeof(T) == typeof(NaInt<int>))
            {
                AddNaInt<T, int>(x, y, destination);
            }
            else if (typeof(T) == typeof(NaInt<long>))
            {
                AddNaInt<T, long>(x, y, destination);
            }
            else
            {
                PinnedPrimitives.Add(x, y, destination);
            }
        }

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Add(x, y, destination);

        private static void AddNaInt<T, TValue>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where TValue : struct, IBinaryInteger<TValue>, IMinMaxValue<TValue> =>
            NaNumberPrimitives.Add(
                SpanViews.As<T, NaInt<TValue>>(x),
                SpanViews.As<T, NaInt<TValue>>(y),
                SpanViews.As<T, NaInt<TValue>>(destination));
    }

    internal readonly struct Subtract : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Subtract(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Subtract(x, y, destination);
    }

    internal readonly struct Multiply : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Multiply(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Multiply(x, y, destination);
    }

    internal readonly struct Divide : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Divide(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => PinnedPrimitives.Divide(x, y, destination);
    }

    internal readonly struct Negate : IUnary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, Span<T> destination)
            where T : INumberBase<T> => PinnedPrimitives.Negate(x, destination);
    }

    internal readonly struct Abs : IUnary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, Span<T> destination)
            where T : INumberBase<T> => PinnedPrimitives.Abs(x, destination);
    }
}
