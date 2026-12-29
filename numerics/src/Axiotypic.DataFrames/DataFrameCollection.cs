// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A list of data frames (<see cref="DataFrame"/>).
/// </summary>
[JsonConverter(typeof(DataFrameCollectionJsonConverter))]
public class DataFrameCollection : IList<DataFrame>
{
    private readonly ListCollection<DataFrame> _dataFrames;

    /// <summary>Creates an empty collection with the optional <paramref name="name"/>.</summary>
    public DataFrameCollection(string? name = null) : this([], name)
    {
    }

    /// <summary>Creates a collection that keeps <paramref name="dataFrames"/>, not a copy, with the optional <paramref name="name"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="dataFrames"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    public DataFrameCollection(ListCollection<DataFrame> dataFrames, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(dataFrames);

        for (var i = 0; i < dataFrames.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(dataFrames[i], nameof(dataFrames));
        }

        _dataFrames = dataFrames;
        Name = name;
    }

    /// <summary>Gets or sets the data frame at <paramref name="index"/>.</summary>
    public DataFrame this[int index]
    {
        get => _dataFrames[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _dataFrames[index] = value;
        }
    }

    /// <summary>Gets the optional name.</summary>
    public string? Name { get; }

    /// <summary>Gets the number of data frames.</summary>
    public int Count => _dataFrames.Count;

    /// <inheritdoc />
    public bool IsReadOnly => _dataFrames.IsReadOnly;

    /// <summary>Returns a read-only snapshot of this collection; data frames are individually converted.</summary>
    /// <exception cref="NumericsArgumentException">A categorical column holds an element that is not in its category
    /// set.</exception>
    public ReadOnlyDataFrameCollection AsReadOnly()
    {
        return new ReadOnlyDataFrameCollection([.. _dataFrames.Select(df => df.AsReadOnly())], Name);
    }

    /// <summary>Adds <paramref name="item"/> to the end.</summary>
    public void Add(DataFrame item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _dataFrames.Add(item);
    }

    /// <summary>Removes all data frames.</summary>
    public void Clear()
    {
        _dataFrames.Clear();
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="item"/> is in the collection (reference equality).</summary>
    public bool Contains(DataFrame item)
    {
        return _dataFrames.Contains(item);
    }

    /// <summary>Copies the data frames into <paramref name="array"/> starting at <paramref name="arrayIndex"/>.</summary>
    public void CopyTo(DataFrame[] array, int arrayIndex)
    {
        _dataFrames.CopyTo(array, arrayIndex);
    }

    /// <summary>Returns an enumerator over the data frames.</summary>
    public IEnumerator<DataFrame> GetEnumerator()
    {
        return ((IEnumerable<DataFrame>)_dataFrames).GetEnumerator();
    }

    /// <summary>Returns the index of <paramref name="item"/>, or <c>-1</c> when not present.</summary>
    public int IndexOf(DataFrame item)
    {
        return _dataFrames.IndexOf(item);
    }

    /// <summary>Inserts <paramref name="item"/> at <paramref name="index"/>.</summary>
    public void Insert(int index, DataFrame item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _dataFrames.Insert(index, item);
    }

    /// <summary>Removes <paramref name="item"/>; returns <see langword="true"/> when it was found and removed.</summary>
    public bool Remove(DataFrame item)
    {
        return _dataFrames.Remove(item);
    }

    /// <summary>Removes the data frame at <paramref name="index"/>.</summary>
    public void RemoveAt(int index)
    {
        _dataFrames.RemoveAt(index);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_dataFrames).GetEnumerator();
    }
}
