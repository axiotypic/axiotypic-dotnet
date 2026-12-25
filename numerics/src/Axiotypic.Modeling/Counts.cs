// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

internal sealed record Counts(string Name, int[] Values, bool[] Missing)
{
    internal static Counts Read<T>(string role, IReadOnlySeries<T> series,
        [CallerArgumentExpression(nameof(series))] string? parameter = null) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series, parameter);
        if (series.IsCategorical)
        {
            throw new ArgumentException($"Supply numeric counts for '{series.Name ?? role}'.", parameter);
        }

        return Read(series.Name ?? role, series.AsReadOnlySpan(), parameter);
    }

    internal static Counts Read<T>(string name, ReadOnlySpan<T> input,
        [CallerArgumentExpression(nameof(input))] string? parameter = null) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfZero(input.Length, parameter);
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
                throw new ArgumentException($"Expected a non-negative Int32 count for '{name}' at row {i}.", parameter);
            }

            values[i] = int.CreateChecked(input[i]);
        }

        return new Counts(name, values, missing);
    }
}
