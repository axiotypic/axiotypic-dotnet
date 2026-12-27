// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace Axiotypic.Collections.Generic;

public class DictionaryEqualityComparerTests
{
    [Fact]
    public void HashingAnOrdinaryDictionaryDoesNotAllocate()
    {
        var source = new Dictionary<int, int> { [1] = 2, [3] = 4 };
        Check(source);
        Check(new ValueDictionary<int, int>(source));
        Check(new ReadOnlyValueDictionary<int, int>(source));

        static void Check(IReadOnlyDictionary<int, int> dictionary)
        {
            var comparer = DictionaryEqualityComparer<int, int>.Default;
            var expected = comparer.GetHashCode(dictionary);
            var before = AllocationCounter.Start();
            var actual = comparer.GetHashCode(dictionary);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(expected, actual);
            Assert.Equal(0, allocated);
        }
    }

    private static readonly DictionaryEqualityComparer<string, int> s_comparer =
        DictionaryEqualityComparer<string, int>.Default;

    [Fact]
    public void Equals_BothNull_ReturnsTrue()
    {
        Assert.True(s_comparer.Equals((IDictionary<string, int>?)null, null));
        Assert.True(s_comparer.Equals((IReadOnlyDictionary<string, int>?)null, null));
    }

    [Fact]
    public void Equals_OneNull_ReturnsFalse()
    {
        IDictionary<string, int> dict = new Dictionary<string, int> { ["a"] = 1 };

        Assert.False(s_comparer.Equals(dict, null));
        Assert.False(s_comparer.Equals(null, dict));
    }

    [Fact]
    public void Equals_SameEntries_ReturnsTrue()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        IDictionary<string, int> b = new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 };

        Assert.True(s_comparer.Equals(a, b));
    }

    [Fact]
    public void Calls_accept_dictionaries_of_different_types_without_a_cast()
    {
        // This test is about overload resolution, so the variables keep the types that callers have.
        var framework = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        var sorted = new SortedDictionary<string, int>(framework);
        var mutable = new ValueDictionary<string, int>(framework);
        var readOnly = new ReadOnlyValueDictionary<string, int>(framework);
        var readOnlySorted = new ReadOnlySortedValueDictionary<string, int>(framework);

        Assert.True(s_comparer.Equals(framework, sorted));
        Assert.True(s_comparer.Equals(sorted, mutable));
        Assert.True(s_comparer.Equals(mutable, readOnly));
        Assert.True(s_comparer.Equals(readOnly, readOnlySorted));
        Assert.True(s_comparer.Equals(readOnlySorted, framework));

        var hashCode = s_comparer.GetHashCode(framework);
        Assert.Equal(hashCode, s_comparer.GetHashCode(sorted));
        Assert.Equal(hashCode, s_comparer.GetHashCode(mutable));
        Assert.Equal(hashCode, s_comparer.GetHashCode(readOnly));
        Assert.Equal(hashCode, s_comparer.GetHashCode(readOnlySorted));
    }

    [Fact]
    public void Equals_DifferentValues_ReturnsFalse()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1 };
        IDictionary<string, int> b = new Dictionary<string, int> { ["a"] = 2 };

        Assert.False(s_comparer.Equals(a, b));
    }

    [Fact]
    public void Equals_DifferentKeys_ReturnsFalse()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1 };
        IDictionary<string, int> b = new Dictionary<string, int> { ["b"] = 1 };

        Assert.False(s_comparer.Equals(a, b));
    }

    [Fact]
    public void Equals_DifferentCounts_ReturnsFalse()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1 };
        IDictionary<string, int> b = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        Assert.False(s_comparer.Equals(a, b));
    }

    [Fact]
    public void GetHashCode_SameInstance_ReturnsSameHash()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        Assert.Equal(s_comparer.GetHashCode(a), s_comparer.GetHashCode(a));
    }

    [Fact]
    public void GetHashCode_SameEntriesDifferentOrder_ReturnsSameHash()
    {
        IDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        IDictionary<string, int> b = new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 };

        Assert.True(s_comparer.Equals(a, b));
        Assert.Equal(s_comparer.GetHashCode(a), s_comparer.GetHashCode(b));
    }

    [Fact]
    public void GetHashCode_ReadOnlyDictionarySameEntriesDifferentOrder_ReturnsSameHash()
    {
        IReadOnlyDictionary<string, int> a = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        IReadOnlyDictionary<string, int> b = new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 };

        Assert.True(s_comparer.Equals(a, b));
        Assert.Equal(s_comparer.GetHashCode(a), s_comparer.GetHashCode(b));
    }

    [Fact]
    public void GetHashCode_NullThrows()
    {
        _ = Assert.Throws<ArgumentNullException>(() => s_comparer.GetHashCode((IDictionary<string, int>)null!));
        _ = Assert.Throws<ArgumentNullException>(() => s_comparer.GetHashCode((IReadOnlyDictionary<string, int>)null!));
    }

    [Fact]
    public void Default_ReturnsSingleton()
    {
        var a = DictionaryEqualityComparer<string, int>.Default;
        var b = DictionaryEqualityComparer<string, int>.Default;

        Assert.Same(a, b);
    }
}
