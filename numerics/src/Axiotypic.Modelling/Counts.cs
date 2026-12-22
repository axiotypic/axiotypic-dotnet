// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modelling;

internal sealed record Counts(string Name, int[] Values, bool[] Missing)
{
    internal static Counts Read<T>(string role, IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.IsCategorical)
        {
            throw new ArgumentException($"Supply numeric counts for '{series.Name ?? role}'.", nameof(series));
        }

        return Read(series.Name ?? role, series.AsReadOnlySpan());
    }

    internal static Counts Read<T>(string name, ReadOnlySpan<T> input) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var values = new int[input.Length];
        var missing = new bool[input.Length];
        for (var i = 0; i < input.Length; i++)
        {
            if (CategorySet.IsMissing(input[i]))
            {
                missing[i] = true;
                continue;
            }

            if (!T.IsInteger(input[i]) || (T.IsNegative(input[i]) && !T.IsZero(input[i])) || double.CreateChecked(input[i]) > int.MaxValue)
            {
                throw new ArgumentException($"Expected a non-negative Int32 count for '{name}' at row {i}.", nameof(input));
            }

            values[i] = int.CreateChecked(input[i]);
        }

        return new Counts(name, values, missing);
    }
}
