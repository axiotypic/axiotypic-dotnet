// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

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
/// Creates an NA number through its interface, and calls the protected <c>TryConvert*</c> members of a generic-math
/// type through <see cref="INaScalarsConvertProbe{TProbe}"/>.
/// </summary>
internal static class NaScalarsConvert
{
    public static TSelf FromValue<TSelf, T>(T value)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T> => TSelf.FromValue(value);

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
