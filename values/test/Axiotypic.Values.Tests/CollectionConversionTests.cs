// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

/// <summary>
/// The LINQ calls and factories that replace the helpers removed after version 0.27.0.
/// </summary>
public class CollectionConversionTests
{
    private static readonly AddableInt32Value[] s_values = [(AddableInt32Value)3, (AddableInt32Value)(-1), (AddableInt32Value)3];

    [Fact]
    public void Linq_ReadsTheUnderlyingValuesInOrder()
    {
        int[] array = s_values.Select(static v => (int)v).ToArray();
        List<int> list = s_values.Select(static v => (int)v).ToList();

        Assert.Equal([3, -1, 3], array);
        Assert.Equal([3, -1, 3], list);
        Assert.Equal(3, s_values.Where(static _ => true).Count());
        Assert.Empty(Array.Empty<AddableInt32Value>().Select(static v => (int)v));
    }

    [Fact]
    public void Linq_ReadsEachElementOnce()
    {
        var source = new CountingSource<AddableInt32Value>(s_values);

        Assert.Equal([3, -1, 3], source.Select(static v => (int)v).ToArray());
        Assert.Equal((1, 3), (source.Enumerations, source.Reads));
    }

    [Fact]
    public void GenericCode_ConvertsInBothDirections()
    {
        int[] numbers = Unwrap<AddableInt32Value, int>(s_values);

        Assert.Equal([3, -1, 3], numbers);
        Assert.Equal(s_values, Wrap<AddableInt32Value, int>(numbers));
        Assert.Throws<ArgumentOutOfRangeException>(() => Wrap<PositiveCount, int>(numbers));
    }

    [Fact]
    public void Linq_RefusesANullSource()
    {
        IEnumerable<AddableInt32Value> missing = null!;

        Assert.Throws<ArgumentNullException>("source", () => missing.Select(static v => (int)v));
        Assert.Throws<ArgumentNullException>("source", () => missing.Count());
    }

    [Fact]
    public void Linq_RefusesAnUninitializedGuardedValue()
    {
        OneBasedIndex[] values = [(OneBasedIndex)1, default];

        Assert.Throws<InvalidOperationException>(() => values.Select(static v => (int)v).ToArray());
        Assert.Throws<InvalidOperationException>(() => Unwrap<OneBasedIndex, int>(values));
    }

    [Fact]
    public void Factories_ReportAnInvalidValueDifferently()
    {
        Assert.Throws<ArgumentOutOfRangeException>("value", () => PositiveCount.FromValue(0));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => (PositiveCount)0);
        Assert.False(PositiveCount.TryFromValue(0, out var rejected));
        Assert.Equal(default, rejected);

        Assert.True(PositiveCount.TryFromValue(2, out var accepted));
        Assert.Equal(PositiveCount.FromValue(2), accepted);
        Assert.Equal((PositiveCount)2, accepted);
    }

    private static T[] Unwrap<TValue, T>(IEnumerable<TValue> values)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return values.Select(TValue.ConvertTo).ToArray();
    }

    private static TValue[] Wrap<TValue, T>(IEnumerable<T> values)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return values.Select(TValue.FromValue).ToArray();
    }

    /// <summary>Counts how often a caller enumerates it and how many elements the caller reads.</summary>
    internal sealed class CountingSource<T>(T[] items) : IEnumerable<T>
    {
        public int Enumerations { get; private set; }

        public int Reads { get; private set; }

        public IEnumerator<T> GetEnumerator()
        {
            Enumerations++;
            foreach (var item in items)
            {
                Reads++;
                yield return item;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
