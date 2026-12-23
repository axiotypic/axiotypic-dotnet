// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>CopySign</c>: returns <paramref name="x"/> with the sign of <paramref name="sign"/>.</summary>
    public static Series<T> CopySign<T>(this IReadOnlySeries<T> x, T sign)
        where T : struct, INumber<T>
    {
        var result = Map(x, sign, TensorPrimitives.CopySign);
        ThrowIfSignNotCopied(result.AsReadOnlySpan(), new ReadOnlySpan<T>(in sign));
        return result;
    }

    /// <summary>Element-wise <c>CopySign</c>: returns <paramref name="x"/> with the sign of <paramref name="sign"/>.</summary>
    public static Series<T> CopySign<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> sign)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(sign);
        NumericsArgumentException.ThrowIfNot(x.Length == sign.Length);
        var result = new T[x.Length];
        TensorPrimitives.CopySign(x.AsReadOnlySpan(), sign.AsReadOnlySpan(), result);
        ThrowIfSignNotCopied<T>(result, sign.AsReadOnlySpan());
        return new Series<T>(result, x.Name);
    }

    // The smallest signed integer has no positive counterpart. TensorPrimitives throws for it only where it does not
    // use vectors, and otherwise returns it unchanged. A sign is one value for the whole series or one for each element.
    private static void ThrowIfSignNotCopied<T>(ReadOnlySpan<T> result, ReadOnlySpan<T> sign)
        where T : struct, INumber<T>
    {
        if (typeof(T) != typeof(sbyte) && typeof(T) != typeof(short) && typeof(T) != typeof(int) && typeof(T) != typeof(long))
        {
            return;
        }

        var failed = false;
        for (var i = 0; i < result.Length; i++)
        {
            failed |= T.IsNegative(result[i]) & !T.IsNegative(sign[sign.Length == 1 ? 0 : i]);
        }

        if (failed)
        {
            throw new OverflowException("The smallest signed integer has no positive counterpart.");
        }
    }

    /// <summary>Element-wise sign (-1, 0, or 1).</summary>
    /// <exception cref="ArithmeticException">A value is NaN or NA.</exception>
    public static Series<int> Sign<T>(this IReadOnlySeries<T> x)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new int[x.Length];
        TensorPrimitives.Sign(x.AsReadOnlySpan(), result);
        return new Series<int>(result, x.Name);
    }
}
