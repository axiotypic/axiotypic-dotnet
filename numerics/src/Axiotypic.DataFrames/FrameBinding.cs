// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>The series selected by one successful bind. Bind again to see a replacement column.</summary>
/// <remarks>The binding keeps the original series and shares their values. It does not copy or freeze data.</remarks>
public sealed class FrameBinding
{
    private readonly FrameSchema _schema;
    private readonly IReadOnlySeries[] _columns;

    internal FrameBinding(FrameSchema schema, IReadOnlySeries[] columns, int rowCount)
    {
        _schema = schema;
        _columns = columns;
        RowCount = rowCount;
    }

    /// <summary>Gets the number of rows when the columns were bound.</summary>
    public int RowCount { get; }

    /// <summary>Gets a bound series by its required name and type. An equivalent reference works too.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is null.</exception>
    /// <exception cref="ArgumentException">The name or type was not bound.</exception>
    public IReadOnlySeries<T> Column<T>(ColumnRef<T> reference) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!_schema.TryGetPosition(reference.Name, out var position))
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(reference.Name)}' was not bound.", nameof(reference));
        }

        return _schema.Fields[position].ItemType == typeof(T) && _columns[position] is IReadOnlySeries<T> series
            ? series
            : throw new ArgumentException(
                $"Column '{MessageText.Describe(reference.Name)}' holds {_columns[position].ItemType}. Expected {typeof(T)}.",
                nameof(reference));
    }
}
