// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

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
