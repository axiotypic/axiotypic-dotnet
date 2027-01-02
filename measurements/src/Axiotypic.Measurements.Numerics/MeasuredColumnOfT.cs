// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Measurements.Numerics;

/// <summary>A complete exact series with its typed definition.</summary>
public sealed class MeasuredColumn<T> : ColumnProjection<T> where T : notnull, IEquatable<T>
{
    internal MeasuredColumn(VariableDefinition<T> definition, ReadOnlySeries<T> series)
        : base(definition, series, new ProjectionRows(series.Length, [], null, MissingRowHandling.Reject, 0), ProjectionPrecision.Exact) =>
        Definition = definition;

    /// <summary>The definition used to validate every value.</summary>
    public VariableDefinition<T> Definition { get; }

    /// <summary>The validated snapshot, with any declared categories and representable value labels.</summary>
    public IReadOnlySeries<T> Series => Values;
}
