// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Known contributions to the linear predictor, one per row, with coefficient one.</summary>
public sealed class Offset
{
    private readonly double[] _values;

    private Offset(string name, double[] values, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        _values = values;
        Name = name;
    }

    /// <summary>Gets the input name used in diagnostics.</summary>
    public string Name { get; }
    /// <summary>Gets the number of rows.</summary>
    public int Count => _values.Length;
    /// <summary>Gets the fixed contributions in observation order.</summary>
    public ReadOnlySpan<double> Values => _values;

    /// <summary>Whether the offset was constructed from positive exposure values.</summary>
    public bool IsLogExposure { get; private init; }

    /// <summary>Converts positive exposure durations to log offsets.</summary>
    public static Offset LogExposure(ReadOnlySpan<double> exposure) => LogExposure<double>(exposure);

    /// <summary>Copies and logs positive finite exposures once.</summary>
    public static Offset LogExposure<T>(ReadOnlySpan<T> exposure) where T : struct, INumberBase<T> =>
        FromExposure("exposure", NumericInput.Copy("exposure", exposure), nameof(exposure));

    /// <summary>Copies and logs a named exposure series.</summary>
    public static Offset LogExposure<T>(IReadOnlySeries<T> exposure) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(exposure);
        var name = exposure.Name ?? "exposure";
        return FromExposure(name, NumericInput.Copy(name, exposure), nameof(exposure));
    }

    internal Offset SelectRows(ReadOnlySpan<int> indices)
        => new(Name, NumericInput.SelectRows(Values, indices), nameof(indices)) { IsLogExposure = IsLogExposure };

    private static Offset FromExposure(string name, double[] values, string parameter)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (!(values[i] > 0) || !double.IsFinite(values[i]))
            {
                throw new ArgumentException(
                    $"Expected positive finite exposure for '{MessageText.Describe(name)}' at row {i}.", parameter);
            }

            values[i] = Math.Log(values[i]);
        }

        return new Offset(name, values, parameter) { IsLogExposure = true };
    }

    /// <summary>Copies one fixed contribution per observation.</summary>
    public static Offset Fixed(ReadOnlySpan<double> values) => Fixed<double>(values);

    /// <summary>Converts fixed contributions to doubles without discarding missing rows.</summary>
    public static Offset Fixed<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        new("offset", NumericInput.Copy("offset", values), nameof(values));

    /// <summary>Snapshots a numeric series of fixed contributions.</summary>
    public static Offset Fixed<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name ?? "offset";
        return new Offset(name, NumericInput.Copy(name, series), nameof(series));
    }
}
