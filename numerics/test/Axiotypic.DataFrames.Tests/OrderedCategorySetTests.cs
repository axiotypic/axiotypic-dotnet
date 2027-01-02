// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class OrderedCategorySetTests
{
    private static readonly string[] s_stages = ["not_yet", "emerging", "achieved"];

    [Fact]
    public void ABulkOperationThatFailsChangesNothing()
    {
        var set = CategorySet.CreateOrdered("low", "high");
        Assert.Throws<ArgumentException>("other", () => set.UnionWith(["mid", null!, "top"]));
        Assert.Throws<ArgumentException>("other", () => set.SymmetricExceptWith(["low", "mid", null!]));
        Assert.Equal(["low", "high"], set);

        var numbers = CategorySet.CreateOrdered(1.0, 2.0);
        Assert.Throws<ArgumentException>("other", () => numbers.UnionWith([3, double.NaN]));
        Assert.Throws<ArgumentException>("other", () => numbers.SymmetricExceptWith([1, double.NaN]));
        Assert.Equal([1.0, 2.0], numbers);

        var integers = CategorySet.CreateOrdered<NaInt<int>>(1, 2);
        Assert.Throws<ArgumentException>("other", () => integers.UnionWith([3, NaInt<int>.Na]));
        Assert.Throws<ArgumentException>("other", () => integers.SymmetricExceptWith([1, NaInt<int>.Na]));
        Assert.Equal<NaInt<int>>([1, 2], integers);

        // Neither of these adds anything, so a value that cannot be a category does no harm.
        set.ExceptWith(["low", null!]);
        Assert.Equal(["high"], set);
        numbers.IntersectWith([2, double.NaN]);
        Assert.Equal([2.0], numbers);
    }

    [Fact]
    public void ABulkOperationKeepsTheOrderOfTheOtherCategories()
    {
        Assert.Equal(["c", "a"], Change(set => set.ExceptWith(["d", "b", "x"])));
        Assert.Equal(["c", "b"], Change(set => set.IntersectWith(["b", "x", "c"])));
        Assert.Equal(["c", "b", "y", "x"], Change(set => set.SymmetricExceptWith(["a", "y", "d", "x", "y"])));
        Assert.Equal(["c", "a", "d", "b", "x"], Change(set => set.UnionWith(["b", "x", "x"])));

        // The other collection can be the set itself.
        Assert.Empty(Change(set => set.ExceptWith(set)));
        Assert.Empty(Change(set => set.SymmetricExceptWith(set)));
        Assert.Equal(["c", "a", "d", "b"], Change(set => set.IntersectWith(set)));
        Assert.Equal(["c", "a", "d", "b"], Change(set => set.UnionWith(set)));

        static CategorySet<string> Change(Action<CategorySet<string>> change)
        {
            var set = CategorySet.CreateOrdered("c", "a", "d", "b");
            change(set);
            Assert.Equal(Enumerable.Range(0, set.Count), set.Select(set.IndexOf));
            return set;
        }
    }

    [Fact]
    public void RemovingManyCategoriesTakesOnePass()
    {
        const int Count = 80_000;
        var all = Enumerable.Range(0, Count).ToArray();
        var half = all[..(Count / 2)];
        var rest = all[(Count / 2)..];
        AssertOnePass(set => set.ExceptWith(half));
        AssertOnePass(set => set.IntersectWith(rest));
        AssertOnePass(set => set.SymmetricExceptWith(half));

        void AssertOnePass(Action<CategorySet<int>> change)
        {
            // Removing one category at a time moves every later category for each removal. That takes hundreds of times
            // as long as creating the set.
            var set = Create();
            TimeRatio.AssertAtMost(4,
                () =>
                {
                    set = Create();
                    change(set);
                },
                () => Create(),
                referenceRuns: 10);
            Assert.Equal(rest, set);
        }

        CategorySet<int> Create() => new(all, true);
    }

    [Fact]
    public void CreateOrdered_KeepsTheOrderGiven()
    {
        // Neither the numeric order nor the reverse of it.
        var set = CategorySet.CreateOrdered(50, 10, 90);

        Assert.True(set.IsOrdered);
        Assert.Equal(3, set.Count);
        Assert.Equal([50, 10, 90], set);
        Assert.Equal(50, set[0]);
        Assert.Equal(10, set[1]);
        Assert.Equal(90, set[2]);
        Assert.Equal(0, set.IndexOf(50));
        Assert.Equal(1, set.IndexOf(10));
        Assert.Equal(2, set.IndexOf(90));
        Assert.Equal(-1, set.IndexOf(30));
    }

    [Fact]
    public void Compare_UsesThePositionsAndNotTheValues()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);

        Assert.True(set.Compare(50, 10) < 0);
        Assert.True(set.Compare(10, 50) > 0);
        Assert.True(set.Compare(10, 90) < 0);
        Assert.Equal(0, set.Compare(90, 90));
        Assert.Equal("x", Assert.Throws<ArgumentException>(() => set.Compare(30, 10)).ParamName);
        Assert.Equal("y", Assert.Throws<ArgumentException>(() => set.Compare(10, 30)).ParamName);
    }

    [Fact]
    public void AnOrderedSetOfStrings_KeepsItsOrder()
    {
        var set = new CategorySet<string>(s_stages, ordered: true);

        Assert.True(set.IsOrdered);
        Assert.Equal(s_stages, set);
        Assert.Equal(2, set.IndexOf("achieved"));
        Assert.Equal(-1, set.IndexOf("unknown"));
        Assert.Equal(-1, set.IndexOf(null!));
        Assert.DoesNotContain(null!, (IReadOnlySet<string>)set);
        Assert.False(set.Remove(null!));
        Assert.True(set.Compare("not_yet", "achieved") < 0);
    }

    [Fact]
    public void AnIndexOutsideTheSet_Throws()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set[3]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set.AsReadOnly()[3]);
    }

    [Fact]
    public void AnUnorderedSet_HasNoPositions()
    {
        CategorySet<int> set = [50, 10, 90];
        var fromConstructor = new CategorySet<int>([50, 10, 90, 10], ordered: false);

        Assert.False(set.IsOrdered);
        Assert.False(fromConstructor.IsOrdered);
        Assert.Equal(3, fromConstructor.Count);
        Assert.False(new CategorySet<int>().IsOrdered);
        Assert.False(set.AsReadOnly().IsOrdered);
        Assert.False(ReadOnlyCategorySet<int>.Empty.IsOrdered);

        _ = Assert.Throws<InvalidOperationException>(() => set[0]);
        _ = Assert.Throws<InvalidOperationException>(() => set.IndexOf(50));
        _ = Assert.Throws<InvalidOperationException>(() => set.Compare(50, 10));
        _ = Assert.Throws<InvalidOperationException>(() => set.AsReadOnly()[0]);
        _ = Assert.Throws<InvalidOperationException>(() => set.AsReadOnly().IndexOf(50));
        _ = Assert.Throws<InvalidOperationException>(() => set.AsReadOnly().Compare(50, 10));
    }

    [Fact]
    public void ACategoryListedTwice_IsRefused()
    {
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(1, 2, 1));
        _ = Assert.Throws<ArgumentException>(() => new CategorySet<string>(["a", "b", "a"], ordered: true));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlyCategorySet.CreateOrdered(1, 2, 1));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlyCategorySet<int>([1, 2, 1], ordered: true));
    }

    [Fact]
    public void AMessage_EscapesAndShortensTheTextOfACategory()
    {
        // A message shows 64 characters: these two and 62 of the others.
        var text = "a\u001b" + new string('x', 5_000);
        var shown = "a\\u001b" + new string('x', 62) + "...";
        var set = CategorySet.CreateOrdered("a", "b");

        var repeated = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(text, text));
        Assert.StartsWith($"The category {shown} is listed twice.", repeated.Message, StringComparison.Ordinal);

        var first = Assert.Throws<ArgumentException>(() => set.Compare(text, "a"));
        Assert.StartsWith($"{shown} is not a category.", first.Message, StringComparison.Ordinal);
        var second = Assert.Throws<ArgumentException>(() => set.AsReadOnly().Compare("a", text));
        Assert.StartsWith($"{shown} is not a category.", second.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>(() => set.Compare(null!, "a"));
        Assert.StartsWith("null is not a category.", missing.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a\U000E0041b", "a\\U000e0041b")]
    [InlineData("a\u2028b", "a\\u2028b")]
    [InlineData("\U0001F600", "\U0001F600")]
    public void AMessage_EscapesWholeCharacters(string category, string shown)
    {
        var exception = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered("a", "b").Compare(category, "a"));
        Assert.StartsWith($"{shown} is not a category.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessage_DoesNotCutACharacterInHalf()
    {
        var text = new string('x', 63) + "\U0001F600";
        var exception = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered("a", "b").Compare(text, "a"));
        Assert.StartsWith(new string('x', 63) + "... is not", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NullOrAMissingValue_IsNotAnOrderedCategory()
    {
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered("a", null!));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered<NaInt<int>>(1, NaInt<int>.Na));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered<NaFloat<double>>(1.0, NaFloat<double>.Na));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered<NaValue<string>>("a", NaValue<string>.Na));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(1.0, double.NaN));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(1.0f, float.NaN));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered((Half)1.0f, Half.NaN));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(BFloat16.One, BFloat16.NaN));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered((NFloat)1.0, NFloat.NaN));
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered(Decimal64.One, Decimal64.NaN));
        Assert.True(CategorySet.IsMissing(BFloat16.NaN));
        Assert.True(CategorySet.IsMissing(NFloat.NaN));
        Assert.False(CategorySet.IsMissing((NFloat)1.0));
        Assert.True(CategorySet.IsMissing(Decimal32.NaN));
        Assert.True(CategorySet.IsMissing(Decimal64.NaN));
        Assert.True(CategorySet.IsMissing(Decimal128.NaN));
        Assert.False(CategorySet.IsMissing(Decimal64.One));
        _ = Assert.Throws<ArgumentException>(() => new CategoryLookup<NFloat>([NFloat.NaN]));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlyCategorySet.CreateOrdered<NaInt<int>>(NaInt<int>.Na));

        var set = CategorySet.CreateOrdered<NaInt<int>>(1, 2);
        _ = Assert.Throws<ArgumentException>(() => set.Add(NaInt<int>.Na));
        _ = Assert.Throws<ArgumentException>(() => set.UnionWith([3, NaInt<int>.Na]));
        Assert.DoesNotContain(NaInt<int>.Na, (IReadOnlySet<NaInt<int>>)set);
        Assert.Equal(-1, set.IndexOf(NaInt<int>.Na));

        _ = Assert.Throws<ArgumentNullException>(() => new CategorySet<int>(null!, ordered: true));
        _ = Assert.Throws<ArgumentNullException>(() => new CategorySet<int>(null!, ordered: false));
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyCategorySet<int>(null!, ordered: true));
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyCategorySet<int>(null!, ordered: false));
    }

    [Fact]
    public void AnUnorderedSet_CanStillListAMissingValue()
    {
        CategorySet<NaInt<int>> set = [1, NaInt<int>.Na];

        Assert.Contains(NaInt<int>.Na, (IReadOnlySet<NaInt<int>>)set);
        Assert.Equal(2, set.Count);
    }

    [Fact]
    public void Add_MakesTheNewCategoryTheHighest()
    {
        var set = CategorySet.CreateOrdered("low", "high");

        Assert.True(set.Add("higher"));
        Assert.False(set.Add("low"));
        ((ICollection<string>)set).Add("highest");
        ((ICollection<string>)set).Add("high");

        Assert.Equal(["low", "high", "higher", "highest"], set);
        Assert.Equal(0, set.IndexOf("low"));
        Assert.Equal(3, set.IndexOf("highest"));
        Assert.False(set.IsReadOnly);
    }

    [Fact]
    public void Remove_MovesTheHigherCategoriesDown()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90, 70);

        Assert.True(set.Remove(10));
        Assert.False(set.Remove(10));

        Assert.Equal([50, 90, 70], set);
        Assert.Equal(1, set.IndexOf(90));
        Assert.Equal(2, set.IndexOf(70));
        Assert.Equal(-1, set.IndexOf(10));
        Assert.Equal(70, set[2]);

        set.Clear();
        Assert.True(set.IsEmpty);
        Assert.True(set.IsOrdered);
        Assert.True(set.Add(5));
        Assert.Equal(0, set.IndexOf(5));
    }

    [Fact]
    public void CopyTo_WritesTheCategoriesInOrder()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);
        var target = new int[5];

        set.CopyTo(target, 1);

        Assert.Equal([0, 50, 10, 90, 0], target);
    }

    [Fact]
    public void TheSetOperations_KeepTheOrderOfWhatRemains()
    {
        var union = CategorySet.CreateOrdered(50, 10, 90);
        union.UnionWith([70, 10, 30, 70]);
        Assert.Equal([50, 10, 90, 70, 30], union);

        var intersection = CategorySet.CreateOrdered(50, 10, 90, 70);
        intersection.IntersectWith([70, 20, 50, 70]);
        Assert.Equal([50, 70], intersection);
        Assert.Equal(1, intersection.IndexOf(70));

        var difference = CategorySet.CreateOrdered(50, 10, 90, 70);
        difference.ExceptWith([10, 20, 70, 10]);
        Assert.Equal([50, 90], difference);
        Assert.Equal(1, difference.IndexOf(90));

        // A value listed twice in the other collection is removed once, not removed and added back.
        var symmetric = CategorySet.CreateOrdered(50, 10, 90);
        symmetric.SymmetricExceptWith([10, 30, 10, 30]);
        Assert.Equal([50, 90, 30], symmetric);
        Assert.Equal(2, symmetric.IndexOf(30));
    }

    [Fact]
    public void ASetOperationWithItself_GivesTheSameResultAsAHashSet()
    {
        var union = CategorySet.CreateOrdered(50, 10, 90);
        union.UnionWith(union);
        Assert.Equal([50, 10, 90], union);

        var intersection = CategorySet.CreateOrdered(50, 10, 90);
        intersection.IntersectWith(intersection);
        Assert.Equal([50, 10, 90], intersection);

        var difference = CategorySet.CreateOrdered(50, 10, 90);
        difference.ExceptWith(difference);
        Assert.Empty(difference);

        var symmetric = CategorySet.CreateOrdered(50, 10, 90);
        symmetric.SymmetricExceptWith(symmetric);
        Assert.Empty(symmetric);

        // A read-only view of the set is another way to pass the set to itself.
        var viewed = CategorySet.CreateOrdered(50, 10, 90);
        viewed.ExceptWith(viewed.AsReadOnly());
        Assert.Empty(viewed);

        var same = CategorySet.CreateOrdered(50, 10, 90);
        Assert.True(same.SetEquals(same));
        Assert.True(same.IsSubsetOf(same));
        Assert.True(same.IsSupersetOf(same));
        Assert.False(same.IsProperSubsetOf(same));
        Assert.False(same.IsProperSupersetOf(same));
        Assert.True(same.Overlaps(same));
    }

    [Fact]
    public void TheSetOperations_AgreeWithAHashSet()
    {
        for (var trial = 0; trial < 500; trial++)
        {
            // Up to six distinct values in no particular order, and up to eight that can repeat.
            var draws = GeneratedSamples.CreateChoices(trial, 20, 8);
            int[] mine = [.. draws[..8].Distinct().Take(draws[8] % 7)];
            var other = draws[10..(10 + draws[9])];

            var expected = new HashSet<int>(mine);
            var set = new CategorySet<int>(mine, ordered: true);
            var view = set.AsReadOnly();

            Assert.Equal(expected.SetEquals(other), set.SetEquals(other));
            Assert.Equal(expected.IsSubsetOf(other), set.IsSubsetOf(other));
            Assert.Equal(expected.IsProperSubsetOf(other), set.IsProperSubsetOf(other));
            Assert.Equal(expected.IsSupersetOf(other), set.IsSupersetOf(other));
            Assert.Equal(expected.IsProperSupersetOf(other), set.IsProperSupersetOf(other));
            Assert.Equal(expected.Overlaps(other), set.Overlaps(other));
            Assert.Equal(expected.SetEquals(other), view.SetEquals(other));
            Assert.Equal(expected.IsSubsetOf(other), view.IsSubsetOf(other));
            Assert.Equal(expected.IsProperSubsetOf(other), view.IsProperSubsetOf(other));
            Assert.Equal(expected.IsSupersetOf(other), view.IsSupersetOf(other));
            Assert.Equal(expected.IsProperSupersetOf(other), view.IsProperSupersetOf(other));
            Assert.Equal(expected.Overlaps(other), view.Overlaps(other));

            AssertOperation(mine, other, static (s, o) => s.UnionWith(o));
            AssertOperation(mine, other, static (s, o) => s.IntersectWith(o));
            AssertOperation(mine, other, static (s, o) => s.ExceptWith(o));
            AssertOperation(mine, other, static (s, o) => s.SymmetricExceptWith(o));
        }
    }

    [Fact]
    public void TheSetOperations_RefuseNull()
    {
        var set = CategorySet.CreateOrdered(1, 2);

        _ = Assert.Throws<ArgumentNullException>(() => set.UnionWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IntersectWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.ExceptWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.SymmetricExceptWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.SetEquals(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.Overlaps(null!));
    }

    [Fact]
    public void ARefusedCategory_IsReportedUnderTheNameOfTheCallersParameter()
    {
        var set = CategorySet.CreateOrdered("a");

        Assert.Equal("item", Assert.Throws<ArgumentException>(() => set.Add(null!)).ParamName);
        Assert.Equal(
            "categories", Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered("a", null!)).ParamName);
        Assert.Equal(
            "categories",
            Assert.Throws<ArgumentException>(() => ReadOnlyCategorySet.CreateOrdered(1.0, double.NaN)).ParamName);
    }

    [Fact]
    public void ASetOperationWithAQueryOverTheSet_ReadsTheSetAsItWas()
    {
        var union = CategorySet.CreateOrdered(50, 10, 90);
        union.UnionWith(union.Select(static category => category + 40));
        Assert.Equal([50, 10, 90, 130], union);

        var symmetric = CategorySet.CreateOrdered(50, 10, 90);
        symmetric.SymmetricExceptWith(symmetric.Select(static category => category + 40));
        Assert.Equal([10, 130], symmetric);

        var difference = CategorySet.CreateOrdered(50, 10, 90);
        difference.ExceptWith(difference.Where(static category => category > 10));
        Assert.Equal([10], difference);

        var intersection = CategorySet.CreateOrdered(50, 10, 90);
        intersection.IntersectWith(intersection.Where(static category => category > 10));
        Assert.Equal([50, 90], intersection);
    }

    [Fact]
    public void AReadOnlyView_SharesTheOrderAndTheStorage()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);
        var view = set.AsReadOnly();
        var created = ReadOnlyCategorySet.Create<int>(set);
        var viewOfView = ReadOnlyCategorySet.Create(view, EqualityComparer<int>.Default);

        Assert.True(view.IsOrdered);
        Assert.True(created.IsOrdered);
        Assert.True(viewOfView.IsOrdered);
        Assert.Equal([50, 10, 90], view);
        Assert.Equal(1, view.IndexOf(10));
        Assert.Equal(90, view[2]);
        Assert.True(view.Compare(50, 90) < 0);

        _ = set.Add(70);
        _ = set.Remove(50);

        Assert.Equal([10, 90, 70], view);
        Assert.Equal(0, view.IndexOf(10));
        Assert.Equal(2, created.IndexOf(70));
        Assert.Equal(70, viewOfView[2]);
    }

    [Fact]
    public void AReadOnlyOrderedSet_KeepsTheOrderGiven()
    {
        var set = ReadOnlyCategorySet.CreateOrdered("not_yet", "emerging", "achieved");
        var fromConstructor = new ReadOnlyCategorySet<string>(s_stages, ordered: true);
        var unordered = new ReadOnlyCategorySet<string>(s_stages, ordered: false);

        Assert.True(set.IsOrdered);
        Assert.Equal(s_stages, set);
        Assert.Equal(1, set.IndexOf("emerging"));
        Assert.Equal("achieved", set[2]);
        Assert.Equal(-1, set.IndexOf("unknown"));
        Assert.True(fromConstructor.IsOrdered);
        Assert.Equal(s_stages, fromConstructor);
        Assert.False(unordered.IsOrdered);
        Assert.True(unordered.SetEquals(s_stages));
    }

    [Fact]
    public void CreatingAViewOfAnEmptyOrderedSet_PreservesOrderAndSharesStorage()
    {
        var set = CategorySet.CreateOrdered<int>();
        var view = ReadOnlyCategorySet.Create((IReadOnlySet<int>)set);

        Assert.True(view.IsOrdered);
        Assert.True(set.Add(12));
        Assert.Equal(12, view[0]);
    }

    [Fact]
    public void ACopy_KeepsTheOrderAndHasItsOwnStorage()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);
        var copy = set.Copy();
        var view = set.AsReadOnly();
        var mutable = view.ToCategorySet();
        var readOnlyCopy = view.Copy();

        _ = set.Remove(50);

        IReadOnlyCategorySet<int>[] independents = [copy, mutable, readOnlyCopy];

        foreach (var independent in independents)
        {
            Assert.True(independent.IsOrdered);
            Assert.Equal([50, 10, 90], independent);
            Assert.Equal(2, independent.IndexOf(90));
        }

        CategorySet<int> unordered = [3, 1, 2];
        Assert.False(unordered.Copy().IsOrdered);
        Assert.False(unordered.AsReadOnly().Copy().IsOrdered);
        Assert.False(unordered.AsReadOnly().ToCategorySet().IsOrdered);
        Assert.True(unordered.Copy().SetEquals(unordered));
        Assert.NotSame(unordered, unordered.Copy());
    }

    [Fact]
    public void WrappingAnOrderedSet_SharesItsOrder_AndEnumeratingItDoesNot()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);

        var wrapper = new CategorySet<int>((ISet<int>)set);
        var created = CategorySet.Create<int>(set);
        var enumerated = new CategorySet<int>((IEnumerable<int>)set);

        Assert.True(wrapper.IsOrdered);
        Assert.True(created.IsOrdered);
        Assert.False(enumerated.IsOrdered);

        _ = set.Add(70);

        Assert.Equal(3, wrapper.IndexOf(70));
        Assert.Equal(70, created[3]);
        Assert.DoesNotContain(70, (IReadOnlySet<int>)enumerated);
    }

    [Fact]
    public void TheNonGenericInterfaces_SayWhetherTheSetIsOrdered()
    {
        IReadOnlyCategorySet ordered = CategorySet.CreateOrdered(1, 2);
        IReadOnlyCategorySet unordered = new CategorySet<int>([1, 2]);
        ICategorySet mutable = CategorySet.CreateOrdered(1, 2);
        IReadOnlyCategorySet readOnly = ReadOnlyCategorySet.CreateOrdered(1, 2);

        Assert.True(ordered.IsOrdered);
        Assert.False(unordered.IsOrdered);
        Assert.True(mutable.IsOrdered);
        Assert.True(readOnly.IsOrdered);
    }

    [Fact]
    public void AnotherImplementation_IsUnorderedUnlessItSaysOtherwise()
    {
        IReadOnlyCategorySet<int> unordered = new ListedCategories<int>([50, 10, 90]);

        Assert.False(unordered.IsOrdered);
        _ = Assert.Throws<InvalidOperationException>(() => unordered[0]);
        _ = Assert.Throws<InvalidOperationException>(() => unordered.IndexOf(50));
        _ = Assert.Throws<InvalidOperationException>(() => unordered.Compare(50, 10));
    }

    [Fact]
    public void AReadOnlyViewOfAnotherOrderedImplementation_KeepsItsOrder()
    {
        IReadOnlySet<int> source = new OrderedListedCategories<int>([50, 10, 90]);
        var view = ReadOnlyCategorySet.Create(source);
        var viewOfView = ReadOnlyCategorySet.Create(view, EqualityComparer<int>.Default);

        foreach (var set in new[] { view, viewOfView })
        {
            Assert.True(set.IsOrdered);
            Assert.Equal([50, 10, 90], set);
            Assert.Equal(50, set[0]);
            Assert.Equal(1, set.IndexOf(10));
            Assert.Equal(-1, set.IndexOf(30));
            Assert.True(set.Compare(50, 90) < 0);
            Assert.True(set.Copy().IsOrdered);
            Assert.Equal([50, 10, 90], set.ToCategorySet());
            Assert.Equal(2, set.ToCategorySet().IndexOf(90));
        }

        int[] values = [10, 90, 10, 50];
        var series = new ReadOnlySeries<int>(values, "clarity", view);

        Assert.True(series.IsOrdinal);
        Assert.Equal(10, series.CategoryMedian());
        Assert.Equal([1, 2, 1, 0], series.CategoryCodes().Select(code => (int)code));
        Assert.Equal(
            "{\"name\":\"clarity\",\"cat\":{\"d\":\"int32\",\"l\":3,\"ord\":true,\"v\":[50,10,90]},"
            + "\"vec\":{\"d\":\"int32\",\"l\":4,\"v\":[10,90,10,50]}}",
            JsonSerializer.Serialize(series));
    }

    [Fact]
    public void AReadOnlyViewOfAnotherUnorderedImplementation_HasNoOrder()
    {
        var view = ReadOnlyCategorySet.Create(new ListedCategories<int>([50, 10, 90]));

        Assert.False(view.IsOrdered);
        _ = Assert.Throws<InvalidOperationException>(() => view.IndexOf(50));
        _ = Assert.Throws<InvalidOperationException>(() => view[0]);
        Assert.False(view.Copy().IsOrdered);
    }

    [Fact]
    public void AMutableSetOverAnotherOrderedImplementation_KeepsItsOrder()
    {
        var source = new OrderedListSet([50, 10, 90]);
        var set = new CategorySet<int>((ISet<int>)source);
        var created = CategorySet.Create<int>(source);

        Assert.True(set.IsOrdered);
        Assert.True(created.IsOrdered);
        Assert.Equal([50, 10, 90], set);
        Assert.Equal(90, set[2]);
        Assert.Equal(1, set.IndexOf(10));
        Assert.True(set.Compare(10, 90) < 0);

        // The storage is the other set's, so a change through one shows in the other.
        Assert.True(set.Add(70));
        Assert.Equal(3, source.IndexOf(70));
        Assert.Equal(3, set.IndexOf(70));
        Assert.Equal(3, created.IndexOf(70));
        Assert.True(set.AsReadOnly().IsOrdered);
        Assert.Equal(3, set.AsReadOnly().IndexOf(70));
        Assert.Equal(70, new CategorySet<int>((ISet<int>)set)[3]);

        var copy = set.Copy();
        Assert.True(set.Remove(50));
        Assert.Equal(0, set.IndexOf(10));
        Assert.True(copy.IsOrdered);
        Assert.Equal([50, 10, 90, 70], copy);

        var series = Series.Create([10, 90, 10], "clarity", set);
        Assert.True(series.IsOrdinal);
        Assert.Equal(10, series.CategoryMedian());
        Assert.Equal([0, 1, 0], series.CategoryCodes().Select(code => (int)code));
    }

    [Fact]
    public void AMutableSetOverAnUnorderedSet_HasNoOrder()
    {
        var set = new CategorySet<int>((ISet<int>)new SortedSet<int> { 50, 10, 90 });

        Assert.False(set.IsOrdered);
        _ = Assert.Throws<InvalidOperationException>(() => set.IndexOf(50));
        Assert.False(set.AsReadOnly().IsOrdered);
    }

    [Fact]
    public void Compare_NeedsAnOrder_EvenIfAnotherImplementationGivesPositionsWithoutOne()
    {
        IReadOnlyCategorySet<int> set = new PositionsWithoutAnOrder([50, 10, 90]);

        Assert.False(set.IsOrdered);
        Assert.Equal(1, set.IndexOf(10));
        _ = Assert.Throws<InvalidOperationException>(() => set.Compare(50, 10));
    }

    [Fact]
    public void ACopyOfAnotherOrderedImplementation_NeedsDistinctCategoriesThatAreNotMissing()
    {
        ReadOnlyCategorySet<string>[] sets =
        [
            ReadOnlyCategorySet.Create(new OrderedListedCategories<string>(["low", "high", "low"])),
            ReadOnlyCategorySet.Create(new OrderedListedCategories<string>(["low", null!])),
        ];

        foreach (var set in sets)
        {
            _ = Assert.Throws<InvalidOperationException>(set.Copy);
            _ = Assert.Throws<InvalidOperationException>(set.ToCategorySet);
        }
    }

    [Fact]
    public void AnotherOrderedImplementation_GetsPositionsFromTheOrderItListsItsCategories()
    {
        IReadOnlyCategorySet<int> ordered = new OrderedListedCategories<int>([50, 10, 90]);

        Assert.True(ordered.IsOrdered);
        Assert.Equal(50, ordered[0]);
        Assert.Equal(90, ordered[2]);
        Assert.Equal(1, ordered.IndexOf(10));
        Assert.Equal(-1, ordered.IndexOf(30));
        Assert.True(ordered.Compare(50, 10) < 0);
        Assert.True(ordered.Compare(90, 10) > 0);
        Assert.Equal(0, ordered.Compare(10, 10));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ordered[3]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ordered[-1]);
        _ = Assert.Throws<ArgumentException>(() => ordered.Compare(30, 10));

        var series = new SeriesWithItsOwnCategories([10, 90, 10, 50], ordered);
        Assert.Equal([1, 2, 1, 0], series.CategoryCodes().Select(code => (int)code));
        Assert.Equal([1, 2, 1], series.CategoryCounts());
        Assert.Equal(10, series.CategoryMedian());
        Assert.True(((IReadOnlySeries)series).IsOrdinal);

        IReadOnlySeries nominal = new SeriesWithItsOwnCategories([10], new ListedCategories<int>([10]));
        IReadOnlySeries empty = new SeriesWithItsOwnCategories([], new OrderedListedCategories<int>([]));
        Assert.False(nominal.IsOrdinal);
        Assert.False(empty.IsOrdinal);
    }

    // The members equal a hash set's, and the order is the old order followed by what was added,
    // in the order in which the other collection first lists it.
    private static void AssertOperation(int[] mine, int[] other, Action<ISet<int>, IEnumerable<int>> operation)
    {
        var expected = new HashSet<int>(mine);
        operation(expected, other);

        var set = new CategorySet<int>(mine, ordered: true);
        operation(set, other);

        int[] kept = [.. mine.Where(expected.Contains)];
        int[] added = [.. other.Distinct().Where(value => expected.Contains(value) && !mine.Contains(value))];
        int[] wanted = [.. kept, .. added];

        Assert.Equal(wanted, set);
        Assert.Equal(wanted.Length, set.Count);

        for (var i = 0; i < wanted.Length; i++)
        {
            Assert.Equal(i, set.IndexOf(wanted[i]));
            Assert.Equal(wanted[i], set[i]);
        }
    }

    /// <summary>
    /// A category set from outside the library, which uses the interface's own members. It does not say whether
    /// it is ordered.
    /// </summary>
    private class ListedCategories<T>(T[] categories) : IReadOnlyCategorySet<T>
        where T : IEquatable<T>
    {
        private readonly HashSet<T> _set = [.. categories];

        public bool IsEmpty => categories.Length == 0;

        public int Count => categories.Length;

        public bool Contains(T item)
        {
            return _set.Contains(item);
        }

        public IEnumerator<T> GetEnumerator()
        {
            return ((IEnumerable<T>)categories).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool IsProperSubsetOf(IEnumerable<T> other)
        {
            return _set.IsProperSubsetOf(other);
        }

        public bool IsProperSupersetOf(IEnumerable<T> other)
        {
            return _set.IsProperSupersetOf(other);
        }

        public bool IsSubsetOf(IEnumerable<T> other)
        {
            return _set.IsSubsetOf(other);
        }

        public bool IsSupersetOf(IEnumerable<T> other)
        {
            return _set.IsSupersetOf(other);
        }

        public bool Overlaps(IEnumerable<T> other)
        {
            return _set.Overlaps(other);
        }

        public bool SetEquals(IEnumerable<T> other)
        {
            return _set.SetEquals(other);
        }
    }

    /// <summary>The same set, which says that it lists its categories from lowest to highest.</summary>
    private sealed class OrderedListedCategories<T>(T[] categories)
        : ListedCategories<T>(categories), IReadOnlyCategorySet<T>
        where T : IEquatable<T>
    {
        bool IReadOnlyCategorySet.IsOrdered => true;
    }

    /// <summary>A set that gives positions and does not say that it is ordered.</summary>
    private sealed class PositionsWithoutAnOrder(int[] categories)
        : ListedCategories<int>(categories), IReadOnlyCategorySet<int>
    {
        private readonly int[] _categories = categories;

        int IReadOnlyCategorySet<int>.IndexOf(int category)
        {
            return Array.IndexOf(_categories, category);
        }
    }

    /// <summary>A mutable ordered set from outside the library, which keeps its categories in a list.</summary>
    private sealed class OrderedListSet(List<int> items) : ISet<int>, IReadOnlyCategorySet<int>
    {
        public bool IsEmpty => items.Count == 0;

        public bool IsOrdered => true;

        public int Count => items.Count;

        public bool IsReadOnly => false;

        public int this[int index] => items[index];

        public int IndexOf(int category)
        {
            return items.IndexOf(category);
        }

        public bool Add(int item)
        {
            if (items.Contains(item))
            {
                return false;
            }

            items.Add(item);
            return true;
        }

        void ICollection<int>.Add(int item)
        {
            _ = Add(item);
        }

        public bool Remove(int item)
        {
            return items.Remove(item);
        }

        public void Clear()
        {
            items.Clear();
        }

        public bool Contains(int item)
        {
            return items.Contains(item);
        }

        public void CopyTo(int[] array, int arrayIndex)
        {
            items.CopyTo(array, arrayIndex);
        }

        public IEnumerator<int> GetEnumerator()
        {
            return items.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public void UnionWith(IEnumerable<int> other)
        {
            foreach (var item in other.ToArray())
            {
                _ = Add(item);
            }
        }

        public void ExceptWith(IEnumerable<int> other)
        {
            foreach (var item in other.ToArray())
            {
                _ = Remove(item);
            }
        }

        public void IntersectWith(IEnumerable<int> other)
        {
            var keep = new HashSet<int>(other);
            _ = items.RemoveAll(item => !keep.Contains(item));
        }

        public void SymmetricExceptWith(IEnumerable<int> other)
        {
            foreach (var item in new HashSet<int>(other))
            {
                if (!Remove(item))
                {
                    _ = Add(item);
                }
            }
        }

        public bool IsProperSubsetOf(IEnumerable<int> other)
        {
            return new HashSet<int>(items).IsProperSubsetOf(other);
        }

        public bool IsProperSupersetOf(IEnumerable<int> other)
        {
            return new HashSet<int>(items).IsProperSupersetOf(other);
        }

        public bool IsSubsetOf(IEnumerable<int> other)
        {
            return new HashSet<int>(items).IsSubsetOf(other);
        }

        public bool IsSupersetOf(IEnumerable<int> other)
        {
            return new HashSet<int>(items).IsSupersetOf(other);
        }

        public bool Overlaps(IEnumerable<int> other)
        {
            return new HashSet<int>(items).Overlaps(other);
        }

        public bool SetEquals(IEnumerable<int> other)
        {
            return new HashSet<int>(items).SetEquals(other);
        }
    }

    /// <summary>A series from outside the library, which uses the interface's own members.</summary>
    private sealed class SeriesWithItsOwnCategories(int[] values, IReadOnlyCategorySet<int> categories)
        : IReadOnlySeries<int>
    {
        public string? Name => "outside";

        public int Length => values.Length;

        public int Count => values.Length;

        public bool IsCategorical => !categories.IsEmpty;

        public bool IsNumeric => true;

        public SeriesDataType DataType => SeriesDataType.Int32;

        public bool IsEmpty => values.Length == 0;

        public bool IsNullable => false;

        public Type ItemType => typeof(int);

        public IReadOnlyCategorySet Categories => categories;

        public bool HasValueLabels => false;

        public IReadOnlyValueLabelCollection<int> ValueLabels => throw new NotSupportedException();

        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => throw new NotSupportedException();

        public int this[int index] => values[index];

        public ReadOnlySpan<int> AsReadOnlySpan()
        {
            return values;
        }

        public SeriesValue GetValue(int index)
        {
            throw new NotSupportedException();
        }

        public IReadOnlySeries<int> Slice(int start, int length)
        {
            throw new NotSupportedException();
        }

        public bool Equals(IReadOnlySeries<int>? other)
        {
            return ReferenceEquals(this, other);
        }

        public IEnumerator<int> GetEnumerator()
        {
            return ((IEnumerable<int>)values).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
