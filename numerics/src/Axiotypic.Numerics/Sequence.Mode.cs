// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>Returns the most frequent value; ties use the first value to reach the peak frequency.</summary>
    public static T Mode<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return Mode<T, T>(sequence);
    }

    /// <summary>Returns the mode, converted to <typeparamref name="TResult"/> with overflow checking.</summary>
    public static TResult Mode<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var counts = new Dictionary<T, long>();
        var mode = default(T);
        var peak = 0L;
        foreach (var value in sequence)
        {
            _ = counts.TryGetValue(value, out var count);
            count = checked(count + 1);
            counts[value] = count;
            if (count > peak)
            {
                mode = value;
                peak = count;
            }
        }
        if (peak == 0)
        {
            EmptySequenceException.Throw();
        }
        return TResult.CreateChecked(mode);
    }
}
