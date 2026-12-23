// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyValueSetTests
{
    [Fact]
    public void DefaultCtor_IsEmpty()
    {
        Assert.Empty(new ReadOnlyValueSet<int>());
    }

    [Fact]
    public void EnumerableCtor_PopulatesDistinct()
    {
        var set = new ReadOnlyValueSet<int>([1, 2, 2, 3]);
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void EnumerableCtor_NullSource_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => new ReadOnlyValueSet<int>((IEnumerable<int>)null!));
    }

    [Fact]
    public void EnumerableCtor_FromAnotherReadOnlyValueSet_CopiesBackingSet()
    {
        var source = new ReadOnlyValueSet<int>([1, 2, 3]);
        var copy = new ReadOnlyValueSet<int>(source);

        ((ICollection<int>)source).Add(4);

        Assert.Contains(4, (IReadOnlySet<int>)source);
        Assert.True(copy.SetEquals([1, 2, 3]));
    }

    [Fact]
    public void Empty_StaticInstance_IsEmpty()
    {
        Assert.Empty(ReadOnlyValueSet<int>.Empty);
    }

    [Fact]
    public void Factory_Create_FromEmptySpan_ReturnsEmpty()
    {
        Assert.Same(ReadOnlyValueSet<int>.Empty, ReadOnlyValueSet.Create<int>([]));
    }

    [Fact]
    public void Factory_Create_FromSpan_DistinctValues()
    {
        var set = ReadOnlyValueSet.Create([1, 2, 2, 3]);
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void CollectionExpression_BuildsReadOnlyValueSet()
    {
        ReadOnlyValueSet<int> set = [1, 2, 3];
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void Contains_AndCopyTo_DelegateToInner()
    {
        var set = new ReadOnlyValueSet<int>([1, 2, 3]);
        // The set is both an IReadOnlySet<T> and an ISet<T>, so name the overload.
        Assert.Contains(2, (IReadOnlySet<int>)set);
        Assert.DoesNotContain(99, (IReadOnlySet<int>)set);

        var array = new int[3];
        set.CopyTo(array, 0);
        Assert.Equal(3, array.Distinct().Count());
    }

    [Fact]
    public void GetEnumerator_NonGeneric_IteratesItems()
    {
        var set = new ReadOnlyValueSet<int>([1, 2, 3]);
        var count = 0;
        foreach (var _ in (IEnumerable)set)
        {
            count++;
        }

        Assert.Equal(3, count);
    }

    [Fact]
    public void SetOperations_DelegateToInner()
    {
        var set = new ReadOnlyValueSet<int>([1, 2, 3]);
        Assert.True(set.IsProperSubsetOf([1, 2, 3, 4]));
        Assert.True(set.IsProperSupersetOf([1, 2]));
        Assert.True(set.IsSubsetOf([1, 2, 3]));
        Assert.True(set.IsSupersetOf([1, 2, 3]));
        Assert.True(set.Overlaps([3, 4]));
        Assert.True(set.SetEquals([3, 1, 2]));
    }

    [Fact]
    public void ICollection_Add_AddsToInner()
    {
        var set = new ReadOnlyValueSet<int>([1]);
        ((ICollection<int>)set).Add(2);
        Assert.Equal(2, set.Count);
    }

    [Fact]
    public void ICollection_Clear_EmptiesSet()
    {
        var set = new ReadOnlyValueSet<int>([1, 2, 3]);
        ((ICollection<int>)set).Clear();
        Assert.Empty(set);
    }

    [Fact]
    public void ICollection_Remove_Throws()
    {
        var set = new ReadOnlyValueSet<int>([1]);
        _ = Assert.Throws<NotSupportedException>(() => ((ICollection<int>)set).Remove(1));
    }

    [Fact]
    public void ICollection_IsReadOnly_ReturnsFalse()
    {
        Assert.False(((ICollection<int>)new ReadOnlyValueSet<int>()).IsReadOnly);
    }

    [Fact]
    public void Equality_SameContent_AreEqual()
    {
        var a = new ReadOnlyValueSet<int>([1, 2, 3]);
        var b = new ReadOnlyValueSet<int>([3, 2, 1]);
        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
    }


    [Fact]
    public void EqualSets_CanBeUsedInterchangeablyAsDictionaryKeys()
    {
        ReadOnlyValueSet<int> first = [1, 2, 3];
        ReadOnlyValueSet<int> reordered = [3, 2, 1];
        var dictionary = new Dictionary<ReadOnlyValueSet<int>, string> { [first] = "value" };

        Assert.Equal(first.GetHashCode(), reordered.GetHashCode());
        Assert.Equal("value", dictionary[reordered]);
    }

    [Fact]
    public void EqualCaseInsensitiveSets_HaveEqualHashes()
    {
        var first = new StringValueSet(["first", "second"], StringComparer.OrdinalIgnoreCase);
        var second = new StringValueSet(["SECOND", "FIRST"], StringComparer.OrdinalIgnoreCase);
        var dictionary = new Dictionary<ReadOnlyValueSet<string>, string> { [first] = "value" };

        Assert.True(first.Equals(second));
        Assert.True(second.Equals(first));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal("value", dictionary[second]);
    }

    [Fact]
    public void AlignedIntegerQuartets_HaveWellDistributedHashes()
    {
        const int sampleCount = 256;
        var hashes = new HashSet<int>();

        for (var sample = 0; sample < sampleCount; sample++)
        {
            var start = sample * 4;
            ReadOnlyValueSet<int> set = [start, start + 1, start + 2, start + 3];
            _ = hashes.Add(set.GetHashCode());
        }

        Assert.True(hashes.Count >= sampleCount * 0.95,
            $"Only {hashes.Count} distinct hashes for {sampleCount} different sets.");
    }

    [Fact]
    public void PairsOfItemsWithEqualHashes_DoNotAllHaveTheSameHash()
    {
        const int sampleCount = 256;
        var hashes = new HashSet<int>();

        for (long item = 0; item < sampleCount; item++)
        {
            // A long and its complement are different numbers with the same hash code.
            Assert.Equal(item.GetHashCode(), (~item).GetHashCode());
            ReadOnlyValueSet<long> set = [item, ~item];
            _ = hashes.Add(set.GetHashCode());
        }

        Assert.True(hashes.Count >= sampleCount * 0.95,
            $"Only {hashes.Count} distinct hashes for {sampleCount} different sets.");
    }

    [Theory]
    [InlineData("value")]
    [InlineData("VALUE")]
    public void SetsWithDifferentComparers_AreNotEqual(string otherValue)
    {
        var first = new StringValueSet(["value"], StringComparer.OrdinalIgnoreCase);
        var second = new StringValueSet([otherValue], StringComparer.Ordinal);

        Assert.False(first.Equals(second));
        Assert.False(second.Equals(first));
    }

    private sealed class StringValueSet(IEnumerable<string> values, IEqualityComparer<string> comparer)
        : ReadOnlyValueSet<string>(new HashSet<string>(values, comparer), noCopy: true);

    [Fact]
    public void BackingStoreCtor_RequiresAStoreAndNoCopy()
    {
        _ = Assert.Throws<ArgumentNullException>("set", () => new BackedSet(null!, noCopy: true));
        _ = Assert.Throws<ArgumentException>("noCopy", () => new BackedSet([], noCopy: false));
    }

    private sealed class BackedSet(HashSet<int> set, bool noCopy) : ReadOnlyValueSet<int>(set, noCopy);

    [Fact]
    public void Equality_DifferentContent_AreNotEqual()
    {
        var a = new ReadOnlyValueSet<int>([1]);
        var b = new ReadOnlyValueSet<int>([2]);
        Assert.False(a.Equals(b));
    }

    [Fact]
    public void Equality_NullOther_ReturnsFalse()
    {
        Assert.False(new ReadOnlyValueSet<int>([1]).Equals(null));
    }

    [Fact]
    public void Equality_DifferentType_ReturnsFalse()
    {
        Assert.False(new ReadOnlyValueSet<int>([1]).Equals("not a set"));
    }

    [Fact]
    public void ToString_RendersWithCollectionWriter()
    {
        var set = new ReadOnlyValueSet<int>([1, 2]);
        var s = set.ToString();
        Assert.Contains("1", s, StringComparison.Ordinal);
        Assert.Contains("2", s, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitConversion_FromArray_BuildsSet()
    {
        var arr = new[] { 1, 2, 3, 1 };
        var set = (ReadOnlyValueSet<int>)arr;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_FromHashSet_BuildsSet()
    {
        var hash = new HashSet<int> { 1, 2, 3 };
        var set = (ReadOnlyValueSet<int>)hash;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_FromSystemReadOnlyCollection_BuildsSet()
    {
        var roc = new System.Collections.ObjectModel.ReadOnlyCollection<int>([1, 2, 3]);
        var set = (ReadOnlyValueSet<int>)roc;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_FromSystemCollection_BuildsSet()
    {
        var coll = new System.Collections.ObjectModel.Collection<int> { 1, 2, 3 };
        var set = (ReadOnlyValueSet<int>)coll;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_FromListCollection_BuildsSet()
    {
        var coll = new ListCollection<int>([1, 2, 3]);
        var set = (ReadOnlyValueSet<int>)coll;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_FromReadOnlyListCollection_BuildsSet()
    {
        var ro = new ReadOnlyListCollection<int>([1, 2, 3]);
        var set = (ReadOnlyValueSet<int>)ro;
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ExplicitConversion_CopiesTheSourceOrReturnsEmpty()
    {
        var source = new HashSet<int> { 1, 2 };
        var set = (ReadOnlyValueSet<int>)source;
        Assert.True(source.Add(3));
        Assert.Equal(2, set.Count);

        Assert.Same(ReadOnlyValueSet<int>.Empty, (ReadOnlyValueSet<int>)Array.Empty<int>());
        _ = Assert.Throws<ArgumentNullException>(() => (ReadOnlyValueSet<int>)(HashSet<int>)null!);
    }

    [Fact]
    public void Copies_KeepTheComparerOnlyFromTheSameType()
    {
        var source = new HashSet<string>(["value"], StringComparer.OrdinalIgnoreCase);

        Assert.False(new ReadOnlyValueSet<string>(source).SetEquals(["VALUE"]));
        Assert.False(((ReadOnlyValueSet<string>)source).SetEquals(["VALUE"]));
        Assert.True(new ReadOnlyValueSet<string>(new StringValueSet(source, source.Comparer)).SetEquals(["VALUE"]));
    }

    // .NET 11's System.Text.Json deserializes an IReadOnlySet<T> that is not also an ISet<T> with a converter
    // that can create only the interface, so these fail there unless the set implements ISet<T>.

    [Fact]
    public void Json_Deserialize_WithReflection_ReadsDistinctItems()
    {
        var set = JsonSerializer.Deserialize<ReadOnlyValueSet<string>>("""["a","b","a"]""", JsonSerializerOptions.Default);

        Assert.NotNull(set);
        Assert.True(set.SetEquals(["a", "b"]));
    }

    [Fact]
    public void Json_RoundTrip_WithSourceGeneratedMetadata_KeepsItems()
    {
        var holder = new ReadOnlyValueSetHolder(["x", "y"]);

        var json = JsonSerializer.Serialize(holder, ReadOnlyValueSetJsonContext.Default.ReadOnlyValueSetHolder);
        var read = JsonSerializer.Deserialize(json, ReadOnlyValueSetJsonContext.Default.ReadOnlyValueSetHolder);

        Assert.NotNull(read);
        Assert.Equal(holder.Tags, read.Tags);
    }

    [Fact]
    public void Json_Deserialize_EmptyArray_IsEmpty()
    {
        var set = JsonSerializer.Deserialize("[]", ReadOnlyValueSetJsonContext.Default.ReadOnlyValueSetString);

        Assert.NotNull(set);
        Assert.Empty(set);
    }

    [Fact]
    public void SetMutators_OtherThanAdd_Throw()
    {
        ISet<int> set = new ReadOnlyValueSet<int>([1, 2]);

        _ = Assert.Throws<NotSupportedException>(() => set.ExceptWith([1]));
        _ = Assert.Throws<NotSupportedException>(() => set.IntersectWith([1]));
        _ = Assert.Throws<NotSupportedException>(() => set.SymmetricExceptWith([1]));
        _ = Assert.Throws<NotSupportedException>(() => set.UnionWith([3]));
        Assert.True(set.SetEquals([1, 2]));
    }
}

internal sealed record ReadOnlyValueSetHolder(ReadOnlyValueSet<string> Tags);

[JsonSerializable(typeof(ReadOnlyValueSetHolder))]
[JsonSerializable(typeof(ReadOnlyValueSet<string>))]
internal sealed partial class ReadOnlyValueSetJsonContext : JsonSerializerContext;
