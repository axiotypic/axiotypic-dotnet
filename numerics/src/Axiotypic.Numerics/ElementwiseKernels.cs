// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Element-wise <see cref="TensorPrimitives"/> calls that also vectorize spans of <see cref="NaFloat{T}"/>.
/// </summary>
/// <remarks>
/// TensorPrimitives vectorizes only primitive element types and loops over any other type one element
/// at a time. <see cref="NaFloat{T}"/> is a sequential struct whose one field is its IEEE value, and its
/// operators apply the same operation to that value, with NaN as NA. Running the kernel on the wrapped
/// double or float values gives the same results several values at a time. The type tests fold away
/// for a concrete value type.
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
            TOperation.Invoke(Values<T, double>(x), Values<T, double>(y), Values<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(Values<T, float>(x), Values<T, float>(y), Values<T, float>(destination));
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
            TOperation.Invoke(Values<T, double>(x), Value<T, double>(y), Values<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(Values<T, float>(x), Value<T, float>(y), Values<T, float>(destination));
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
            TOperation.Invoke(Values<T, double>(x), Values<T, double>(destination));
        }
        else if (typeof(T) == typeof(NaFloat<float>))
        {
            TOperation.Invoke(Values<T, float>(x), Values<T, float>(destination));
        }
        else
        {
            TOperation.Invoke(x, destination);
        }
    }

    private static ReadOnlySpan<TValue> Values<T, TValue>(ReadOnlySpan<T> span)
        where T : struct
        where TValue : struct
    {
        Debug.Assert(typeof(T) == typeof(NaFloat<double>) || typeof(T) == typeof(NaFloat<float>));
        // SAFETY: T is NaFloat<TValue>, a sequential struct whose one field is a TValue, so the two have
        // the same size and layout. The view keeps the span's bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<T, TValue>(span);
        }
    }

    private static Span<TValue> Values<T, TValue>(Span<T> span)
        where T : struct
        where TValue : struct
    {
        Debug.Assert(typeof(T) == typeof(NaFloat<double>) || typeof(T) == typeof(NaFloat<float>));
        // SAFETY: as above, and any TValue written through the view is a valid NaFloat<TValue>.
        unsafe
        {
            return MemoryMarshal.Cast<T, TValue>(span);
        }
    }

    private static TValue Value<T, TValue>(T value)
        where T : struct
        where TValue : struct
    {
        return Values<T, TValue>(new ReadOnlySpan<T>(in value))[0];
    }

    internal readonly struct Add : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Add(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Add(x, y, destination);
    }

    internal readonly struct Subtract : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Subtract(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Subtract(x, y, destination);
    }

    internal readonly struct Multiply : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Multiply(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Multiply(x, y, destination);
    }

    internal readonly struct Divide : IBinary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Divide(x, y, destination);

        public static void Invoke<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
            where T : INumber<T> => TensorPrimitives.Divide(x, y, destination);
    }

    internal readonly struct Negate : IUnary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, Span<T> destination)
            where T : INumberBase<T> => TensorPrimitives.Negate(x, destination);
    }

    internal readonly struct Abs : IUnary
    {
        public static void Invoke<T>(ReadOnlySpan<T> x, Span<T> destination)
            where T : INumberBase<T> => TensorPrimitives.Abs(x, destination);
    }
}
