// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Converts a <typeparamref name="T"/> to another number type, for a number type that wraps <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// This is an interface because the conversion members of <see cref="INumberBase{TSelf}"/> are protected: only a type
/// in its hierarchy can call them. For each pair of types, either side may implement the conversion, so both are asked,
/// as <see cref="INumberBase{TSelf}.CreateChecked{TOther}(TOther)"/> does.
/// </remarks>
internal interface INumberConversion<T> : INumberBase<T>
    where T : INumberBase<T>
{
    static bool ToChecked<TOther>(T value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(T))
        {
            result = (TOther)(object)value;
            return true;
        }

        return T.TryConvertToChecked(value, out result) || TOther.TryConvertFromChecked(value, out result);
    }

    static bool ToSaturating<TOther>(T value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(T))
        {
            result = (TOther)(object)value;
            return true;
        }

        return T.TryConvertToSaturating(value, out result) || TOther.TryConvertFromSaturating(value, out result);
    }

    static bool ToTruncating<TOther>(T value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(T))
        {
            result = (TOther)(object)value;
            return true;
        }

        return T.TryConvertToTruncating(value, out result) || TOther.TryConvertFromTruncating(value, out result);
    }
}
