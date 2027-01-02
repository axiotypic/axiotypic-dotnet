// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class CategoryLookupTests
{
    [Fact]
    public void KeysCannotBeReplacedThroughTheCollection()
    {
        var lookup = new CategoryLookup<string>(["A", "B"]);
        if (lookup.Keys is System.Collections.ICollection collection)
        {
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        }

        if (lookup.Keys is IList<string> list)
        {
            Assert.Throws<NotSupportedException>(() => list[0] = "B");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SourceMembershipSurvivesMutation(bool sorted)
    {
        ISet<string> source = sorted
            ? new SortedSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        source.Add("B");
        source.Add("A");
        var categories = CategorySet.Create(source).AsReadOnly();
        string[] order = ["b", "a"];
        var lookup = new CategoryLookup<string>(categories, order);
        source.Clear();
        order[0] = "changed";
        Assert.Equal(["B", "A"], lookup.Keys);
        Assert.Equal(0, lookup.IndexOf("B"));
        Assert.Equal(1, lookup.IndexOf("a"));
        Assert.Equal(-1, lookup.IndexOf("C"));
        Assert.Equal(-1, lookup.IndexOf(null!));

        var extended = lookup.Extend(["c", "B", "C", "d"]);
        Assert.Equal(["B", "A", "c", "d"], extended.Keys);
        Assert.Equal(2, extended.IndexOf("C"));
        Assert.Equal(-1, lookup.IndexOf("c"));
        Assert.Same(extended, extended.Extend(["D", "C"]));
        Assert.Throws<ArgumentException>(() => extended.Extend(["e", null!]));
    }

    [Fact]
    public void ExplicitOrderCoversExactlyTheDeclaredSet()
    {
        var ordered = CategorySet.CreateOrdered<int>(5, 1);
        Assert.Equal(0, new CategoryLookup<int>(ordered, [5, 1]).IndexOf(5));
        Assert.Throws<ArgumentException>(() => new CategoryLookup<int>(ordered, [1, 5]));
        Assert.Throws<ArgumentException>(() => new CategoryLookup<int>(ordered, [5, 2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CategoryLookup<int>(ordered, [5]));
        Assert.Throws<ArgumentException>(() => new CategoryLookup<string>(["a", "A"], StringComparer.OrdinalIgnoreCase));
        Assert.Throws<ArgumentException>(() => new CategoryLookup<double>([1, double.NaN]));
        Assert.Throws<ArgumentException>(() => new CategoryLookup<string>(["x", null!]));
        Assert.Equal(-1, new CategoryLookup<double>([1]).IndexOf(double.NaN));
    }

    [Fact]
    public void CheckingAnExternalOrderDoesNotScanTheSetForEachPosition()
    {
        int[] keys = [.. Enumerable.Range(0, 100)];
        var categories = new OrderedKeys(keys);
        var lookup = new CategoryLookup<int>(categories, keys);

        Assert.Equal(keys, lookup.Keys);
        Assert.InRange(categories.Scans, 1, 2);
        Array.Reverse(keys);
        Assert.Throws<ArgumentException>("keys", () => new CategoryLookup<int>(categories, keys));
    }

    [Fact]
    public void ExtendingWithKnownKeysDoesNotAllocate()
    {
        var lookup = new CategoryLookup<string>(["A", "B"], StringComparer.OrdinalIgnoreCase);
        string[] keys = ["a", "B", "b"];
        Assert.Same(lookup, lookup.Extend(keys));

        var before = AllocationCounter.Start();
        var result = lookup.Extend(keys);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Same(lookup, result);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void AListedMissingCategoryIsRejectedBeforeCheckingTheOrder()
    {
        var categories = new CategorySet<double> { 1, double.NaN };
        Assert.Throws<ArgumentException>("categories", () => new CategoryLookup<double>(categories, [1]));
        Assert.Throws<ArgumentException>("categories", () => new CategoryLookup<double>(categories, [1, double.NaN]));
        var labels = new CategorySet<string> { "A", null! };
        Assert.Throws<ArgumentException>("categories", () => new CategoryLookup<string>(labels, ["A"]));
    }

    [Fact]
    public void AnOpaqueWrapperRequiresMembershipRules()
    {
        var backing = new HashSet<string>(["A"], StringComparer.OrdinalIgnoreCase);
        var view = new System.Collections.ObjectModel.ReadOnlySet<string>(backing);
        var hidden = ReadOnlyCategorySet.Create(view);
        Assert.Throws<ArgumentException>(() => new CategoryLookup<string>(hidden, ["A"]));
        var explicitSet = ReadOnlyCategorySet.Create(view, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(0, new CategoryLookup<string>(explicitSet, ["A"]).IndexOf("a"));

        // A copy has storage of its own, which uses default equality.
        Assert.Equal(-1, new CategoryLookup<string>(hidden.Copy(), ["A"]).IndexOf("a"));
        Assert.Equal(0, new CategoryLookup<string>(hidden.ToCategorySet(), ["A"]).IndexOf("A"));
        Assert.Equal(0, new CategoryLookup<string>(hidden.ToCategorySet().Copy(), ["A"]).IndexOf("A"));
    }

    [Fact]
    public void ACopyThatWouldMergeCategoriesFailsInTheSameWayWithAndWithoutAnOrder()
    {
        var unordered = ReadOnlyCategorySet.Create(new HashSet<string>(["a", "A"]), StringComparer.OrdinalIgnoreCase);
        var ordered = ReadOnlyCategorySet.Create(
            ReadOnlyCategorySet.CreateOrdered("a", "A"), StringComparer.OrdinalIgnoreCase);

        Assert.False(unordered.IsOrdered);
        Assert.True(ordered.IsOrdered);
        foreach (var categories in new[] { unordered, ordered })
        {
            Assert.Throws<InvalidOperationException>(() => categories.Copy());
            Assert.Throws<InvalidOperationException>(() => categories.ToCategorySet());
        }
    }

    [Fact]
    public void OrdinaryOwnedStorageHasKnownEquality()
    {
        var mutable = new CategorySet<string> { "a", "b" };
        var readOnly = new ReadOnlyCategorySet<string>(["b", "a"], ordered: false);
        Assert.Equal(0, new CategoryLookup<string>(mutable, ["a", "b"]).IndexOf("a"));
        Assert.Equal(1, new CategoryLookup<string>(readOnly, ["a", "b"]).IndexOf("b"));
    }

    // IndexOf on the interface scans from the first key on each call.
    private sealed class OrderedKeys(int[] keys) : SortedSet<int>(keys),
        IReadOnlyCategorySet<int>, ICategorySetComparerProvider<int>
    {
        public bool IsEmpty => Count == 0;
        public bool IsOrdered => true;
        public int Scans { get; private set; }

        IEqualityComparer<int> ICategorySetComparerProvider<int>.Comparer => EqualityComparer<int>.Default;

        IEnumerator<int> IEnumerable<int>.GetEnumerator()
        {
            Scans++;
            return GetEnumerator();
        }
    }
}
