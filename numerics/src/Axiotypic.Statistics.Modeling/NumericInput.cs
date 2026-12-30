// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

internal static class NumericInput
{
    internal static double[] Copy<T>(string name, IReadOnlySeries<T> series,
        [CallerArgumentExpression(nameof(series))] string? parameter = null) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series, parameter);
        if (series.IsCategorical)
        {
            throw new ArgumentException(
                $"Supply explicit numeric scores for categorical input '{MessageText.Describe(name)}'.", parameter);
        }

        return Copy(name, FrameSeries<T>.Values(series, parameter ?? nameof(series)), parameter);
    }

    internal static double[] Copy<T>(string name, ReadOnlySpan<T> values,
        [CallerArgumentExpression(nameof(values))] string? parameter = null) where T : struct, INumberBase<T>
    {
        var result = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (CategorySet.IsMissing(values[i]))
            {
                result[i] = double.NaN;
                continue;
            }

            result[i] = double.CreateChecked(values[i]);
            if (!double.IsFinite(result[i]))
            {
                throw new ArgumentException($"Non-finite '{MessageText.Describe(name)}' at row {i}.", parameter);
            }
        }

        return result;
    }

    internal static T[] SelectRows<T>(ReadOnlySpan<T> values, ReadOnlySpan<int> indices)
    {
        var result = new T[indices.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            result[i] = values[indices[i]];
        }

        return result;
    }

    internal static double[] FiniteVector(ReadOnlySpan<double> values, int length, string name)
    {
        if (values.Length != length)
        {
            throw new ArgumentException($"Expected {length} entries.", name);
        }

        var snapshot = values.ToArray();
        if (Array.Exists(snapshot, x => !double.IsFinite(x)))
        {
            throw new ArgumentException("Every entry must be finite.", name);
        }

        return snapshot;
    }

    internal static double Dot(ReadOnlySpan<double> row, ReadOnlySpan<double> coefficients)
    {
        var sum = 0.0;
        for (var i = 0; i < row.Length; i++)
        {
            sum += row[i] * coefficients[i];
        }

        return sum;
    }
}
