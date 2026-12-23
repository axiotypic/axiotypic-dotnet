// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

internal static partial class NumericsNumberHelper
{
    // Let custom numeric types handle their own conversion to DateTime64. For the
    // built-in types, use the same narrowing and overflow rules as Int64 itself.
    private static bool IsInt64Source<T>()
    {
        return typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte)
            || typeof(T) == typeof(short) || typeof(T) == typeof(ushort)
            || typeof(T) == typeof(int) || typeof(T) == typeof(uint)
            || typeof(T) == typeof(long) || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint)
            || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(BFloat16)
            || typeof(T) == typeof(Half) || typeof(T) == typeof(float)
            || typeof(T) == typeof(double) || typeof(T) == typeof(decimal)
            || typeof(T) == typeof(NFloat) || typeof(T) == typeof(Decimal32)
            || typeof(T) == typeof(Decimal64) || typeof(T) == typeof(Decimal128)
            || typeof(T) == typeof(char);
    }

    internal static bool TryConvertToInt64Checked<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        var supported = IsInt64Source<TOther>();
        result = supported ? long.CreateChecked(value) : default;
        return supported;
    }

    internal static bool TryConvertToInt64Saturating<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        var supported = IsInt64Source<TOther>();
        result = supported ? long.CreateSaturating(value) : default;
        return supported;
    }

    internal static bool TryConvertToInt64Truncating<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        var supported = IsInt64Source<TOther>();
        result = supported ? long.CreateTruncating(value) : default;
        return supported;
    }
}
