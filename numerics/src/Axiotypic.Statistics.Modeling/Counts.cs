// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

internal sealed record Counts(string Name, Type ItemType, int[] Values, bool[] Missing)
{
    internal static Counts Read<T>(string role, IReadOnlySeries<T> series,
        [CallerArgumentExpression(nameof(series))] string? parameter = null) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series, parameter);
        if (series.IsCategorical)
        {
            throw new ArgumentException($"Supply numeric counts for '{MessageText.Describe(series.Name ?? role)}'.",
                parameter);
        }

        return Read(series.Name ?? role, FrameSeries<T>.Values(series, parameter ?? nameof(series)), parameter);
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

            if (!TryConvert(input[i], out values[i]))
            {
                throw new ArgumentException(
                    $"Expected a non-negative Int32 count for '{MessageText.Describe(name)}' at row {i}.", parameter);
            }
        }

        return new Counts(name, typeof(T), values, missing);
    }

    /// <summary>Converts a value that is not missing. It fails for a number that is negative, has a fraction or is too large.</summary>
    internal static bool TryConvert<T>(T value, out int count) where T : struct, INumberBase<T>
    {
        var valid = T.IsInteger(value) && (!T.IsNegative(value) || T.IsZero(value)) && double.CreateChecked(value) <= int.MaxValue;
        count = valid ? int.CreateChecked(value) : 0;
        return valid;
    }
}
