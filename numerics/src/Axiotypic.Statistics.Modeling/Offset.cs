// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Known contributions to the linear predictor, one per row, with coefficient one.</summary>
/// <remarks>
/// An offset enters the model with a fixed multiplier of one. In Gaussian regression this shifts
/// the mean directly. In a Poisson model adding the logarithm of time multiplies the expected count
/// by time. The other terms can then describe the event rate per unit time.
/// </remarks>
public sealed class Offset
{
    private readonly double[] _values;

    private Offset(string name, Type itemType, double[] values, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        _values = values;
        Name = name;
        ItemType = itemType;
    }

    /// <summary>Gets the input name used in diagnostics.</summary>
    public string Name { get; }
    /// <summary>Gets the element type of the input, before its conversion to doubles.</summary>
    internal Type ItemType { get; }
    /// <summary>Gets the number of rows.</summary>
    public int Count => _values.Length;
    /// <summary>Gets the fixed contributions in observation order.</summary>
    public ReadOnlySpan<double> Values => _values;

    /// <summary>Whether the offset was constructed from positive exposure values.</summary>
    public bool IsLogExposure { get; private init; }

    /// <summary>Converts positive exposure durations to log offsets.</summary>
    /// <param name="exposure">Original positive exposure values, such as hours observed, before taking logarithms.</param>
    /// <exception cref="ArgumentException">An exposure is missing, nonpositive or infinite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty.</exception>
    /// <example>
    /// The same rate of three events per hour gives different expected counts for one and two hours.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var design = new DesignMatrixBuilder(2).Intercept().Build();
    /// var time = Offset.LogExposure([1d, 2]);
    /// var spec = new RegressionSpec(design, Response.Poisson([4, 5]), Link.Log, time);
    /// var beta = design.Schema.BindCoefficients([Math.Log(3)]);
    /// var expected = spec.PredictMean(beta); // Approximately [3, 6]
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let design = DesignMatrixBuilder(2).Intercept().Build()
    /// let time = Offset.LogExposure(ReadOnlySpan [| 1.; 2. |])
    /// let counts = Response.Poisson(ReadOnlySpan [| 4; 5 |])
    /// let spec = RegressionSpec(design, counts, Link.Log, time)
    /// let beta = design.Schema.BindCoefficients(ReadOnlySpan [| log 3. |])
    /// let expected = spec.PredictMean beta // Approximately [| 3.; 6. |]
    /// </code>
    /// </example>
    public static Offset LogExposure(ReadOnlySpan<double> exposure) => LogExposure<double>(exposure);

    /// <summary>Copies and logs positive finite exposures once.</summary>
    public static Offset LogExposure<T>(ReadOnlySpan<T> exposure) where T : struct, INumberBase<T> =>
        FromExposure("exposure", typeof(T), NumericInput.Copy("exposure", exposure), nameof(exposure));

    /// <summary>Copies and logs a named exposure series.</summary>
    public static Offset LogExposure<T>(IReadOnlySeries<T> exposure) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(exposure);
        var name = exposure.Name ?? "exposure";
        return FromExposure(name, typeof(T), NumericInput.Copy(name, exposure), nameof(exposure));
    }

    internal Offset SelectRows(ReadOnlySpan<int> indices)
        => new(Name, ItemType, NumericInput.SelectRows(Values, indices), nameof(indices)) { IsLogExposure = IsLogExposure };

    private static Offset FromExposure(string name, Type itemType, double[] values, string parameter)
    {
        TakeLogs(name, values, allowMissing: false, parameter);
        return new Offset(name, itemType, values, parameter) { IsLogExposure = true };
    }

    /// <summary>Replaces each exposure by its log, and refuses one that is not positive and finite.</summary>
    /// <param name="name">The name of the input, for an error.</param>
    /// <param name="values">The exposures, which this changes in place.</param>
    /// <param name="allowMissing">Whether NaN stays as it is. Otherwise it is an error.</param>
    /// <param name="parameter">The caller's parameter.</param>
    internal static void TakeLogs(string name, double[] values, bool allowMissing, string parameter)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (allowMissing && double.IsNaN(values[i]))
            {
                continue;
            }

            if (!(values[i] > 0) || !double.IsFinite(values[i]))
            {
                throw new ArgumentException(
                    $"Expected positive finite exposure for '{MessageText.Describe(name)}' at row {i}.", parameter);
            }

            values[i] = Math.Log(values[i]);
        }
    }

    /// <summary>Copies one fixed contribution per observation.</summary>
    public static Offset Fixed(ReadOnlySpan<double> values) => Fixed<double>(values);

    /// <summary>Converts fixed contributions to doubles without discarding missing rows.</summary>
    public static Offset Fixed<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        new("offset", typeof(T), NumericInput.Copy("offset", values), nameof(values));

    /// <summary>Snapshots a numeric series of fixed contributions.</summary>
    public static Offset Fixed<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name ?? "offset";
        return new Offset(name, typeof(T), NumericInput.Copy(name, series), nameof(series));
    }
}
