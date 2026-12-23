// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

internal static partial class NumericsNumberHelper
{
    /// <summary>
    /// Converts an input value of a statistic to its result type with overflow checking. A missing value
    /// becomes the result type's NaN or NA.
    /// </summary>
    /// <exception cref="OverflowException"><paramref name="value"/> is outside the range of
    /// <typeparamref name="TResult"/>, or is missing and <typeparamref name="TResult"/> has no NaN or NA. The
    /// message tells the two apart.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static TResult ConvertInputChecked<T, TResult>(T value)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        // A type can always hold its own values, so the test is skipped when the types match.
        return typeof(T) != typeof(TResult) && T.IsNaN(value)
            ? ConvertMissingChecked<T, TResult>(value)
            : TResult.CreateChecked(value);
    }

    /// <summary>Gets the NaN or NA of a type, for a result that has no value.</summary>
    /// <param name="cause">What has no value, to start the message of the exception.</param>
    /// <exception cref="OverflowException"><typeparamref name="T"/> has no NaN or NA.</exception>
    internal static T GetMissing<T>(string cause)
        where T : struct, INumberBase<T>
    {
        return MissingValue<T>.CanOccur
            ? T.CreateChecked(double.NaN)
            : throw new OverflowException(
                $"{cause} has no value, and {typeof(T).Name} cannot represent a missing one. Use a type that can, such as double or NaInt<T>.");
    }

    private static TResult ConvertMissingChecked<T, TResult>(T value)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        TResult result;

        try
        {
            result = TResult.CreateChecked(value);
        }
        catch (OverflowException exception)
        {
            ThrowMissingValueNotRepresentable<TResult>(exception);
            return default;
        }

        // Guards against a conversion that yields an ordinary number instead of throwing.
        if (!TResult.IsNaN(result))
        {
            ThrowMissingValueNotRepresentable<TResult>(null);
        }

        return result;
    }

    [DoesNotReturn]
    private static void ThrowMissingValueNotRepresentable<TResult>(Exception? innerException)
    {
        throw new OverflowException(
            $"The input contains a missing value (NaN or NA), which the result type {typeof(TResult).Name} cannot represent.",
            innerException);
    }
}
