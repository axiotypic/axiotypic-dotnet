// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Values.Units;

/// <summary>Converts decimal quantities using integer ratios, with rounding only on request.</summary>
public static class UnitConverter
{
    private const int MaxScale = 28;
    private static readonly BigInteger MaxCoefficient = new(decimal.MaxValue);

    /// <summary>Converts to the target unit without loss of precision.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The quantity kinds differ.</exception>
    /// <exception cref="NotSupportedException">The transformation is unsupported.</exception>
    /// <exception cref="ArithmeticException">The result requires rounding.</exception>
    /// <exception cref="OverflowException">The magnitude exceeds the decimal range.</exception>
    public static DecimalQuantity ConvertExact(DecimalQuantity input, UnitDefinition target)
    {
        if (TryConvertExact(input, target, out var result, out var error))
        {
            return result;
        }

        throw ConversionException(error, nameof(target));
    }

    /// <summary>Attempts an exact conversion. A failed conversion returns a null result and the reason.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static bool TryConvertExact(DecimalQuantity input, UnitDefinition target,
        [NotNullWhen(true)] out DecimalQuantity? result, out ConversionError error)
    {
        error = ConvertAmount(input, target, MaxScale, null, out var amount);
        result = error == ConversionError.None ? new DecimalQuantity(amount, target) : null;
        return result is not null;
    }

    /// <summary>Rounds the exact ratio once to the requested number of decimal places, including for the same unit.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The place count is outside 0–28 or the rounding mode is undefined.</exception>
    /// <exception cref="ArgumentException">The quantity kinds differ.</exception>
    /// <exception cref="NotSupportedException">The transformation is unsupported.</exception>
    /// <exception cref="ArithmeticException">The rounded result requires a further loss of precision to fit a decimal.</exception>
    /// <exception cref="OverflowException">The magnitude exceeds the decimal range.</exception>
    public static DecimalQuantity ConvertRounded(DecimalQuantity input, UnitDefinition target,
        int decimalPlaces, MidpointRounding rounding)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(decimalPlaces);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(decimalPlaces, MaxScale);
        if (!Enum.IsDefined(rounding))
        {
            throw new ArgumentOutOfRangeException(nameof(rounding));
        }

        var error = ConvertAmount(input, target, decimalPlaces, rounding, out var amount);
        return error == ConversionError.None
            ? new DecimalQuantity(amount, target)
            : throw ConversionException(error, nameof(target));
    }

    private static ConversionError ConvertAmount(DecimalQuantity input, UnitDefinition target,
        int places, MidpointRounding? rounding, out decimal amount)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(target);
        amount = default;
        if (input.Unit.Kind != target.Kind)
        {
            return ConversionError.WrongKind;
        }

        if (input.Unit == target)
        {
            amount = rounding is null ? input.Amount : decimal.Round(input.Amount, places, rounding.Value);
            return ConversionError.None;
        }

        if (input.Unit.ConversionKind != ConversionKind.Linear || target.ConversionKind != ConversionKind.Linear)
        {
            return ConversionError.UnsupportedConversion;
        }

        // Work on the unsigned 96-bit significand. Applying the factors in decimal could
        // overflow an intermediate product or silently round a division.
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(input.Amount, bits);
        var significand = unchecked(((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0]);
        var negative = decimal.IsNegative(input.Amount);
        var numerator = significand * input.Unit.Factor;
        var denominator = BigInteger.Pow(10, input.Amount.Scale) * target.Factor;
        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        numerator /= divisor;
        denominator /= divisor;
        if (numerator > MaxCoefficient && numerator > MaxCoefficient * denominator)
        {
            return ConversionError.Overflow;
        }

        BigInteger coefficient;
        int scale;
        if (rounding is null)
        {
            if (!TryScaleExactly(numerator, denominator, out coefficient, out scale))
            {
                return ConversionError.Inexact;
            }
        }
        else
        {
            scale = denominator.IsOne ? 0 : places;
            coefficient = BigInteger.DivRem(numerator * BigInteger.Pow(10, scale), denominator, out var remainder);
            if (!remainder.IsZero && RoundUp(coefficient, remainder, denominator, negative, rounding.Value))
            {
                coefficient++;
            }

            while (scale > 0 && coefficient % 10 == 0)
            {
                coefficient /= 10;
                scale--;
            }
        }

        if (coefficient > MaxCoefficient)
        {
            return ConversionError.Inexact;
        }

        amount = new decimal(LowWord(coefficient), LowWord(coefficient >> 32), LowWord(coefficient >> 64), negative, (byte)scale);
        return ConversionError.None;
    }

    // A reduced fraction terminates precisely when the denominator divides a power of ten.
    // Pair each factor of 2 with a factor of 5 to obtain the smallest possible decimal scale.
    private static bool TryScaleExactly(BigInteger numerator, BigInteger denominator,
        out BigInteger coefficient, out int scale)
    {
        coefficient = default;
        scale = 0;
        var twos = (int)BigInteger.TrailingZeroCount(denominator);
        // Even before reduction the denominator is at most 10^28 times a positive Int32.
        var oddPart = (UInt128)(denominator >> twos);
        var fives = 0;
        while (oddPart != 1)
        {
            var (quotient, remainder) = UInt128.DivRem(oddPart, 5);
            if (remainder != 0)
            {
                return false;
            }

            oddPart = quotient;
            fives++;
        }

        scale = Math.Max(twos, fives);
        if (scale > MaxScale)
        {
            return false;
        }

        coefficient = (numerator << (scale - twos)) * BigInteger.Pow(5, scale - fives);
        return true;
    }

    private static int LowWord(BigInteger value) => unchecked((int)(uint)(value & uint.MaxValue));

    // The quotient and remainder are magnitudes. Incrementing always moves away from zero.
    private static bool RoundUp(BigInteger quotient, BigInteger remainder, BigInteger denominator,
        bool negative, MidpointRounding rounding) => rounding switch
        {
            MidpointRounding.ToEven => remainder * 2 > denominator || (remainder * 2 == denominator && !quotient.IsEven),
            MidpointRounding.AwayFromZero => remainder * 2 >= denominator,
            MidpointRounding.ToZero => false,
            MidpointRounding.ToNegativeInfinity => negative,
            MidpointRounding.ToPositiveInfinity => !negative,
            _ => throw new ArgumentOutOfRangeException(nameof(rounding)),
        };

    private static Exception ConversionException(ConversionError error, string paramName) => error switch
    {
        ConversionError.WrongKind => new ArgumentException("The units express different quantity kinds.", paramName),
        ConversionError.UnsupportedConversion => new NotSupportedException("No conversion is defined for these units."),
        ConversionError.Inexact => new ArithmeticException("The result cannot be represented at the requested precision."),
        ConversionError.Overflow => new OverflowException("The result exceeds the decimal range."),
        _ => new ArgumentOutOfRangeException(nameof(error)),
    };
}
