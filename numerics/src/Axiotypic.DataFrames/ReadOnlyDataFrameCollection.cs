// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

/// <summary>
/// A read-only list of <see cref="ReadOnlyDataFrame"/> instances.
/// </summary>
[JsonConverter(typeof(ReadOnlyDataFrameCollectionJsonConverter))]
[CollectionBuilder(typeof(ReadOnlyDataFrameCollection), nameof(Create))]
public class ReadOnlyDataFrameCollection : IReadOnlyList<ReadOnlyDataFrame>
{
    /// <summary>The shared empty collection.</summary>
    public static readonly ReadOnlyDataFrameCollection Empty = new();

    private readonly ReadOnlyListCollection<ReadOnlyDataFrame> _dataFrames;

    private ReadOnlyDataFrameCollection() : this([])
    {
    }

    /// <summary>Creates a read-only collection wrapping <paramref name="dataFrames"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="dataFrames"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    public ReadOnlyDataFrameCollection(ReadOnlyListCollection<ReadOnlyDataFrame> dataFrames, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(dataFrames);
        foreach (var frame in dataFrames.AsSpan())
        {
            ArgumentNullException.ThrowIfNull(frame, nameof(dataFrames));
        }

        _dataFrames = dataFrames;
        Name = name;
    }

    /// <summary>Gets the data frame at <paramref name="index"/>.</summary>
    public ReadOnlyDataFrame this[int index] => _dataFrames[index];

    /// <summary>Gets the optional name.</summary>
    public string? Name { get; }

    /// <summary>Gets the number of data frames.</summary>
    public int Count => _dataFrames.Count;

    /// <summary>Returns an enumerator over the data frames.</summary>
    public IEnumerator<ReadOnlyDataFrame> GetEnumerator()
    {
        return _dataFrames.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_dataFrames).GetEnumerator();
    }

    /// <summary>
    /// Collection-initializer-friendly factory; copies <paramref name="dataFrames"/>
    /// into a fresh internal collection.
    /// </summary>
    public static ReadOnlyDataFrameCollection Create(ReadOnlySpan<ReadOnlyDataFrame> dataFrames)
    {
        return new ReadOnlyDataFrameCollection(ReadOnlyListCollection.Create(dataFrames));
    }
}
