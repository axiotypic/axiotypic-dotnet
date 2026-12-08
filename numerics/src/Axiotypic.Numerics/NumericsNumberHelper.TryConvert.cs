// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class NumericsNumberHelper
{
    /// <summary>
    /// Tries to convert a <typeparamref name="TOther"/> value to a <see cref="long"/> value,
    /// throwing an overflow exception for any values that fall outside the representable range of the current type
    /// </summary>
    internal static bool TryConvertToInt64Checked<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        // todo: complete
        // see: https://source.dot.net/#System.Private.CoreLib/src/libraries/System.Private.CoreLib/src/System/Int64.cs

        if (typeof(TOther) == typeof(byte))
        {
            var actualValue = (byte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(long))
        {
            result = (long)(object)value;
            return true;
        }
        else if (typeof(TOther) == typeof(double))
        {
            var actualValue = (double)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(short))
        {
            var actualValue = (short)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(int))
        {
            var actualValue = (int)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ushort))
        {
            var actualValue = (ushort)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(uint))
        {
            var actualValue = (uint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ulong))
        {
            var actualValue = (ulong)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(UInt128))
        {
            var actualValue = (UInt128)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(float))
        {
            var actualValue = (float)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(Half))
        {
            var actualValue = (Half)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(Int128))
        {
            var actualValue = (Int128)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(nint))
        {
            var actualValue = (nint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(nuint))
        {
            var actualValue = (nuint)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(sbyte))
        {
            var actualValue = (sbyte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(decimal))
        {
            var actualValue = (decimal)(object)value;
            result = checked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(char))
        {
            var actualValue = (char)(object)value;
            result = actualValue;
            return true;
        }
        else
        {
            result = default;
            return false;
        }
    }

    /// <summary>
    /// Tries to convert a <typeparamref name="TOther"/> value to a <see cref="long"/>, saturating values
    /// outside the representable range to <see cref="long.MinValue"/> or <see cref="long.MaxValue"/>.
    /// </summary>
    internal static bool TryConvertToInt64Saturating<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        // todo: complete
        // see: https://source.dot.net/#System.Private.CoreLib/src/libraries/System.Private.CoreLib/src/System/Int64.cs

        if (typeof(TOther) == typeof(byte))
        {
            var actualValue = (byte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(long))
        {
            result = (long)(object)value;
            return true;
        }
        else if (typeof(TOther) == typeof(double))
        {
            var actualValue = (double)(object)value;
            result = double.IsNaN(actualValue) ? 0L :
                     (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(Half))
        {
            var actualValue = (Half)(object)value;
            result = Half.IsNaN(actualValue) ? 0L :
                     (actualValue == Half.PositiveInfinity) ? long.MaxValue :
                     (actualValue == Half.NegativeInfinity) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(short))
        {
            var actualValue = (short)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(int))
        {
            var actualValue = (int)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ushort))
        {
            var actualValue = (ushort)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(uint))
        {
            var actualValue = (uint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ulong))
        {
            var actualValue = (ulong)(object)value;
            result = actualValue > long.MaxValue ? long.MaxValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(Int128))
        {
            var actualValue = (Int128)(object)value;
            result = (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(UInt128))
        {
            var actualValue = (UInt128)(object)value;
            result = actualValue > (UInt128)long.MaxValue ? long.MaxValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(nint))
        {
            var actualValue = (nint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(nuint))
        {
            var actualValue = (nuint)(object)value;
            result = UIntPtr.Size < sizeof(long) || actualValue <= unchecked((nuint)long.MaxValue)
                ? (long)actualValue
                : long.MaxValue;
            return true;
        }
        else if (typeof(TOther) == typeof(sbyte))
        {
            var actualValue = (sbyte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(float))
        {
            var actualValue = (float)(object)value;
            result = float.IsNaN(actualValue) ? 0L :
                     (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(decimal))
        {
            var actualValue = (decimal)(object)value;
            result = (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(char))
        {
            var actualValue = (char)(object)value;
            result = actualValue;
            return true;
        }
        else
        {
            result = default;
            return false;
        }
    }

    /// <summary>
    /// Tries to convert a <typeparamref name="TOther"/> value to a <see cref="long"/>, truncating values
    /// outside the representable range.
    /// </summary>
    internal static bool TryConvertToInt64Truncating<TOther>(TOther value, out long result)
        where TOther : INumberBase<TOther>
    {
        // todo: complete
        // see: https://source.dot.net/#System.Private.CoreLib/src/libraries/System.Private.CoreLib/src/System/Int64.cs

        if (typeof(TOther) == typeof(byte))
        {
            var actualValue = (byte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(long))
        {
            result = (long)(object)value;
            return true;
        }
        else if (typeof(TOther) == typeof(double))
        {
            var actualValue = (double)(object)value;
            // Truncating semantics for floating-point sources (matches Int64.CreateTruncating):
            // NaN -> 0; values outside [long.MinValue, long.MaxValue] (including +/-Infinity)
            // saturate to the nearest endpoint; otherwise unchecked truncation.
            result = double.IsNaN(actualValue) ? 0L :
                     (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(Half))
        {
            var actualValue = (Half)(object)value;
            result = Half.IsNaN(actualValue) ? 0L :
                     (actualValue == Half.PositiveInfinity) ? long.MaxValue :
                     (actualValue == Half.NegativeInfinity) ? long.MinValue : unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(short))
        {
            var actualValue = (short)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(int))
        {
            var actualValue = (int)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ushort))
        {
            var actualValue = (ushort)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(uint))
        {
            var actualValue = (uint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(ulong))
        {
            var actualValue = (ulong)(object)value;
            result = unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(Int128))
        {
            var actualValue = (Int128)(object)value;
            result = (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(UInt128))
        {
            var actualValue = (UInt128)(object)value;
            result = unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(nint))
        {
            var actualValue = (nint)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(nuint))
        {
            var actualValue = (nuint)(object)value;
            result = unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(sbyte))
        {
            var actualValue = (sbyte)(object)value;
            result = actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(float))
        {
            var actualValue = (float)(object)value;
            result = float.IsNaN(actualValue) ? 0L :
                     (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : unchecked((long)actualValue);
            return true;
        }
        else if (typeof(TOther) == typeof(decimal))
        {
            var actualValue = (decimal)(object)value;
            result = (actualValue >= long.MaxValue) ? long.MaxValue :
                     (actualValue <= long.MinValue) ? long.MinValue : (long)actualValue;
            return true;
        }
        else if (typeof(TOther) == typeof(char))
        {
            var actualValue = (char)(object)value;
            result = actualValue;
            return true;
        }
        else
        {
            result = default;
            return false;
        }
    }
}
