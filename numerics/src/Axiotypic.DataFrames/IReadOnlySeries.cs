// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// A serializable, contiguous, fixed-length sequence of read-only values.
/// Optionally named, labeled or categorized for use with
/// a <see cref="IReadOnlyDataFrame"/>.
/// </summary>
public interface IReadOnlySeries
{
    /// <summary>
    /// Gets the optional name of the series. Mutable frames assign positional names
    /// (<c>"0"</c>, <c>"1"</c>, …) to columns that are otherwise unnamed.
    /// </summary>
    string? Name { get; }

    /// <summary>
    /// Gets the number of elements in the series.
    /// </summary>
    int Length { get; }

    /// <summary>
    /// Gets whether this series has a nonempty set of categories.
    /// </summary>
    bool IsCategorical { get; }

    /// <summary>
    /// Gets whether this series has a nonempty set of ordered categories. The order gives ranks
    /// but says nothing about the distance between two categories.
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
    /// Gets whether the element type has an NA marker. Plain floating-point types return
    /// <see langword="false"/> even though a NaN can mark a missing observation.
    /// Use <see cref="ReadOnlySeriesExtensions.CanStoreMissing"/> to check whether a join can leave a gap.
    /// </summary>
    bool IsNullable { get; }

    /// <summary>
    /// Gets the type of the elements in the series.
    /// </summary>
    Type ItemType { get; }

    /// <summary>
    /// Gets the element at <paramref name="index"/> as a <see cref="SeriesValue"/>. A <see cref="decimal"/> or 128-bit
    /// integer is boxed.
    /// </summary>
    /// <param name="index">Zero-based element index.</param>
    SeriesValue GetValue(int index);

    /// <summary>
    /// Gets the set of allowed values. A categorical series checks at construction and
    /// indexer assignment that each element is a category or is missing.
    /// </summary>
    IReadOnlyCategorySet Categories { get; }

    /// <summary>
    /// Provides labels for data values in the series. There is no guarantee that every data value is
    /// labeled, nor that every label is associated with a data value.
    /// </summary>
    IReadOnlyValueLabelCollection ValueLabels { get; }

    /// <summary>
    /// Gets <see langword="true"/> when at least one value-label is attached
    /// to the series.
    /// </summary>
    bool HasValueLabels { get; }
}
