// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;

namespace Axiotypic.Numerics;

public sealed class CategorySetComparerTests
{
    [Fact]
    public void HiddenComparer_CountsDistinctCategoriesThatDefaultEqualityMerges()
    {
        var source = new HashSet<double>([0.0, -0.0, 1.0], new TotalOrderIeee754Comparer<double>());
        var view = new System.Collections.ObjectModel.ReadOnlySet<double>(source);
        var categories = ReadOnlyCategorySet.Create(view);
        var series = new ReadOnlySeries<double>([0.0, -0.0, -0.0, 1.0, 1.0, 1.0], categories: categories);

        Assert.Equal([1, 2, 3], series.CategoryCounts());
        Assert.Equal([0, 2, 0], series.Slice(1, 2).CategoryCounts());
    }

    [Fact]
    public void OrderedStatistics_NeverRankMissingElementsEvenIfTheyCompareEqualToACategory()
    {
        var categories = CategorySet.Create(new NumericStages(ZeroForMissing) { 0.0, 1.0 }, ZeroForMissing);
        var series = Series.Create([double.NaN, 1.0, 0.0], categories: categories);

        foreach (var sample in new[] { series, series.AsReadOnly().ToSeries() })
        {
            Assert.True(sample.CategoryCodes()[0].IsNa);
            Assert.Equal([1, 1], sample.CategoryCounts());
            Assert.True(double.IsNaN(sample.CategoryMedian()));
            Assert.Equal(-1, sample.Categories.IndexOf(double.NaN));
            _ = Assert.Throws<ArgumentException>(() => sample.Categories.Compare(double.NaN, 0.0));
        }
    }

    [Fact]
    public void MissingObservations_DoNotNeedToBeComparableToOrderedCategories()
    {
        var comparer = EqualityComparer<double>.Create((x, y) => x == y,
            x => double.IsNaN(x) ? throw new ArgumentException("Missing value") : x.GetHashCode());
        var categories = CategorySet.Create(new NumericStages(comparer) { 2.0 }, comparer);
        var series = Series.Create([2.0, double.NaN], categories: categories);
        series[0] = double.NaN;

        Assert.Equal([0], series.CategoryCounts());
        Assert.True(series.AsReadOnly().ToSeries().CategoryCodes()[0].IsNa);
    }

    [Fact]
    public void UnorderedCounts_RequireAnExplicitMissingCategoryEvenWhenZeroComparesEqual()
    {
        var set = new HashSet<double>(ZeroForMissing) { 0.0, 1.0 };
        var series = Series.Create([double.NaN, 1.0, 0.0], categories: CategorySet.Create(set));
        Assert.Equal([1, 1], series.CategoryCounts());

        var listed = new HashSet<double>(ZeroForMissing) { double.NaN, 1.0 };
        var withMissing = Series.Create([double.NaN, 1.0], categories: CategorySet.Create(listed));
        Assert.Equal([1, 1], withMissing.CategoryCounts());
    }

    private static readonly IEqualityComparer<double> ZeroForMissing = EqualityComparer<double>.Create(
        (x, y) => Normalize(x) == Normalize(y), x => Normalize(x).GetHashCode());

    private static double Normalize(double x) => double.IsNaN(x) ? 0.0 : x;

    private sealed class NumericStages(IEqualityComparer<double> comparer) : HashSet<double>(comparer), IReadOnlyCategorySet<double>
    {
        public bool IsEmpty => Count == 0;
        public bool IsOrdered => true;
    }

    [Fact]
    public void EmptySeries_RetainTheComparerAcrossViewsAndCopies()
    {
        var categories = CategorySet.Create(new ThirdPartySet(), StringComparer.OrdinalIgnoreCase);
        var series = Series.Create(Array.Empty<string>(), categories: categories);
        var view = series.AsReadOnly();
        var mutable = series.Slice(0, 0, copy: true);
        var converted = view.ToSeries();
        var readOnlyCopy = view.Slice(0, 0, copy: true);

        Assert.False(view.IsCategorical);
        Assert.Same(categories, series.WithName("x").WithValueLabels(null).Categories);
        Assert.Same(view.Categories, view.WithName("y").WithValueLabels(null).Categories);
        Assert.True(categories.Add("source"));
        Assert.True(view.Categories.Contains("SOURCE"));
        foreach (var copy in new[] { mutable, converted, readOnlyCopy.ToSeries() })
        {
            Assert.False(copy.IsCategorical);
            Assert.True(copy.Categories.Add("first"));
            Assert.False(copy.Categories.Add("FIRST"));
            Assert.Single(copy.Categories);
        }
    }

    [Fact]
    public void EmptyOrderedSet_KeepsItsOrderWhenTheSeriesContainsOnlyMissingValues()
    {
        var categories = CategorySet.CreateOrdered<double>();
        var series = Series.Create([double.NaN], categories: categories);
        var copy = series.AsReadOnly().ToSeries();

        Assert.False(copy.IsCategorical);
        Assert.True(copy.Categories.IsOrdered);
        Assert.True(copy.Categories.Add(2));
        Assert.True(copy.IsOrdinal);
        Assert.Empty(categories);
    }

    [Fact]
    public void ClearedCategories_DoNotBecomeANewConstraintOnExistingValues()
    {
        var categories = CategorySet.Create(new CustomSet<string>(StringComparer.OrdinalIgnoreCase) { "low" });
        var series = Series.Create(["LOW"], categories: categories);
        categories.Clear();

        var copy = series.WithName("x").Slice(0, 1, copy: true).AsReadOnly().ToSeries();
        Assert.False(copy.IsCategorical);
        Assert.True(copy.Categories.Add("low"));
        Assert.False(copy.Categories.Add("LOW"));

        _ = Assert.Throws<NumericsArgumentException>(() => series.WithCategories(categories));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(["LOW"], categories: categories));
    }

    [Fact]
    public void EmptyFrameworkSets_KeepTheirMembershipAndSortRules()
    {
        var hash = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sorted = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var view = ReadOnlyCategorySet.Create(hash);
        var copy = view.ToCategorySet();
        var sortedCopy = ReadOnlyCategorySet.Create(CategorySet.Create(sorted)).ToCategorySet();

        Assert.True(hash.Add("source"));
        Assert.True(view.Contains("SOURCE"));
        Assert.True(copy.Add("first"));
        Assert.False(copy.Add("FIRST"));
        sortedCopy.UnionWith(["z", "a", "A"]);
        Assert.Equal(["a", "z"], sortedCopy);
    }

    [Fact]
    public void WithoutAnOptIn_UnrecognizedSetsStillCopyWithDefaultEquality()
    {
        var source = new ThirdPartySet { "low", "high" };
        var set = new CategorySet<string>(source);
        var copy = set.Copy();

        Assert.True(set.SetEquals(["LOW", "HIGH"]));
        Assert.True(copy.Add("LOW"));
        Assert.Equal(2, source.Count);
    }

    [Fact]
    public void ReadOnlyFrameworkView_CanCarryTheBackingSetsComparer()
    {
        var source = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "low", "high" };
        var view = new System.Collections.ObjectModel.ReadOnlySet<string>(source);
        var levels = ReadOnlyCategorySet.Create(view, source.Comparer);
        var copy = levels.ToCategorySet();
        source.Clear();

        Assert.False(copy.Add("LOW"));
        Assert.Empty(levels);
    }

    [Fact]
    public void SuppliedComparer_KeepsThirdPartySetsLiveAndCopiesIndependent()
    {
        var source = new ThirdPartySet();
        var categories = CategorySet.Create(source, StringComparer.OrdinalIgnoreCase);
        var wrapped = ReadOnlyCategorySet.Create(categories);
        var view = ReadOnlyCategorySet.Create(source, StringComparer.OrdinalIgnoreCase);
        var emptyCopy = view.ToCategorySet();
        Assert.True(emptyCopy.Add("new"));
        Assert.False(emptyCopy.Add("NEW"));

        source.UnionWith(["low", "high"]);
        var series = Series.Create(["LOW", "Low", "High"], categories: categories);
        var copy = series.Slice(0, 3, copy: true);
        var readOnlyCopy = new ReadOnlySeries<string>(series.ToArray(), categories: view).ToSeries();
        var nested = wrapped.Copy().ToCategorySet();
        source.Clear();

        Assert.Empty(view);
        Assert.Empty(wrapped);
        Assert.Equal([2, 1], copy.CategoryCounts());
        Assert.Equal([2, 1], readOnlyCopy.CategoryCounts());
        Assert.False(nested.Add("LOW"));
        Assert.True(nested.Remove("HIGH"));
        Assert.Equal(2, copy.Categories.Count);
    }

    [Fact]
    public void SuppliedComparer_AppliesToOrderedCopiesAndCounts()
    {
        var source = new ThirdPartyStages { "low", "high" };
        var set = CategorySet.Create(source, StringComparer.OrdinalIgnoreCase);
        var series = Series.Create(["HIGH", "Low", "High"], categories: set);
        Assert.Equal([1, 2], series.CategoryCounts());
        Assert.Equal([1, 0, 1], series.CategoryCodes().Select(code => (int)code));
        var copy = ReadOnlyCategorySet.Create(source, StringComparer.OrdinalIgnoreCase).Copy();
        source.Clear();

        Assert.True(copy.IsOrdered);
        Assert.Equal(1, copy.IndexOf("HIGH"));
        Assert.Equal(0, copy.Compare("Low", "LOW"));
    }

    [Fact]
    public void ExplicitFactories_RejectNullArguments()
    {
        var source = new ThirdPartySet();
        _ = Assert.Throws<ArgumentNullException>("set", () => CategorySet.Create<string>(null!, StringComparer.Ordinal));
        _ = Assert.Throws<ArgumentNullException>("set", () => ReadOnlyCategorySet.Create<string>(null!, StringComparer.Ordinal));
        _ = Assert.Throws<ArgumentNullException>("comparer", () => CategorySet.Create(source, null!));
        _ = Assert.Throws<ArgumentNullException>("comparer", () => ReadOnlyCategorySet.Create(source, null!));
    }

    [Fact]
    public void Copy_RejectsAComparerThatWouldSilentlyMergeCategories()
    {
        var source = new HashSet<string>(StringComparer.Ordinal) { "A", "a" };
        var set = CategorySet.Create(source, StringComparer.OrdinalIgnoreCase);
        _ = Assert.Throws<InvalidOperationException>(() => set.Copy());
        _ = Assert.Throws<InvalidOperationException>(() => set.AsReadOnly().ToCategorySet());
    }

    [Fact]
    public void CustomMembership_SurvivesNestedViewsAndSeriesCopies()
    {
        var source = new CustomSet<string>(StringComparer.OrdinalIgnoreCase) { "low", "high" };
        var categories = new CategorySet<string>(CategorySet.Create(source));
        var series = Series.Create(["LOW", "low", "High"], categories: categories);
        var view = series.AsReadOnly();
        var mutable = series.Slice(0, 3, copy: true);
        var readOnly = view.Slice(0, 3, copy: true);
        var converted = view.ToSeries();
        var independent = ReadOnlyCategorySet.Create(source).Copy().ToCategorySet();

        source.Clear();

        Assert.Empty(categories);
        Assert.Equal([2, 1], mutable.CategoryCounts());
        Assert.Equal([2, 1], readOnly.CategoryCounts());
        Assert.Equal([2, 1], converted.CategoryCounts());
        mutable[0] = "lOw";
        _ = Assert.Throws<NumericsArgumentException>(() => mutable[0] = "unknown");
        Assert.False(independent.Add("LoW"));
        Assert.True(independent.Add("other"));
        Assert.False(independent.Add("OTHER"));
        Assert.Equal(2, converted.Categories.Count);
    }

    [Fact]
    public void CustomMembership_CanDistinguishCategoriesThatDefaultEqualityMerges()
    {
        var source = new CustomSet<double>(new TotalOrderIeee754Comparer<double>()) { 0.0, -0.0 };
        var series = Series.Create([0.0, -0.0, -0.0], categories: CategorySet.Create(source));

        Assert.Equal([1, 2], series.CategoryCounts());
        Assert.Equal([1, 2], series.AsReadOnly().ToSeries().CategoryCounts());
        Assert.Equal(2, series.Categories.Copy().Count);
    }

    [Fact]
    public void AnOpaqueSet_IsComparedFirstWithTheCategoriesThatDefaultEqualityMatches()
    {
        // Default equality merges the zeros, so the zero that the set does not list is looked up in the set, once.
        double[] categories = [.. Enumerable.Range(1, 50), 0.0];
        var source = new OpaqueSet<double>(categories, EqualityComparer<double>.Default);
        var series = new ReadOnlySeries<double>([0.0, -0.0, -0.0, 7.0], categories: ReadOnlyCategorySet.Create(source));

        var counts = series.CategoryCounts();

        Assert.Equal(3, counts[^1]);
        Assert.Equal(1, counts[6]);
        Assert.Equal(1, source.Comparisons);
    }

    [Fact]
    public void HiddenComparer_DecidesAboutLabelsThatDefaultEqualityMerges()
    {
        var noon = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        AssertTwoGroups(noon, noon.ToOffset(TimeSpan.FromHours(1)), noon.AddHours(1), time => time.Hour);
        AssertTwoGroups<NaValue<DateTimeOffset>>(
            noon, noon.ToOffset(TimeSpan.FromHours(1)), noon.AddHours(1), time => time.Value.Hour);

        var local = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
        var utc = DateTime.SpecifyKind(local, DateTimeKind.Utc);
        AssertTwoGroups(local, utc, utc.AddDays(1), time => (int)time.Kind);
        AssertTwoGroups<NaValue<DateTime>>(local, utc, utc.AddDays(1), time => (int)time.Value.Kind);

        AssertTwoGroups(1m, 1.0m, 2.0m, number => number.Scale);

        AssertTwoGroups(0.0, -0.0, -1.0, number => double.IsNegative(number) ? 1 : 0);
        AssertTwoGroups(0f, -0f, -1f, number => float.IsNegative(number) ? 1 : 0);
        AssertTwoGroups(Half.Zero, Half.NegativeZero, Half.NegativeOne, number => Half.IsNegative(number) ? 1 : 0);
        AssertTwoGroups<NaFloat<double>>(0.0, -0.0, -1.0, number => double.IsNegative((double)number) ? 1 : 0);
        AssertTwoGroups<NaFloat<float>>(0f, -0f, -1f, number => float.IsNegative((float)number) ? 1 : 0);
        AssertTwoGroups<NaFloat<Half>>(
            Half.Zero, Half.NegativeZero, Half.NegativeOne, number => Half.IsNegative((Half)number) ? 1 : 0);

        // The set lists the first label. It puts the second, which default equality merges with the first, in the
        // category of the third.
        static void AssertTwoGroups<T>(T first, T second, T third, Func<T, int> getGroup)
            where T : IEquatable<T>
        {
            Assert.Equal(first, second);
            var comparer = EqualityComparer<T>.Create((x, y) => getGroup(x!) == getGroup(y!), getGroup);
            var source = new OpaqueSet<T>([first, third], comparer);
            var groups = new ReadOnlySeries<T>(
                [first, second, first, second], categories: ReadOnlyCategorySet.Create(source));

            Assert.Equal([2, 2], groups.CategoryCounts());
            Assert.Equal(1.0, groups.CorrelationRatio(Series.Create([1.0, 2.0, 1.0, 2.0])));
        }
    }

    [Fact]
    public void EmptyCopies_KeepExplicitComparersThroughTheReadOnlyFactory()
    {
        var original = CategorySet.Create(new ThirdPartySet(), StringComparer.OrdinalIgnoreCase);
        var mutable = original.Copy().AsReadOnly().Copy().ToCategorySet();
        var view = ReadOnlyCategorySet.Create(mutable);
        var copy = view.ToCategorySet();

        Assert.True(copy.Add("first"));
        Assert.False(copy.Add("FIRST"));
        Assert.True(mutable.Add("second"));
        Assert.Single(view);
        Assert.Single(copy);
    }

    [Fact]
    public void EmptyCustomSet_KeepsItsComparerForFutureInsertions()
    {
        var source = new CustomSet<string>(StringComparer.OrdinalIgnoreCase);
        var view = ReadOnlyCategorySet.Create(source);
        var copy = view.ToCategorySet();

        Assert.True(copy.Add("first"));
        Assert.False(copy.Add("FIRST"));
        Assert.Empty(source);
    }

    [Fact]
    public void OrderedCopies_UseTheComparerForPositionsAndSetOperations()
    {
        var source = new Stages { "low", "medium", "high" };
        var series = Series.Create(["HIGH", "Low", "medium"], categories: CategorySet.Create(source));
        Assert.Equal([2, 0, 1], series.CategoryCodes().Select(code => (int)code));

        var copy = series.AsReadOnly().Slice(0, 3, copy: true).ToSeries();
        source.Clear();

        Assert.Equal([2, 0, 1], copy.CategoryCodes().Select(code => (int)code));
        Assert.Equal([1, 1, 1], copy.CategoryCounts());
        var categories = copy.Categories.Copy();
        Assert.True(categories.IsOrdered);
        Assert.Equal(0, categories.Compare("MEDIUM", "medium"));
        Assert.False(categories.Add("LOW"));
        Assert.True(categories.SetEquals(["low", "LOW", "MEDIUM", "High"]));
        Assert.True(categories.IsSubsetOf(["Low", "Medium", "High"]));
        Assert.True(categories.IsProperSubsetOf(["Low", "Medium", "High", "extra"]));
        Assert.True(categories.IsProperSupersetOf(["LOW", "low", "High"]));
        categories.IntersectWith(["HIGH", "LOW"]);
        Assert.Equal(["low", "high"], categories);
        categories.SymmetricExceptWith(["low", "LOW", "extra", "EXTRA"]);
        Assert.Equal(["high", "extra"], categories);
        Assert.Equal(1, categories.IndexOf("ExTrA"));
    }

    private class ThirdPartySet() : HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private sealed class ThirdPartyStages : ThirdPartySet, IReadOnlyCategorySet<string>
    {
        public bool IsEmpty => Count == 0;
        public bool IsOrdered => true;
    }

    private sealed class CustomSet<T>(IEqualityComparer<T> comparer)
        : HashSet<T>(comparer), ICategorySetComparerProvider<T>;

    /// <summary>A set that does not say how it compares its values, and counts the comparisons with it.</summary>
    private sealed class OpaqueSet<T>(IEnumerable<T> values, IEqualityComparer<T> comparer) : IReadOnlySet<T>
    {
        private readonly HashSet<T> _values = new(values, comparer);

        public int Comparisons { get; private set; }

        public int Count => _values.Count;

        public bool Contains(T item) => _values.Contains(item);

        public bool SetEquals(IEnumerable<T> other)
        {
            Comparisons++;
            return _values.SetEquals(other);
        }

        public bool IsProperSubsetOf(IEnumerable<T> other) => _values.IsProperSubsetOf(other);

        public bool IsProperSupersetOf(IEnumerable<T> other) => _values.IsProperSupersetOf(other);

        public bool IsSubsetOf(IEnumerable<T> other) => _values.IsSubsetOf(other);

        public bool IsSupersetOf(IEnumerable<T> other) => _values.IsSupersetOf(other);

        public bool Overlaps(IEnumerable<T> other) => _values.Overlaps(other);

        public IEnumerator<T> GetEnumerator() => _values.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Stages() : HashSet<string>(StringComparer.OrdinalIgnoreCase),
        IReadOnlyCategorySet<string>, ICategorySetComparerProvider<string>
    {
        public bool IsEmpty => Count == 0;
        public bool IsOrdered => true;
    }
}
