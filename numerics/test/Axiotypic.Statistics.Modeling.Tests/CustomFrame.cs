// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A series that a caller wrote. It can report a length and a type that do not match its values.</summary>
internal sealed class CustomSeries<T>(string name, int length, T[] values) : IReadOnlySeries<T> where T : IEquatable<T>
{
    public string Name => name;
    public int Length => length;
    public int Count => length;
    public bool IsEmpty => length == 0;
    public bool IsCategorical => false;
    public bool IsNullable => false;
    public bool IsNumeric => true;
    public bool HasValueLabels => false;
    public SeriesDataType DataType => throw new NotSupportedException();
    public Type ItemType { get; init; } = typeof(T);
    public IReadOnlyCategorySet Categories => throw new NotSupportedException();
    public IReadOnlyValueLabelCollection<T> ValueLabels => throw new NotSupportedException();
    IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;
    public T this[int index] => values[index];
    public SeriesValue GetValue(int index) => throw new NotSupportedException();
    public ReadOnlySpan<T> AsReadOnlySpan() => values;
    public IReadOnlySeries<T> Slice(int start, int length) => throw new NotSupportedException();
    public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool Equals(IReadOnlySeries<T>? other) => ReferenceEquals(this, other);
}

internal sealed class CustomFrame(params IReadOnlySeries[] columns) : IReadOnlyDataFrame
{
    public string? Name => null;
    public int Count => columns.Length;
    public IReadOnlySeries this[int index] => columns[index];
    public IReadOnlySeries? this[string name] => throw new NotSupportedException();
    public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => throw new NotSupportedException();
}
