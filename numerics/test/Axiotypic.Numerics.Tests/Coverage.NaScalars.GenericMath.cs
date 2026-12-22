// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Generic-maths helpers that reach the static and explicitly implemented interface members of the
/// NA scalar types, as generic library code does.
/// </summary>
internal static class NaScalarsMath
{
    public static T Zero<T>() where T : INumberBase<T> => T.Zero;

    public static T One<T>() where T : INumberBase<T> => T.One;

    public static int Radix<T>() where T : INumberBase<T> => T.Radix;

    public static T AdditiveIdentity<T>() where T : IAdditiveIdentity<T, T> => T.AdditiveIdentity;

    public static T MultiplicativeIdentity<T>() where T : IMultiplicativeIdentity<T, T> => T.MultiplicativeIdentity;

    public static T MinValue<T>() where T : IMinMaxValue<T> => T.MinValue;

    public static T MaxValue<T>() where T : IMinMaxValue<T> => T.MaxValue;

    public static T Abs<T>(T value) where T : INumberBase<T> => T.Abs(value);

    public static bool IsCanonical<T>(T value) where T : INumberBase<T> => T.IsCanonical(value);

    public static bool IsComplexNumber<T>(T value) where T : INumberBase<T> => T.IsComplexNumber(value);

    public static bool IsEvenInteger<T>(T value) where T : INumberBase<T> => T.IsEvenInteger(value);

    public static bool IsFinite<T>(T value) where T : INumberBase<T> => T.IsFinite(value);

    public static bool IsImaginaryNumber<T>(T value) where T : INumberBase<T> => T.IsImaginaryNumber(value);

    public static bool IsInfinity<T>(T value) where T : INumberBase<T> => T.IsInfinity(value);

    public static bool IsInteger<T>(T value) where T : INumberBase<T> => T.IsInteger(value);

    public static bool IsNaN<T>(T value) where T : INumberBase<T> => T.IsNaN(value);

    public static bool IsNegative<T>(T value) where T : INumberBase<T> => T.IsNegative(value);

    public static bool IsNegativeInfinity<T>(T value) where T : INumberBase<T> => T.IsNegativeInfinity(value);

    public static bool IsNormal<T>(T value) where T : INumberBase<T> => T.IsNormal(value);

    public static bool IsOddInteger<T>(T value) where T : INumberBase<T> => T.IsOddInteger(value);

    public static bool IsPositive<T>(T value) where T : INumberBase<T> => T.IsPositive(value);

    public static bool IsPositiveInfinity<T>(T value) where T : INumberBase<T> => T.IsPositiveInfinity(value);

    public static bool IsRealNumber<T>(T value) where T : INumberBase<T> => T.IsRealNumber(value);

    public static bool IsSubnormal<T>(T value) where T : INumberBase<T> => T.IsSubnormal(value);

    public static bool IsZero<T>(T value) where T : INumberBase<T> => T.IsZero(value);

    public static T MaxMagnitude<T>(T x, T y) where T : INumberBase<T> => T.MaxMagnitude(x, y);

    public static T MaxMagnitudeNumber<T>(T x, T y) where T : INumberBase<T> => T.MaxMagnitudeNumber(x, y);

    public static T MinMagnitude<T>(T x, T y) where T : INumberBase<T> => T.MinMagnitude(x, y);

    public static T MinMagnitudeNumber<T>(T x, T y) where T : INumberBase<T> => T.MinMagnitudeNumber(x, y);

    public static T CopySign<T>(T value, T sign) where T : INumber<T> => T.CopySign(value, sign);

    public static TTo CreateChecked<TTo, TFrom>(TFrom value)
        where TTo : INumberBase<TTo>
        where TFrom : INumberBase<TFrom> => TTo.CreateChecked(value);

    public static TTo CreateSaturating<TTo, TFrom>(TFrom value)
        where TTo : INumberBase<TTo>
        where TFrom : INumberBase<TFrom> => TTo.CreateSaturating(value);

    public static TTo CreateTruncating<TTo, TFrom>(TFrom value)
        where TTo : INumberBase<TTo>
        where TFrom : INumberBase<TFrom> => TTo.CreateTruncating(value);

    public static T Add<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;

    public static T Subtract<T>(T left, T right) where T : ISubtractionOperators<T, T, T> => left - right;

    public static T Multiply<T>(T left, T right) where T : IMultiplyOperators<T, T, T> => left * right;

    public static T Divide<T>(T left, T right) where T : IDivisionOperators<T, T, T> => left / right;

    public static T Modulus<T>(T left, T right) where T : IModulusOperators<T, T, T> => left % right;

    public static T Negate<T>(T value) where T : IUnaryNegationOperators<T, T> => -value;

    public static T Plus<T>(T value) where T : IUnaryPlusOperators<T, T> => +value;

    public static T Increment<T>(T value) where T : IIncrementOperators<T> => ++value;

    public static T Decrement<T>(T value) where T : IDecrementOperators<T> => --value;

    public static bool AreEqual<T>(T left, T right) where T : IEqualityOperators<T, T, bool> => left == right;

    public static bool AreNotEqual<T>(T left, T right) where T : IEqualityOperators<T, T, bool> => left != right;

    public static T BitwiseAnd<T>(T left, T right) where T : IBitwiseOperators<T, T, T> => left & right;

    public static T BitwiseOr<T>(T left, T right) where T : IBitwiseOperators<T, T, T> => left | right;

    public static T BitwiseXor<T>(T left, T right) where T : IBitwiseOperators<T, T, T> => left ^ right;

    public static T OnesComplement<T>(T value) where T : IBitwiseOperators<T, T, T> => ~value;

    public static T ShiftLeft<T>(T value, int shiftAmount) where T : IShiftOperators<T, int, T> =>
        value << shiftAmount;

    public static T ShiftRight<T>(T value, int shiftAmount) where T : IShiftOperators<T, int, T> =>
        value >> shiftAmount;

    public static T ShiftRightUnsigned<T>(T value, int shiftAmount) where T : IShiftOperators<T, int, T> =>
        value >>> shiftAmount;

    public static int GetByteCount<T>(T value) where T : IBinaryInteger<T> => value.GetByteCount();

    public static int GetShortestBitLength<T>(T value) where T : IBinaryInteger<T> => value.GetShortestBitLength();

    public static T PopCount<T>(T value) where T : IBinaryInteger<T> => T.PopCount(value);

    public static T TrailingZeroCount<T>(T value) where T : IBinaryInteger<T> => T.TrailingZeroCount(value);

    public static bool IsPow2<T>(T value) where T : IBinaryNumber<T> => T.IsPow2(value);

    public static T Log2<T>(T value) where T : IBinaryNumber<T> => T.Log2(value);

    public static bool TryReadBigEndian<T>(ReadOnlySpan<byte> source, bool isUnsigned, out T value)
        where T : IBinaryInteger<T> => T.TryReadBigEndian(source, isUnsigned, out value);

    public static bool TryReadLittleEndian<T>(ReadOnlySpan<byte> source, bool isUnsigned, out T value)
        where T : IBinaryInteger<T> => T.TryReadLittleEndian(source, isUnsigned, out value);

    public static bool TryWriteBigEndian<T>(T value, Span<byte> destination, out int bytesWritten)
        where T : IBinaryInteger<T> => value.TryWriteBigEndian(destination, out bytesWritten);

    public static bool TryWriteLittleEndian<T>(T value, Span<byte> destination, out int bytesWritten)
        where T : IBinaryInteger<T> => value.TryWriteLittleEndian(destination, out bytesWritten);

    public static TSelf Na<TSelf, T>()
        where T : notnull, IEquatable<T>
        where TSelf : struct, INaValue<TSelf, T> => TSelf.Na;

    public static T ValueOf<TSelf, T>(TSelf value)
        where T : notnull, IEquatable<T>
        where TSelf : struct, INaValue<TSelf, T> => value.Value;

    public static TSelf FromValue<TSelf, T>(T value)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T> => TSelf.FromValue(value);
}

/// <summary>
/// Reaches the protected <c>TryConvert*</c> members of <see cref="INumberBase{TSelf}"/>, which only a
/// type in the interface's hierarchy may call. The same-type branches of those members are otherwise
/// short-circuited by <c>CreateChecked</c> and its siblings.
/// </summary>
internal interface INaScalarsConvertProbe<TProbe> : INumberBase<TProbe>
    where TProbe : INumberBase<TProbe>
{
    static bool FromChecked<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertFromChecked(value, out result);
    }

    static bool FromSaturating<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertFromSaturating(value, out result);
    }

    static bool FromTruncating<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertFromTruncating(value, out result);
    }

    static bool ToChecked<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertToChecked(value, out result);
    }

    static bool ToSaturating<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertToSaturating(value, out result);
    }

    static bool ToTruncating<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther>
    {
        return TSelf.TryConvertToTruncating(value, out result);
    }
}

/// <summary>
/// Calls the protected <c>TryConvert*</c> members of a generic-maths type through
/// <see cref="INaScalarsConvertProbe{TProbe}"/>.
/// </summary>
internal static class NaScalarsConvert
{
    public static bool FromChecked<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.FromChecked(value, out result);

    public static bool FromSaturating<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.FromSaturating(value, out result);

    public static bool FromTruncating<TSelf, TOther>(TOther value, [MaybeNullWhen(false)] out TSelf result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.FromTruncating(value, out result);

    public static bool ToChecked<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.ToChecked(value, out result);

    public static bool ToSaturating<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.ToSaturating(value, out result);

    public static bool ToTruncating<TSelf, TOther>(TSelf value, [MaybeNullWhen(false)] out TOther result)
        where TSelf : INumberBase<TSelf>
        where TOther : INumberBase<TOther> =>
        INaScalarsConvertProbe<int>.ToTruncating(value, out result);
}
