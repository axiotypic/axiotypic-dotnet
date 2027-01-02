// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

public sealed class OrdinalSeriesTests
{
    private static readonly string[] s_stageOrder = ["not_yet", "emerging", "achieved"];

    private static CategorySet<string> Stages => CategorySet.CreateOrdered("not_yet", "emerging", "achieved");

    // Speech clarity codes. A larger code is not a higher category here: the order is 50, 10, 90.
    private static CategorySet<int> Codes => CategorySet.CreateOrdered(50, 10, 90);

    [Fact]
    public void ASeriesWithOrderedCategories_IsOrdinal()
    {
        var ordinal = Series.Create(["emerging", "achieved"], "stage", Stages);
        var nominal = Series.Create(["emerging", "achieved"], "stage", [.. s_stageOrder]);
        var plain = Series.Create(["emerging", "achieved"], "stage");

        Assert.True(ordinal.IsCategorical);
        Assert.True(ordinal.IsOrdinal);
        Assert.True(((IReadOnlySeries)ordinal).IsOrdinal);
        Assert.True(ordinal.AsReadOnly().IsOrdinal);
        Assert.True(((IReadOnlySeries)ordinal.AsReadOnly()).IsOrdinal);
        Assert.True(((Series)ordinal).IsOrdinal);
        Assert.True(((ReadOnlySeries)ordinal.AsReadOnly()).IsOrdinal);

        Assert.True(nominal.IsCategorical);
        Assert.False(nominal.IsOrdinal);
        Assert.False(nominal.AsReadOnly().IsOrdinal);
        Assert.False(((IReadOnlySeries)nominal).IsOrdinal);

        Assert.False(plain.IsOrdinal);
        Assert.False(plain.AsReadOnly().IsOrdinal);
        Assert.False(((IReadOnlySeries)plain).IsOrdinal);
    }

    [Fact]
    public void AnOrderedSetWithNoCategories_DoesNotMakeASeriesOrdinal()
    {
        var series = Series.Create(Array.Empty<string>(), "stage", new CategorySet<string>([], ordered: true));

        Assert.True(series.Categories.IsOrdered);
        Assert.False(series.IsCategorical);
        Assert.False(series.IsOrdinal);
        Assert.False(series.AsReadOnly().IsOrdinal);

        var readOnly = new ReadOnlySeries<string>(
            ReadOnlyMemory<string>.Empty, "stage", ReadOnlyCategorySet.CreateOrdered<string>());

        Assert.True(readOnly.Categories.IsOrdered);
        Assert.False(readOnly.IsCategorical);
        Assert.False(readOnly.IsOrdinal);
        Assert.False(((IReadOnlySeries)readOnly).IsOrdinal);

        // With no categories there is nothing to count or to rank, whatever the set says about order.
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCodes());
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCounts());
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryMedian());
        _ = Assert.Throws<NumericsArgumentException>(() => readOnly.CategoryCodes());
        _ = Assert.Throws<NumericsArgumentException>(() => readOnly.CategoryCounts());
    }

    [Fact]
    public void TheOrder_SurvivesViewsSlicesAndCopies()
    {
        var series = Series.Create([10, 90, 50, 10], "clarity", Codes);

        Assert.True(series.AsReadOnly().Categories.IsOrdered);
        Assert.Equal([50, 10, 90], series.AsReadOnly().Categories);
        Assert.True(series.Slice(1).IsOrdinal);
        Assert.True(series.Slice(1, 2).IsOrdinal);
        Assert.True(series.WithName("renamed").IsOrdinal);
        Assert.True(series.AsReadOnly().Slice(1).IsOrdinal);
        Assert.True(series.AsReadOnly().Slice(1, 2).IsOrdinal);
        Assert.True(series.AsReadOnly().WithName("renamed").IsOrdinal);

        var copy = series.SliceWithCopiedMetadata(1, 2);
        var readOnlyCopy = series.AsReadOnly().SliceWithCopiedMetadata(1, 2);
        var mutable = series.AsReadOnly().ToSeries();

        // The copies have their own category sets, so a change to the source's set does not reach them.
        _ = series.Categories.Add(70);

        Assert.Equal([50, 10, 90], copy.Categories);
        Assert.Equal(2, copy.Categories.IndexOf(90));
        Assert.True(copy.IsOrdinal);
        Assert.Equal([50, 10, 90], readOnlyCopy.Categories);
        Assert.True(readOnlyCopy.IsOrdinal);
        Assert.Equal([50, 10, 90], mutable.Categories);
        Assert.True(mutable.IsOrdinal);
        Assert.Equal([2, 0], copy.CategoryCodes().Select(code => (int)code));
        Assert.Equal([50, 10, 90, 70], series.AsReadOnly().Categories);
    }

    [Fact]
    public void AnUnorderedSet_StaysUnorderedThroughCopies()
    {
        var series = Series.Create([10, 90, 50, 10], "clarity", [50, 10, 90]);

        Assert.False(series.SliceWithCopiedMetadata(1, 2).IsOrdinal);
        Assert.False(series.AsReadOnly().SliceWithCopiedMetadata(1, 2).IsOrdinal);
        Assert.False(series.AsReadOnly().ToSeries().IsOrdinal);
        Assert.True(series.SliceWithCopiedMetadata(1, 2).Categories.SetEquals([50, 10, 90]));
    }

    [Fact]
    public void WithCategories_ChangesWhetherASeriesIsOrdinal()
    {
        var series = Series.Create([10, 90, 50], "clarity");

        Assert.True(series.WithCategories(Codes).IsOrdinal);
        Assert.False(series.WithCategories([50, 10, 90]).IsOrdinal);
        Assert.False(series.WithCategories(Codes).WithCategories(null).IsOrdinal);
        Assert.True(series.AsReadOnly().WithCategories(ReadOnlyCategorySet.CreateOrdered(50, 10, 90)).IsOrdinal);
    }

    [Fact]
    public void AMissingValue_IsAllowedInACategoricalSeries()
    {
        NaInt<int>[] codes = [10, NaInt<int>.Na, 90];
        NaValue<string>[] stages = ["emerging", NaValue<string>.Na];
        NaFloat<double>[] scores = [1.0, NaFloat<double>.Na];

        // Ordered and unordered sets, neither of which lists the missing value.
        var ordered = Series.Create(codes, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));
        var unordered = Series.Create(codes, "clarity", [50, 10, 90]);
        var text = Series.Create(stages, "stage", CategorySet.CreateOrdered<NaValue<string>>("emerging"));
        var real = Series.Create(scores, "score", CategorySet.CreateOrdered<NaFloat<double>>(1.0, 2.0));
        var plainReal = Series.Create([1.0, double.NaN], "score", CategorySet.CreateOrdered(1.0, 2.0));
        var plainSingle = Series.Create([1.0f, float.NaN], "score", CategorySet.CreateOrdered(1.0f, 2.0f));
        var plainHalf = Series.Create([(Half)1.0f, Half.NaN], "score", CategorySet.CreateOrdered((Half)1.0f));
        var readOnly = new ReadOnlySeries<NaInt<int>>(
            codes, "clarity", ReadOnlyCategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));

        Assert.True(ordered[1].IsNa);
        Assert.True(unordered[1].IsNa);
        Assert.True(text[1].IsNa);
        Assert.True(real[1].IsNa);
        Assert.True(double.IsNaN(plainReal[1]));
        Assert.True(float.IsNaN(plainSingle[1]));
        Assert.True(Half.IsNaN(plainHalf[1]));
        Assert.True(readOnly[1].IsNa);

        // The indexer allows it too.
        ordered[0] = NaInt<int>.Na;
        unordered[2] = NaInt<int>.Na;
        plainReal[0] = double.NaN;
        Assert.True(ordered[0].IsNa);
        Assert.True(unordered[2].IsNa);
        Assert.True(double.IsNaN(plainReal[0]));
    }

    [Fact]
    public void AValueThatIsNeitherACategoryNorMissing_IsStillRefused()
    {
        NaInt<int>[] codes = [10, 30];

        _ = Assert.Throws<NumericsArgumentException>(
            () => Series.Create(codes, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90)));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(codes, "clarity", [50, 10, 90]));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create([10, 30], "clarity", Codes));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(["unknown"], "stage", Stages));
        _ = Assert.Throws<NumericsArgumentException>(
            () => Series.Create([1.0, 3.0], "score", CategorySet.CreateOrdered(1.0)));
        _ = Assert.Throws<NumericsArgumentException>(
            () => new ReadOnlySeries<int>([10, 30], "clarity", ReadOnlyCategorySet.CreateOrdered(50, 10, 90)));

        var series = Series.Create([10, 90], "clarity", Codes);
        _ = Assert.Throws<NumericsArgumentException>(() => series[0] = 30);
        Assert.Equal(10, series[0]);

        // A string series has no missing value, so null is not one.
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(["emerging", null!], "stage", Stages));
    }

    [Fact]
    public void CategoryCodes_GivesThePositionOfEachElementsCategory()
    {
        var clarity = Series.Create([10, 90, 50, 10, 10], "clarity", Codes);
        var stages = Series.Create(["achieved", "not_yet", "emerging", "achieved"], "stage", Stages);

        var clarityCodes = clarity.CategoryCodes();
        var stageCodes = stages.AsReadOnly().CategoryCodes();

        Assert.Equal([1, 2, 0, 1, 1], clarityCodes.Select(code => (int)code));
        Assert.Equal([2, 0, 1, 2], stageCodes.Select(code => (int)code));
        Assert.Equal("clarity", clarityCodes.Name);
        Assert.Equal("stage", stageCodes.Name);
        Assert.False(clarityCodes.IsCategorical);
    }

    [Fact]
    public void CategoryCodes_GivesNaForAMissingElement()
    {
        NaInt<int>[] values = [10, NaInt<int>.Na, 90, NaInt<int>.Na];
        var series = Series.Create(values, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));

        var codes = series.CategoryCodes();

        Assert.Equal([false, true, false, true], codes.Select(code => code.IsNa));
        Assert.Equal(1, (int)codes[0]);
        Assert.Equal(2, (int)codes[2]);
    }

    [Fact]
    public void TheStatistics_NeedOrderedCategories()
    {
        var nominal = Series.Create([10, 90, 50], "clarity", [50, 10, 90]);
        var plain = Series.Create([10, 90, 50], "clarity");

        foreach (var series in new[] { nominal, plain })
        {
            _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCodes());
            _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryMin());
            _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryMax());
            _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryMedian());
            _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryQuantile(0.5));
            _ = Assert.Throws<NumericsArgumentException>(() => series.AsReadOnly().CategoryCodes());
        }

        _ = Assert.Throws<NumericsArgumentException>(() => plain.CategoryCounts());
        _ = Assert.Throws<NumericsArgumentException>(() => plain.Slice(0, 0).CategoryCounts());
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryCodes<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryCounts<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryMin<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryMax<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryMedian<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryQuantile<int>(null!, 0.5));
    }

    [Fact]
    public void CategoryCounts_CountsEachCategoryInTheSetsOrder()
    {
        var clarity = Series.Create([10, 90, 10, 10, 90], "clarity", CategorySet.CreateOrdered(50, 10, 90, 70));
        var stages = Series.Create(["achieved", "not_yet", "achieved"], "stage", Stages);

        // A category that no element has is counted as zero.
        Assert.Equal([0, 3, 2, 0], clarity.CategoryCounts());
        Assert.Equal([1, 0, 2], stages.AsReadOnly().CategoryCounts());
        Assert.Equal([0, 0, 0, 0], clarity.Slice(0, 0).CategoryCounts());
    }

    [Fact]
    public void CategoryCounts_CountsUnorderedCategoriesInTheOrderTheSetListsThem()
    {
        CategorySet<string> colors = ["red", "green", "blue"];
        var series = Series.Create(["blue", "red", "blue", "blue"], "color", colors);
        string[] listed = [.. colors];

        var counts = series.CategoryCounts();

        Assert.Equal(3, counts.Length);
        Assert.Equal(1, counts[Array.IndexOf(listed, "red")]);
        Assert.Equal(0, counts[Array.IndexOf(listed, "green")]);
        Assert.Equal(3, counts[Array.IndexOf(listed, "blue")]);
        Assert.Equal(counts, series.AsReadOnly().CategoryCounts());
    }

    [Fact]
    public void SortedCategoryCopies_PreserveMembershipAndIterationOrder()
    {
        var sorted = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "low", "high" };
        var categories = CategorySet.Create(sorted);
        var series = Series.Create(["LOW", "low", "High"], "level", categories);

        var copy = series.SliceWithCopiedMetadata(0, 3);
        var readOnlyCopy = series.AsReadOnly().SliceWithCopiedMetadata(0, 3);
        var mutable = series.AsReadOnly().ToSeries();
        sorted.Clear();

        Assert.False(copy.IsOrdinal);
        Assert.Equal([1, 2], copy.CategoryCounts());
        Assert.Equal([1, 2], readOnlyCopy.CategoryCounts());
        Assert.Equal([1, 2], mutable.CategoryCounts());
        Assert.True(copy.Categories.Add("first"));
        Assert.Equal(["first", "high", "low"], copy.Categories);
    }

    [Fact]
    public void SortedCategoryCounts_CanDistinguishTheTwoZeros()
    {
        var sorted = new SortedSet<double>(new TotalOrderIeee754Comparer<double>()) { 0.0, -0.0 };
        var series = Series.Create([0.0, -0.0, -0.0], categories: CategorySet.Create(sorted));

        Assert.Equal([2, 1], series.CategoryCounts());
        Assert.Equal([2, 1], series.AsReadOnly().ToSeries().CategoryCounts());
    }

    [Fact]
    public void ImmutableCategoryCopies_KeepTheirComparers()
    {
        var hash = ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "low", "high");
        var sorted = ImmutableSortedSet.Create(StringComparer.OrdinalIgnoreCase, "low", "high");

        Assert.True(ReadOnlyCategorySet.Create(hash).Copy().SetEquals(["LOW", "HIGH"]));
        Assert.False(ReadOnlyCategorySet.Create(sorted).ToCategorySet().Add("LOW"));
    }

    [Fact]
    public void CategoryCounts_RespectTheMembershipRulesOfADerivedHashSet()
    {
        var categories = CategorySet.Create(new CaseInsensitiveSet { "low", "high" });
        var series = Series.Create(["low", "LOW", "High"], categories: categories);

        Assert.Equal([2, 1], series.CategoryCounts());
    }

    private sealed class CaseInsensitiveSet : HashSet<string>, ISet<string>
    {
        bool ICollection<string>.Contains(string item) => this.Contains(item, StringComparer.OrdinalIgnoreCase);

        bool ISet<string>.SetEquals(IEnumerable<string> other)
            => new HashSet<string>(this, StringComparer.OrdinalIgnoreCase).SetEquals(other);
    }

    [Fact]
    public void CopiesAndViews_KeepTheWrappedHashSetsComparer()
    {
        var set = new HashSet<string>(["low", "high"], StringComparer.OrdinalIgnoreCase);
        var categories = CategorySet.Create((ISet<string>)set);
        var series = Series.Create(["LOW", "low", "High"], "level", new CategorySet<string>(categories));
        var view = series.AsReadOnly();
        var copy = series.SliceWithCopiedMetadata(0, 3);
        var readOnlyCopy = view.SliceWithCopiedMetadata(0, 3);
        var mutable = view.ToSeries();
        var wrapped = ReadOnlyCategorySet.Create((IReadOnlySet<string>)set).Copy();

        set.Clear();

        Assert.Equal([2, 1], copy.CategoryCounts());
        Assert.Equal([2, 1], readOnlyCopy.CategoryCounts());
        Assert.Equal([2, 1], mutable.CategoryCounts());
        Assert.True(wrapped.Contains("LOW"));
    }

    [Fact]
    public void CategoryCounts_UsesTheSetsComparerEvenWhenDefaultEqualityMergesCategories()
    {
        var categories = new HashSet<double>([0.0, -0.0], new TotalOrderIeee754Comparer<double>());
        var series = Series.Create([0.0, -0.0, -0.0], categories: CategorySet.Create((ISet<double>)categories));

        Assert.Equal([1, 2], series.CategoryCounts());
        Assert.Equal([1, 2], series.AsReadOnly().ToSeries().CategoryCounts());
    }

    [Fact]
    public void CategoryCounts_FollowsTheSetsOwnEquality()
    {
        // The set takes "LOW" and "low" as one category, so the series accepts both and so must the counts.
        var categories = new CategorySet<string>(
            (ISet<string>)new HashSet<string>(["low", "mid", "high"], StringComparer.OrdinalIgnoreCase));
        string[] listed = [.. categories];
        string[] values = ["LOW", "high", "Low", "low", "HIGH", "LOW"];

        var series = Series.Create(values, "level", categories);
        var counts = series.CategoryCounts();

        Assert.Equal(4, counts[Array.IndexOf(listed, "low")]);
        Assert.Equal(0, counts[Array.IndexOf(listed, "mid")]);
        Assert.Equal(2, counts[Array.IndexOf(listed, "high")]);
        Assert.Equal(counts, series.AsReadOnly().CategoryCounts());
        Assert.Equal(counts, new ReadOnlySeries<string>(values, "level", categories.AsReadOnly()).CategoryCounts());

        // A value that the set does not take is still reported.
        values[1] = "higher";
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCounts());
    }

    [Fact]
    public void CategoryCounts_FollowsTheSetsOwnEquality_WithMissingElements()
    {
        NaValue<string>[] values = ["LOW", NaValue<string>.Na, "low", "High"];
        var categories = new CategorySet<NaValue<string>>(
            (ISet<NaValue<string>>)new HashSet<NaValue<string>>(["low", "high"], new IgnoreCase()));
        NaValue<string>[] listed = [.. categories];

        var counts = Series.Create(values, "level", categories).CategoryCounts();

        Assert.Equal(2, counts[Array.IndexOf(listed, "low")]);
        Assert.Equal(1, counts[Array.IndexOf(listed, "high")]);
    }

    [Fact]
    public void CategoryCounts_LeavesOutMissingElements()
    {
        NaInt<int>[] values = [10, NaInt<int>.Na, 90, NaInt<int>.Na, 10];

        var ordered = Series.Create(values, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));
        var unordered = Series.Create(values, "clarity", [10, 90]);

        Assert.Equal([0, 2, 1], ordered.CategoryCounts());
        Assert.Equal(3, unordered.CategoryCounts().Sum());
    }

    [Fact]
    public void CategoryCounts_CountsAMissingValueThatAnUnorderedSetLists()
    {
        NaInt<int>[] values = [10, NaInt<int>.Na, NaInt<int>.Na];
        CategorySet<NaInt<int>> categories = [10, NaInt<int>.Na];
        NaInt<int>[] listed = [.. categories];

        var counts = Series.Create(values, "clarity", categories).CategoryCounts();

        Assert.Equal(1, counts[Array.FindIndex(listed, category => !category.IsNa)]);
        Assert.Equal(2, counts[Array.FindIndex(listed, category => category.IsNa)]);
    }

    [Fact]
    public void TheMedian_IsACategoryAndNotAnAverageOfCodes()
    {
        // Half the answers are 10 and half are 50. The numeric median of the codes is 30, which is
        // not a category.
        var series = Series.Create([10, 50, 50, 10], "clarity", CategorySet.CreateOrdered(10, 50, 90));

        Assert.Equal(30.0, series.Median<int, double>());
        Assert.Equal(10, series.CategoryMedian());
    }

    [Fact]
    public void TheStatistics_FollowTheOrderOfTheSetAndNotOfTheValues()
    {
        // In the order 50, 10, 90 the sorted sample is 50, 10, 10, 10, 90, 90.
        var series = Series.Create([10, 90, 50, 10, 10, 90], "clarity", Codes);

        Assert.Equal(50, series.CategoryMin());
        Assert.Equal(90, series.CategoryMax());
        Assert.Equal(10, series.CategoryMedian());
        Assert.Equal(50, series.CategoryQuantile(0.0));
        Assert.Equal(50, series.CategoryQuantile(1.0 / 6.0));
        Assert.Equal(10, series.CategoryQuantile(0.2));
        Assert.Equal(10, series.CategoryQuantile(4.0 / 6.0));
        Assert.Equal(90, series.CategoryQuantile(0.7));
        Assert.Equal(90, series.CategoryQuantile(1.0));

        // The numeric statistics see the codes as numbers.
        Assert.Equal(10, series.Min());
    }

    [Fact]
    public void TheStatistics_WorkForTextCategories()
    {
        var series = Series.Create(
            ["achieved", "emerging", "not_yet", "emerging", "achieved", "emerging", "emerging"], "stage", Stages);

        Assert.Equal("not_yet", series.CategoryMin());
        Assert.Equal("achieved", series.CategoryMax());
        Assert.Equal("emerging", series.CategoryMedian());
        Assert.Equal("emerging", series.AsReadOnly().CategoryMedian());
        Assert.Equal("achieved", series.CategoryQuantile(0.75));
        Assert.Equal("not_yet", series.CategoryQuantile(0.1));
    }

    [Fact]
    public void TheMinimumAndMaximum_AreCategoriesThatOccur()
    {
        var series = Series.Create(["emerging", "emerging"], "stage", Stages);

        Assert.Equal("emerging", series.CategoryMin());
        Assert.Equal("emerging", series.CategoryMax());
        Assert.Equal("emerging", series.CategoryQuantile(0.0));
    }

    [Fact]
    public void AnEvenSample_TakesTheLowerMiddleCategory()
    {
        var series = Series.Create(["not_yet", "achieved"], "stage", Stages);
        var four = Series.Create(["achieved", "not_yet", "emerging", "achieved"], "stage", Stages);

        Assert.Equal("not_yet", series.CategoryMedian());
        Assert.Equal("emerging", four.CategoryMedian());
    }

    [Fact]
    public void AMissingElement_MakesTheStatisticsMissing()
    {
        NaInt<int>[] values = [10, NaInt<int>.Na, 90];
        NaValue<string>[] stages = ["achieved", NaValue<string>.Na];

        var clarity = Series.Create(values, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));
        var stage = Series.Create(
            stages, "stage", CategorySet.CreateOrdered<NaValue<string>>("not_yet", "emerging", "achieved"));
        var real = Series.Create([1.0, double.NaN, 2.0], "score", CategorySet.CreateOrdered(2.0, 1.0));

        Assert.True(clarity.CategoryMin().IsNa);
        Assert.True(clarity.CategoryMax().IsNa);
        Assert.True(clarity.CategoryMedian().IsNa);
        Assert.True(clarity.CategoryQuantile(0.25).IsNa);
        Assert.True(clarity.AsReadOnly().CategoryMedian().IsNa);
        Assert.True(stage.CategoryMedian().IsNa);
        Assert.True(double.IsNaN(real.CategoryMedian()));

        // Without the missing element the same statistics have values.
        Assert.Equal(10, (int)clarity.Slice(0, 1).CategoryMedian());
        Assert.Equal(2.0, real.Slice(2, 1).CategoryMin());
    }

    [Fact]
    public void AnEmptySeries_HasNoStatistics()
    {
        var series = Series.Create(Array.Empty<int>(), "clarity", Codes);

        _ = Assert.Throws<EmptySequenceException>(() => series.CategoryMin());
        _ = Assert.Throws<EmptySequenceException>(() => series.CategoryMax());
        _ = Assert.Throws<EmptySequenceException>(() => series.CategoryMedian());
        _ = Assert.Throws<EmptySequenceException>(() => series.CategoryQuantile(0.5));
        Assert.True(series.CategoryCodes().IsEmpty);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AProbabilityOutsideZeroToOne_IsRefused(double probability)
    {
        var series = Series.Create([10, 90], "clarity", Codes);
        var empty = Series.Create(Array.Empty<int>(), "clarity", Codes);

        Assert.Equal(
            "probability",
            Assert.Throws<ArgumentOutOfRangeException>(() => series.CategoryQuantile(probability)).ParamName);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => empty.CategoryQuantile(probability));
    }

    [Fact]
    public void AnElementChangedFromOutside_IsReported()
    {
        int[] storage = [10, 90, 50];
        var series = new Series<int>(storage, "clarity", Codes);

        // The series shares the array, so this write is not checked.
        storage[1] = 30;

        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCodes());
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryCounts());
        _ = Assert.Throws<NumericsArgumentException>(() => series.CategoryMedian());

        storage[1] = 90;
        var nominal = new Series<int>(storage, "clarity", [50, 10, 90]);
        Assert.Equal(3, nominal.CategoryCounts().Sum());
        storage[1] = 30;
        _ = Assert.Throws<NumericsArgumentException>(() => nominal.CategoryCounts());
    }

    [Fact]
    public void RecodingTheCategoriesInTheSameOrder_GivesTheSameAnswers()
    {
        int[] numeric = [50, 10, 90, 70, 30];
        string[] text = ["e", "a", "d", "b", "c"];
        double[] probabilities = [0.0, 0.1, 0.2, 0.25, 1.0 / 3.0, 0.5, 2.0 / 3.0, 0.75, 0.9, 1.0];

        for (var trial = 0; trial < 300; trial++)
        {
            var size = 2 + (trial % 4);
            var positions = GeneratedSamples.CreateChoices(trial, 1 + (trial % 39), size);

            var asNumbers = Series.Create(
                [.. positions.Select(p => numeric[p])], "x", new CategorySet<int>(numeric[..size], ordered: true));
            var asText = Series.Create(
                [.. positions.Select(p => text[p])], "x", new CategorySet<string>(text[..size], ordered: true));

            Assert.Equal(positions, asNumbers.CategoryCodes().Select(code => (int)code));
            Assert.Equal(positions, asText.CategoryCodes().Select(code => (int)code));
            Assert.Equal(asNumbers.CategoryCounts(), asText.CategoryCounts());
            Assert.Equal(positions.Min(), Array.IndexOf(text, asText.CategoryMin()));
            Assert.Equal(positions.Max(), Array.IndexOf(numeric, asNumbers.CategoryMax()));
            Assert.Equal(
                Array.IndexOf(numeric, asNumbers.CategoryMedian()), Array.IndexOf(text, asText.CategoryMedian()));

            foreach (var probability in probabilities)
            {
                Assert.Equal(
                    Array.IndexOf(numeric, asNumbers.CategoryQuantile(probability)),
                    Array.IndexOf(text, asText.CategoryQuantile(probability)));
            }
        }
    }

    [Fact]
    public void TheQuantile_IsTheInvertedCdfQuantileOfThePositions()
    {
        string[] order = ["a", "b", "c", "d", "e", "f"];

        for (var trial = 0; trial < 400; trial++)
        {
            var count = 1 + (trial % 29);
            var positions = GeneratedSamples.CreateChoices(trial, count, order.Length);
            double[] asDoubles = [.. positions.Select(p => (double)p)];
            var series = Series.Create(
                [.. positions.Select(p => order[p])], "x", new CategorySet<string>(order, ordered: true));

            // Every probability that lands exactly on an element, and some between them.
            var probabilities = Enumerable.Range(0, count + 1).Select(k => (double)k / count)
                .Concat([0.05, 0.37, 0.5, 0.63, 0.95, trial * 0.6180339887 % 1.0]);

            foreach (var probability in probabilities)
            {
                var expected = Stats.Quantile<double>(asDoubles, probability, QuantileMethod.InvertedCdf);
                Assert.Equal(order[(int)expected], series.CategoryQuantile(probability));
            }

            Assert.Equal(order[positions.Min()], series.CategoryMin());
            Assert.Equal(order[positions.Max()], series.CategoryMax());
            Assert.Equal(series.CategoryQuantile(0.5), series.CategoryMedian());
        }
    }

    [Fact]
    public void TheCounts_AddUpAndMatchTheCodes()
    {
        string[] order = ["a", "b", "c", "d"];

        for (var trial = 0; trial < 200; trial++)
        {
            // A choice of 4 stands for a missing value.
            NaValue<string>[] values = [.. GeneratedSamples.CreateChoices(trial, trial % 50, 5).Select(
                choice => choice == 4 ? NaValue<string>.Na : (NaValue<string>)order[choice])];
            var series = Series.Create(
                values, "x", new CategorySet<NaValue<string>>(order.Select(c => (NaValue<string>)c), ordered: true));

            var counts = series.CategoryCounts();
            var codes = series.CategoryCodes();

            Assert.Equal(values.Count(value => !value.IsNa), counts.Sum());

            for (var i = 0; i < order.Length; i++)
            {
                Assert.Equal(codes.Count(code => !code.IsNa && (int)code == i), counts[i]);
            }
        }
    }

    private sealed class IgnoreCase : IEqualityComparer<NaValue<string>>
    {
        public bool Equals(NaValue<string> x, NaValue<string> y)
        {
            return x.IsNa || y.IsNa
                ? x.IsNa && y.IsNa
                : StringComparer.OrdinalIgnoreCase.Equals(x.Value, y.Value);
        }

        public int GetHashCode(NaValue<string> obj)
        {
            return obj.IsNa ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Value);
        }
    }
}
