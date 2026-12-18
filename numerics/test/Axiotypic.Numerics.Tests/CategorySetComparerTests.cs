// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public sealed class CategorySetComparerTests
{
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

    private sealed class CustomSet<T>(IEqualityComparer<T> comparer)
        : HashSet<T>(comparer), ICategorySetComparerProvider<T>;

    private sealed class Stages() : HashSet<string>(StringComparer.OrdinalIgnoreCase),
        IReadOnlyCategorySet<string>, ICategorySetComparerProvider<string>
    {
        public bool IsEmpty => Count == 0;
        public bool IsOrdered => true;
    }
}
