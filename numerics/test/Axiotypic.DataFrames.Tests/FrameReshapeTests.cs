// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FrameReshapeTests
{
    private static ColumnRef<int> Id => Col.Named<int>("id");
    private static ColumnRef<string> Name => Col.Named<string>("measure");
    private static ColumnRef<double> Value => Col.Named<double>("value");

    [Fact]
    public void MessagesEscapeAndShortenNamesFromTheData()
    {
        // A message shows 64 characters: these two and 62 of the others.
        var name = "a\n" + new string('x', 5_000);
        var shown = "'a\\u000a" + new string('x', 62) + "...'";
        var key = Col.Named<int>(name);
        var text = Col.Named<string>(name);
        var one = DataFrame.Create(Series.Create([1], name));
        var twice = DataFrame.Create(Series.Create([1, 1], name));
        var numbered = DataFrame.Create(Series.Create([1], "id"), Series.Create([1], name));
        var pivot = DataFrame.Create(Series.Create([1, 1], "id"), Series.Create([name, name], "measure"), Series.Create([1d, 2], "value"));
        var ordered = DataFrame.Create(Series.Create([1], name, CategorySet.CreateOrdered(1, 2)));
        var reordered = DataFrame.Create(Series.Create([1], name, CategorySet.CreateOrdered(2, 1)));
        var labeled = DataFrame.Create(Series.Create([1], name, CategorySet.CreateOrdered(1, 2)));
        ((Series<int>)labeled[0]).ValueLabels.Add(1, "first");
        var ignoresCase = DataFrame.Create(Series.Create(["b"], name,
            CategorySet.Create(new HashSet<string>(["b"], StringComparer.OrdinalIgnoreCase))));
        var exact = DataFrame.Create(Series.Create(["b"], name, CategorySet.Create(["b"])));
        Action[] failures =
        [
            () => one.AppendRows(DataFrame.Create(Series.Create([1], "id"))),
            () => one.AppendRows(DataFrame.Create(Series.Create([1d], name))),
            () => ordered.AppendRows(reordered),
            () => ordered.AppendRows(labeled),
            () => ignoresCase.Join(exact, text, text, JoinKind.Inner, JoinRelationship.OneToOne, 1),
            () => numbered.Join(numbered, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, 1),
            () => one.Join(twice, key, key, JoinKind.Inner, JoinRelationship.OneToOne, 2),
            () => twice.Join(one, key, key, JoinKind.Inner, JoinRelationship.OneToOne, 2),
            () => DataFrame.Create(Series.Create([2], "id")).Join(numbered, Id, Id, JoinKind.Left, JoinRelationship.OneToOne, 1),
            () => numbered.PivotLonger(name, "value", Id),
            () => numbered.PivotLonger("measure", name, Id),
            () => pivot.PivotWider(Name, Value, 9),
            () => pivot.RenameColumn(0, name).PivotWider(Name, Value, 9),
        ];
        for (var i = 0; i < failures.Length; i++)
        {
            var message = Record.Exception(failures[i])?.Message;
            Assert.True(message?.Contains(shown, StringComparison.Ordinal), $"Failure {i}: {message}");
        }
    }

    [Fact]
    public void AppendingAlignsColumnsByNameAndKeepsTheSelectedOrderAndCopiesMetadata()
    {
        var codes = Series.Create([1, 2], "id", CategorySet.CreateOrdered(2, 1, 3));
        codes.ValueLabels.Add(1, "first");
        codes.ValueLabels.Add(2, "second");
        var other = Series.Create([1], "id", CategorySet.CreateOrdered(2, 1, 3));
        other.ValueLabels.Add(2, "second");
        other.ValueLabels.Add(1, "first");
        var first = DataFrame.Create(codes, Series.Create([10d, 20], "value"));
        var second = DataFrame.Create(Series.Create([double.NaN], "value"), other);
        var result = second.AppendRows(first.TakeRows([1, 0, 1]));
        other[0] = 2;
        other.ValueLabels.Clear();

        Assert.Equal(["value", "id"], result.Select(c => c.Name));
        Assert.Equal([double.NaN, 20, 10, 20], result.Column(Value).ToArray());
        var ids = Assert.IsType<ReadOnlySeries<int>>(result[1]);
        Assert.Equal([1, 2, 1, 2], ids.ToArray());
        Assert.Equal("first", ids.ValueLabels[1]);
        Assert.Equal([2, 1, 3], ids.Categories.ToArray());
        Assert.True(ids.Categories.IsOrdered);
        Assert.Equal(4, result.SliceRows(0, 0).AppendRows(result).RowCount);
    }

    [Fact]
    public void AppendingRequiresExactNamesTypesAndMetadataEvenForEmptyColumns()
    {
        var id = Series.Create<int>([], "id", CategorySet.CreateOrdered(1, 2));
        var frame = DataFrame.Create(id);
        Assert.Throws<ArgumentException>(() => frame.AppendRows(ReadOnlyDataFrame.Empty));
        Assert.Throws<ArgumentException>(() => frame.AppendRows(DataFrame.Create(Series.Create<int>([], "ID"))));
        Assert.Throws<ArgumentException>(() => frame.AppendRows(DataFrame.Create(Series.Create<long>([], "id"))));
        Assert.Throws<ArgumentException>(() => frame.AppendRows(DataFrame.Create(Series.Create<int>([], "id", CategorySet.CreateOrdered(2, 1)))));
        Assert.Throws<ArgumentException>(() => frame.AppendRows(DataFrame.Create(Series.Create<int>([], "id", CategorySet.CreateOrdered(1, 3)))));
        var matching = frame.Snapshot();
        id.ValueLabels.Add(1, "one");
        Assert.Throws<ArgumentException>(() => frame.AppendRows(matching));
        var labeled = frame.Snapshot();
        id.ValueLabels.Clear();
        id.ValueLabels.Add(1, "different");
        Assert.Throws<ArgumentException>(() => frame.AppendRows(labeled));
    }

    [Fact]
    public void UnorderedCategoriesCanDifferInEnumerationOrderButMustUseTheSameComparer()
    {
        static ReadOnlyDataFrame Sites(string[] levels, StringComparer comparer) =>
            [ReadOnlySeries.Create(["A"], "site", ReadOnlyCategorySet.Create(new HashSet<string>(levels, comparer)))];

        var first = Sites(["A", "B"], StringComparer.Ordinal);
        var reordered = Sites(["B", "A"], StringComparer.Ordinal);
        Assert.Equal(2, first.AppendRows(reordered).RowCount);
        Assert.Throws<ArgumentException>(() => first.AppendRows(Sites(["A", "C"], StringComparer.Ordinal)));
        Assert.Throws<ArgumentException>(() => first.AppendRows(Sites(["A", "B"], StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public void AppendingCannotLoseAnExplicitMissingCategoryEvenIfItComparesEqualToZero()
    {
        var comparer = EqualityComparer<double>.Create(
            (x, y) => Normalize(x) == Normalize(y), x => Normalize(x).GetHashCode());
        DataFrame WithLevel(double level) =>
            [Series.Create([double.NaN], "value", CategorySet.Create(new HashSet<double>([level], comparer)))];

        var zero = WithLevel(0);
        var missing = WithLevel(double.NaN);
        Assert.Equal([2], missing.AppendRows(missing).Column(Value).CategoryCounts());
        Assert.Equal([0], zero.AppendRows(zero).Column(Value).CategoryCounts());
        Assert.Throws<ArgumentException>("second", () => zero.AppendRows(missing));
        Assert.Throws<ArgumentException>("second", () => missing.AppendRows(zero));

        static double Normalize(double value) => double.IsNaN(value) ? 0 : value;
    }

    [Fact]
    public void ALongWideLongRoundTripPreservesUniqueObservationsInFirstAppearanceOrder()
    {
        ReadOnlyDataFrame source =
        [
            ReadOnlySeries.Create([2, 1, 2, 1, 2, 2], "id"),
            ReadOnlySeries.Create(["A", "A", "A", "A", "B", "B"], "site"),
            ReadOnlySeries.Create(["after", "before", "before", "after", "before", "after"], "measure"),
            ReadOnlySeries.Create([6d, 5, double.NaN, 7, 2, 4], "value"),
        ];
        var wide = source.PivotWider(Name, Value, maxColumns: 4, maxCells: 12);
        Assert.Equal(["id", "site", "after", "before"], wide.Select(c => c.Name));
        Assert.Equal([2, 1, 2], wide.Column(Id).ToArray());
        Assert.Equal(["A", "A", "B"], wide.Column<string>("site").ToArray());
        Assert.Equal([6d, 7, 4], wide.Column<double>("after").ToArray());
        Assert.Equal([double.NaN, 5, 2], wide.Column<double>("before").ToArray());

        var again = wide.PivotLonger("measure", "value", Col.Named<double>("before"), Col.Named<double>("after"));
        Assert.Equal([2, 2, 1, 1, 2, 2], again.Column(Id).ToArray());
        Assert.Equal(["A", "A", "A", "A", "B", "B"], again.Column<string>("site").ToArray());
        Assert.Equal(["before", "after", "before", "after", "before", "after"], again.Column(Name).ToArray());
        Assert.Equal([double.NaN, 6, 5, 7, 2, 4], again.Column(Value).ToArray());
    }

    [Fact]
    public void RepeatedCellsNeedAnExplicitFoldAndAnObservedMissingValueCounts()
    {
        var source = Observations([2, 1, 2, 2], ["a", "a", "a", "a"], [8, double.NaN, 3, 1]);
        Assert.Throws<ArgumentException>(() => source.PivotWider(Name, Value, 2));
        var result = source.PivotWider(Name, Value, 2, (a, b) => a - b);
        Assert.Equal([4d, double.NaN], result.Column<double>("a").ToArray());
        var missing = Observations([1, 1], ["a", "a"], [double.NaN, 3]);
        Assert.Throws<ArgumentException>(() => missing.PivotWider(Name, Value, 2));
        Assert.True(double.IsNaN(missing.PivotWider(Name, Value, 2, (x, y) => x + y).Column<double>("a")[0]));
        Assert.Throws<ArithmeticException>(() => missing.PivotWider(Name, Value, 2, (_, _) => throw new ArithmeticException()));
    }

    [Fact]
    public void CombiningObservationsCannotHideAnUndeclaredCategory()
    {
        int[] codes = [1, 2, 1];
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["a", "a", "a"], "measure"),
            ReadOnlySeries.Create(codes, "value", ReadOnlyCategorySet.CreateOrdered(1, 2)),
        ];
        codes[2] = 3; // The read-only series shares this array. Keeping the first code would hide the bad input.
        var calls = 0;
        var error = Assert.Throws<ArgumentException>("frame", () =>
            frame.PivotWider(Name, Col.Named<int>("value"), 1, (first, _) =>
            {
                calls++;
                return first;
            }));
        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CombiningCategoriesAllowsMissingInputsAndChecksTheResult()
    {
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["a", "a"], "measure"),
            ReadOnlySeries.Create([double.NaN, 2d], "value", ReadOnlyCategorySet.CreateOrdered(1d, 2d)),
        ];
        var result = frame.PivotWider(Name, Value, 1, (x, y) => double.IsNaN(x) ? y : x);
        Assert.Equal(2d, result.Column<double>("a")[0]);
        Assert.Throws<NumericsArgumentException>(() => frame.PivotWider(Name, Value, 1, (_, _) => 3d));
    }

    [Fact]
    public void CheckWidthAndCellCountBeforeCombiningAnyValues()
    {
        var data = Observations([1, 1, 2], ["a", "a", "b"], [1, 2, 3]);
        Assert.Throws<InvalidOperationException>(() => data.PivotWider(Name, Value, 2, Fail));
        Assert.Throws<InvalidOperationException>(() => data.PivotWider(Name, Value, 3, Fail, maxCells: 5));
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns", () => data.PivotWider(Name, Value, -1));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => data.PivotWider(Name, Value, 3, maxCells: -1));

        static double Fail(double a, double b) => throw new ArithmeticException();
    }

    [Fact]
    public void OnlyIncompleteGridsNeedAMissingRepresentation()
    {
        var sparse = Observations([1, 2], ["a", "b"], [0d, 1]);
        var wide = sparse.PivotWider(Name, Value, 3);
        Assert.Equal([0d, double.NaN], wide.Column<double>("a").ToArray());
        Assert.Equal([double.NaN, 1], wide.Column<double>("b").ToArray());
        var integers = sparse.WithColumn(ReadOnlySeries.Create([0, 1], "value"));
        var key = Col.Named<int>("value");
        Assert.Throws<ArgumentException>("valuesFrom", () => integers.PivotWider(Name, key, 3));
        var one = integers.DropColumns(Id).PivotWider(Name, key, 2);
        Assert.Equal(1, one.RowCount);
        Assert.Equal(0, one.Column<int>("a")[0]);
        Assert.Equal(1, one.Column<int>("b")[0]);
        var empty = integers.SliceRows(0, 0).PivotWider(Name, key, 1);
        Assert.Equal("id", Assert.Single(empty).Name);
        Assert.Empty(empty.PivotLonger("metric", "reading", Id).Column<int>("reading"));
    }

    [Fact]
    public void BothDirectionsPreserveValueLabelsAndUnusedCategories()
    {
        var values = Series.Create([1, 2], "value", CategorySet.CreateOrdered(2, 3, 1));
        values.ValueLabels.Add(1, "one");
        var data = DataFrame.Create(Series.Create(["x", "y"], "measure"), values);
        var wide = data.PivotWider(Name, Col.Named<int>("value"), 2);
        var x = Assert.IsType<ReadOnlySeries<int>>(wide[0]);
        var y = Assert.IsType<ReadOnlySeries<int>>(wide[1]);
        Assert.Same(x.Categories, y.Categories);
        Assert.Same(x.ValueLabels, y.ValueLabels);
        values.ValueLabels.Clear();
        var longer = wide.PivotLonger("measure", "value", Col.Named<int>("x"), Col.Named<int>("y"));
        var value = Assert.IsType<ReadOnlySeries<int>>(longer[1]);
        Assert.Equal([2, 3, 1], value.Categories.ToArray());
        Assert.Equal("one", value.ValueLabels[1]);
        var incompatible = wide.WithColumn(ReadOnlySeries.Create([1], "x"));
        Assert.Throws<ArgumentException>(() => incompatible.PivotLonger("measure", "value", Col.Named<int>("x"), Col.Named<int>("y")));
    }

    [Fact]
    public void NameAliasesUseTheirCategoryRulesAndKeepTheFirstSpelling()
    {
        var measures = Series.Create(["X", "x"], "measure", CategorySet.Create(new HashSet<string>(["X"], StringComparer.OrdinalIgnoreCase)));
        var frame = DataFrame.Create(Series.Create([1, 2], "id"), measures, Series.Create([2d, 3], "value"));
        var wide = frame.PivotWider(Name, Value, 2);
        Assert.Equal([2d, 3], wide.Column<double>("X").ToArray());
    }

    [Fact]
    public void RejectAmbiguousNamesAndRepeatedSelections()
    {
        var frame = Observations([1], ["id"], [1]);
        Assert.Throws<ArgumentException>(() => frame.PivotWider(Name, Value, 2));
        Assert.Throws<ArgumentException>(() => Observations([1], [" "], [1]).PivotWider(Name, Value, 2));
        Assert.Throws<ArgumentException>(() => frame.PivotLonger("id", "reading", Value));
        Assert.Throws<ArgumentException>(() => frame.PivotLonger("metric", "metric", Value));
        Assert.Throws<ArgumentException>(() => frame.PivotLonger("metric", "reading", Value, Value));
        Assert.Throws<ArgumentException>(() => frame.PivotLonger<double>("metric", "reading"));
        Assert.Throws<ArgumentException>(() => frame.PivotWider(Name, Name, 3));
    }

    private static ReadOnlyDataFrame Observations(int[] ids, string[] measures, double[] values) =>
        [ReadOnlySeries.Create(ids, "id"), ReadOnlySeries.Create(measures, "measure"), ReadOnlySeries.Create(values, "value")];
}
