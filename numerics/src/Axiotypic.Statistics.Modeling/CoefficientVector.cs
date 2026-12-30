// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A vector of coefficient values in the column order of one design schema.</summary>
/// <remarks>
/// Entry i multiplies column i of a design made by <see cref="Schema"/>. A vector from another
/// schema cannot be used even when the column counts agree. Use <see cref="DesignSchema.BindCoefficients"/>
/// to associate known values with the intended schema.
/// </remarks>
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
