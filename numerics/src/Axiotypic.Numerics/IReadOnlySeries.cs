// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A serializable, contiguous, fixed-length sequence of read-only values.
/// Optionally named, labelled or categorised for use with
/// a <see cref="IReadOnlyDataFrame"/>.
/// </summary>
public interface IReadOnlySeries
{
    /// <summary>
    /// Gets the optional name of the series. Frames assign positional names
    /// (<c>"0"</c>, <c>"1"</c>, …) to columns that are otherwise unnamed.
    /// </summary>
    string? Name { get; }

    /// <summary>
    /// Gets the number of elements in the series.
    /// </summary>
    int Length { get; }

    /// <summary>
    /// Gets <see langword="true"/> when this series has a non-empty
    /// <see cref="CategorySet{T}"/> attached.
    /// </summary>
    bool IsCategorical { get; }

    /// <summary>
    /// Gets <see langword="true"/> when this series is categorical and its categories have an order,
    /// so that its values can be ranked but not added or averaged.
    /// </summary>
    bool IsOrdinal => IsCategorical && Categories.IsOrdered;

    /// <summary>
    /// Gets <see langword="true"/> when the element type is one of the
    /// numeric <see cref="SeriesDataType"/> variants.
    /// </summary>
    bool IsNumeric { get; }

    /// <summary>
    /// Gets the <see cref="SeriesDataType"/> tag for the series' element type.
    /// </summary>
    SeriesDataType DataType { get; }

    /// <summary>
    /// Gets <see langword="true"/> when the series contains no elements.
    /// </summary>
    bool IsEmpty { get; }

    /// <summary>
    /// Gets <see langword="true"/> when the element type can represent a missing (NA) value.
    /// </summary>
    bool IsNullable { get; }

    /// <summary>
    /// Gets the type of the elements in the series.
    /// </summary>
    Type ItemType { get; }

    /// <summary>
    /// Returns the element at <paramref name="index"/> boxed into a
    /// type-erased <see cref="SeriesValue"/>.
    /// </summary>
    /// <param name="index">Zero-based element index.</param>
    SeriesValue GetValue(int index);

    /// <summary>
    /// Gets the optional set of allowed values for this series. When
    /// <see cref="IsCategorical"/> is <see langword="true"/>, every element of
    /// the series is guaranteed (at construction and assignment) to be a member
    /// of this set.
    /// </summary>
    IReadOnlyCategorySet Categories { get; }

    /// <summary>
    /// Provides labels for data values in the series. There is no guarantee that every data value is
    /// labelled, nor that every label is associated with a data value.
    /// </summary>
    IReadOnlyValueLabelCollection ValueLabels { get; }

    /// <summary>
    /// Gets <see langword="true"/> when at least one value-label is attached
    /// to the series.
    /// </summary>
    bool HasValueLabels { get; }
}
