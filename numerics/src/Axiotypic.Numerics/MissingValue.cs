// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Says whether a series element or a category is missing: an NA value, or NaN in a built-in floating-point type.
/// </summary>
internal static class MissingValue<T>
{
    /// <summary>Gets whether <typeparamref name="T"/> has a missing value at all.</summary>
    public static readonly bool CanOccur =
        typeof(T) == typeof(double)
        || typeof(T) == typeof(float)
        || typeof(T) == typeof(Half)
        || typeof(T) == typeof(BFloat16)
        || typeof(T) == typeof(NFloat)
        || typeof(T) == typeof(Decimal32)
        || typeof(T) == typeof(Decimal64)
        || typeof(T) == typeof(Decimal128)
        || typeof(INaValue).IsAssignableFrom(typeof(T));

    public static bool Is(T value)
    {
        if (typeof(T) == typeof(double))
        {
            return double.IsNaN((double)(object)value!);
        }

        if (typeof(T) == typeof(float))
        {
            return float.IsNaN((float)(object)value!);
        }

        if (typeof(T) == typeof(Half))
        {
            return Half.IsNaN((Half)(object)value!);
        }

        if (typeof(T) == typeof(BFloat16))
        {
            return BFloat16.IsNaN((BFloat16)(object)value!);
        }

        if (typeof(T) == typeof(NFloat))
        {
            return NFloat.IsNaN((NFloat)(object)value!);
        }

        if (typeof(T) == typeof(Decimal32))
        {
            return Decimal32.IsNaN((Decimal32)(object)value!);
        }

        if (typeof(T) == typeof(Decimal64))
        {
            return Decimal64.IsNaN((Decimal64)(object)value!);
        }

        if (typeof(T) == typeof(Decimal128))
        {
            return Decimal128.IsNaN((Decimal128)(object)value!);
        }

        // A type pattern on the interface would box every value. The JIT removes the box from a cast.
        return CanOccur && value is not null && ((INaValue)value).IsNa;
    }
}
