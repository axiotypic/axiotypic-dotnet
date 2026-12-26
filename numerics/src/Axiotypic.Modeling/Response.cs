// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>The sampling distribution of the observations.</summary>
public enum Family
{
    /// <summary>Normally distributed observations.</summary>
    Gaussian,
    /// <summary>Success counts out of known positive trial counts, including Bernoulli data.</summary>
    Binomial,
    /// <summary>Event counts with a non-negative expectation per observation.</summary>
    Poisson,
}

/// <summary>The function mapping a response mean to its linear predictor.</summary>
public enum Link
{
    /// <summary>The mean equals the linear predictor.</summary>
    Identity,
    /// <summary>The log odds equal the linear predictor.</summary>
    Logit,
    /// <summary>The natural logarithm of the expected count.</summary>
    Log,
}

/// <summary>An owned set of observations, in design row order.</summary>
/// <remarks>
/// Every response is a <see cref="GaussianResponse"/>, a <see cref="BinomialResponse"/> or a
/// <see cref="PoissonResponse"/>. A C# <c>switch</c> over these types needs no other arm.
/// </remarks>
public closed partial class Response
{
    // F# ignores closed, so only the constructor keeps other assemblies from deriving there.
    private protected Response(Family family, int count, string name)
    {
        Family = family;
        Count = count;
        Name = name;
    }

    /// <summary>Gets the sampling family.</summary>
    public Family Family { get; }
    /// <summary>Gets the number of observations, including missing ones.</summary>
    public int Count { get; }
    /// <summary>Gets the input name used in diagnostics.</summary>
    public string Name { get; }

    /// <summary>Copies real observations, preserving missing values as NaN.</summary>
    public static GaussianResponse Gaussian(ReadOnlySpan<double> values) => Gaussian<double>(values);

    /// <summary>Converts observations to doubles after identifying missing values in the source type.</summary>
    public static GaussianResponse Gaussian<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        new("response", NumericInput.Copy("response", values));

    /// <summary>Snapshots a numeric series and its name.</summary>
    public static GaussianResponse Gaussian<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name ?? "response";
        return new GaussianResponse(name, NumericInput.Copy(name, series));
    }
}

/// <summary>Real-valued Gaussian observations for the identity link.</summary>
public sealed class GaussianResponse : Response
{
    private readonly double[] _values;

    internal GaussianResponse(string name, double[] values) : base(Family.Gaussian, values.Length, name)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, nameof(values));
        _values = values;
    }

    /// <summary>Gets the observations in their original order.</summary>
    public ReadOnlySpan<double> Values => _values;
}

/// <summary>Known contributions to the linear predictor, one per row, with coefficient one.</summary>
public sealed class Offset
{
    private readonly double[] _values;

    private Offset(string name, double[] values)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, nameof(values));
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
        FromExposure("exposure", NumericInput.Copy("exposure", exposure));

    /// <summary>Copies and logs a named exposure series.</summary>
    public static Offset LogExposure<T>(IReadOnlySeries<T> exposure) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(exposure);
        var name = exposure.Name ?? "exposure";
        return FromExposure(name, NumericInput.Copy(name, exposure));
    }

    internal Offset SelectRows(ReadOnlySpan<int> indices)
        => new(Name, NumericInput.SelectRows(Values, indices)) { IsLogExposure = IsLogExposure };

    private static Offset FromExposure(string name, double[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (!(values[i] > 0) || !double.IsFinite(values[i]))
            {
                throw new ArgumentException($"Expected positive finite exposure for '{name}' at row {i}.");
            }

            values[i] = Math.Log(values[i]);
        }

        return new Offset(name, values) { IsLogExposure = true };
    }

    /// <summary>Copies one fixed contribution per observation.</summary>
    public static Offset Fixed(ReadOnlySpan<double> values) => Fixed<double>(values);

    /// <summary>Converts fixed contributions to doubles without discarding missing rows.</summary>
    public static Offset Fixed<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        new("offset", NumericInput.Copy("offset", values));

    /// <summary>Snapshots a numeric series of fixed contributions.</summary>
    public static Offset Fixed<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name ?? "offset";
        return new Offset(name, NumericInput.Copy(name, series));
    }
}

/// <summary>Coordinates bound to a particular design schema.</summary>
public sealed class CoefficientVector
{
    private readonly double[] _values;

    internal CoefficientVector(DesignSchema schema, ReadOnlySpan<double> values)
    {
        Schema = schema;
        _values = NumericInput.FiniteVector(values, schema.ColumnCount, nameof(values));
    }

    /// <summary>Gets the schema that fixes the column order.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the number of coefficients.</summary>
    public int Length => _values.Length;
    /// <summary>Gets a coefficient in column order.</summary>
    public double this[int index] => _values[index];
    /// <summary>Borrows all coefficients in column order.</summary>
    public ReadOnlySpan<double> AsReadOnlySpan() => _values;
}
