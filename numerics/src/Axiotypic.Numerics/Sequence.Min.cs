// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>Returns the minimum value in <paramref name="values"/> using the type's natural ordering.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="values"/> is empty.</exception>
    public static T Min<T>(IEnumerable<T> values)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.TryGetSpan(out var span))
        {
            if (span.IsEmpty)
            {
                ThrowHelper.ThrowInvalidOperationException();
            }

            return TensorPrimitives.Min(span);
        }

        T result;

        using (var e = values.GetEnumerator())
        {
            if (!e.MoveNext())
            {
                ThrowHelper.ThrowInvalidOperationException();
            }

            result = e.Current;

            if (T.IsNaN(result))
            {
                return result;
            }

            while (e.MoveNext())
            {
                var x = e.Current;

                if (T.IsNaN(x))
                {
                    return x;
                }

                if (x < result)
                {
                    result = x;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Returns the minimum value in <paramref name="values"/>, propagating NaN
    /// to the result when any element is NaN. Returns <see cref="IFloatingPointIeee754{TSelf}.NaN"/>
    /// when the sequence is empty.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public static T MinFloatingPoint<T>(this IEnumerable<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.TryGetSpan(out var span))
        {
            return span.IsEmpty ? T.NaN : TensorPrimitives.Min(span);
        }

        T result;

        using (var e = values.GetEnumerator())
        {
            if (!e.MoveNext())
            {
                return T.NaN;
            }

            result = e.Current;

            if (T.IsNaN(result))
            {
                return T.NaN;
            }

            while (e.MoveNext())
            {
                var x = e.Current;

                if (T.IsNaN(x))
                {
                    return T.NaN;
                }

                result = T.Min(result, x);
            }
        }

        return result;
    }
}
