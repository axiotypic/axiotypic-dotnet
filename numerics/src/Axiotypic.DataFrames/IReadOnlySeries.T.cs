// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// A serializable, contiguous, fixed-length sequence of read-only values of data type <typeparamref name="T"/>.
/// Optionally named, labeled or categorized for use with
/// a <see cref="IReadOnlyDataFrame"/>.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
public interface IReadOnlySeries<T>
    : IReadOnlySeries,
      IReadOnlyList<T>,
      IEquatable<IReadOnlySeries<T>?>
    where T : IEquatable<T>
{
    /// <summary>
    /// Gets a span over the elements of the series.
    /// </summary>
    ReadOnlySpan<T> AsReadOnlySpan();

    /// <summary>
    /// Returns a slice of this series sharing the underlying storage and
    /// metadata. See <see cref="ReadOnlySeries{T}.SliceWithCopiedMetadata"/> for
    /// the variant that copies metadata.
    /// </summary>
    /// <param name="start">Zero-based start index of the slice.</param>
    /// <param name="length">Number of elements in the slice.</param>
    IReadOnlySeries<T> Slice(int start, int length);

    /// <summary>
    /// Provides labels for data values in the series. There is no guarantee that every data value is
    /// labeled, nor that every label is associated with a data value.
    /// </summary>
    new IReadOnlyValueLabelCollection<T> ValueLabels { get; }
}
