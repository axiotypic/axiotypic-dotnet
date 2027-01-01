// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Testing;
using Microsoft.FSharp.Core;

namespace Axiotypic.Plot.Tests;

public class ColumnTests
{
    [Fact]
    public void ChangingTheSourceAfterwardsHasNoEffect()
    {
        double[] array = [1, 2, 3, 4];
        var series = new Series<double>(array);
        var fromArray = Column.Copy(array);
        var fromSpan = Column.Copy(array.AsSpan(1, 2));
        var fromSeries = Column.FromSeries(series);

        array.AsSpan().Fill(double.NaN);
        series.AsSpan().Fill(double.NaN);

        AssertHolds([1, 2, 3, 4], fromArray);
        AssertHolds([2, 3], fromSpan);
        AssertHolds([1, 2, 3, 4], fromSeries);

        static void AssertHolds(double[] expected, Column<double> column)
        {
            Assert.Equal(expected, column.Values);
            Assert.All(Enumerable.Range(0, expected.Length), row => Assert.True(column.IsValid(row)));
        }
    }

    [Fact]
    public void OnlyShareKeepsTheStorage()
    {
        int[] array = [1, 2, 3];
        var immutable = ImmutableCollectionsMarshal.AsImmutableArray(array);
        var series = new Series<int>(array);

        Assert.Same(array, Storage(Column.Share(immutable)));
        Assert.NotSame(array, Storage(Column.Copy(array)));
        Assert.NotSame(array, Storage(Column.Copy(array.AsSpan())));
        Assert.NotSame(array, Storage(Column.Copy(immutable.AsSpan())));
        Assert.False(series.AsSpan().Overlaps(Column.FromSeries(series).Values.AsSpan()));

        static int[]? Storage(Column<int> column)
        {
            return ImmutableCollectionsMarshal.AsArray(column.Values);
        }
    }

    [Fact]
    public void AnAbsentOptionDoesNotRequireASecondCopyOfTheValues()
    {
        var options = new FSharpValueOption<double>[10_000];
        Array.Fill(options, FSharpValueOption<double>.Some(1));
        options[^1] = FSharpValueOption<double>.None;
        _ = FSharp.Column.ofValueOptions(options);

        var before = AllocationCounter.Start();
        var column = FSharp.Column.ofValueOptions(options);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // Allow one double and two flags per row plus overhead. A second double array alone needs 80,000 bytes.
        Assert.InRange(bytes, 0, 120_000);
        Assert.True(column.IsValid(0));
        Assert.False(column.IsValid(options.Length - 1));
    }

    [Fact]
    public void MissingValuesKeepTheirRows()
    {
        AssertMissing([1, 3], Column.Copy([1, double.NaN, 3, double.NaN, double.PositiveInfinity]));
        AssertMissing([0], Column.Copy([float.NaN, 0]));
        AssertMissing([1], Column.Copy([Half.One, Half.NaN]));
        AssertMissing([0], Column.Copy([BFloat16.NaN, BFloat16.One]));
        AssertMissing([1], Column.Share([(NFloat)1, NFloat.NaN]));
        AssertMissing([2], Column.Copy(["a", "", null!]));
        AssertMissing([1], Column.Share([(NaInt<int>)7, NaInt<int>.Na]));
        AssertMissing([1], Column.FromSeries(new Series<NaInt<int>>([7, NaInt<int>.Na, 9])));
        AssertMissing([], Column.Copy([0, 1]));
        AssertMissing([], Column.Copy([default(DateTime), DateTime.MaxValue]));

        static void AssertMissing<T>(int[] expected, Column<T> column)
            where T : notnull
        {
            Assert.Equal(expected, Enumerable.Range(0, column.Values.Length).Where(row => !column.IsValid(row)));
        }
    }

    [Fact]
    public void ASliceOfASeriesCopiesOnlyTheSlice()
    {
        var series = new Series<decimal>([1.5m, 2.5m, 3.5m, 4.5m]);

        Assert.Equal([2.5m, 3.5m], Column.FromSeries(((IReadOnlySeries<decimal>)series).Slice(1, 2)).Values);
    }

    [Fact]
    public void ASeriesKeepsItsNameCategoriesAndLabels()
    {
        // The order is not the order of the numbers, and no row has the category 70.
        var series = new Series<int>([10, 40, 10])
            .WithName("stage")
            .WithCategories(CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Draft"), new(10, "Review")]);
        var columns = new[] { Column.FromSeries(series), Column.FromSeries(series.AsReadOnly()) };

        series.Categories.Add(90);
        series.ValueLabels.Clear();

        Assert.All(columns, column =>
        {
            Assert.Equal("stage", column.Name);
            var categories = Assert.IsAssignableFrom<IReadOnlyCategorySet<int>>(column.Categories);
            Assert.True(categories.IsOrdered);
            Assert.Equal([40, 10, 70], categories.ToArray());
            var labels = Assert.IsAssignableFrom<IReadOnlyValueLabelCollection<int>>(column.ValueLabels);
            Assert.Equal([new(40, "Draft"), new(10, "Review")], labels.ToArray());
        });

        var plain = Column.FromSeries(new Series<int>([10]));
        Assert.Null(plain.Name);
        Assert.Null(plain.Categories);
        Assert.Null(plain.ValueLabels);
    }

    [Fact]
    public void ACopyThatWouldMergeCategoriesIsRejected()
    {
        // The set tells the two zeros apart, but the wrapper hides how. Default equality would leave two of three levels.
        var comparer = new TotalOrderIeee754Comparer<double>();
        var hidden = new ReadOnlySet<double>(new HashSet<double>([0.0, -0.0, 1.0], comparer));
        double[] values = [0.0, -0.0, 1.0, double.NaN];

        var error = Assert.Throws<ArgumentException>(
            "values", () => Column.FromSeries(new ReadOnlySeries<double>(values, categories: ReadOnlyCategorySet.Create(hidden))));
        Assert.Contains("ReadOnlyCategorySet.Create", error.Message, StringComparison.Ordinal);

        // The way out that the message gives.
        var column = Column.FromSeries(
            new ReadOnlySeries<double>(values, categories: ReadOnlyCategorySet.Create(hidden, comparer)));
        var categories = Assert.IsAssignableFrom<IReadOnlyCategorySet<double>>(column.Categories);
        Assert.Equal(3, categories.Count);
        Assert.All(column.Values[..3], value => Assert.Contains(value, categories));
    }

    [Fact]
    public void ACopyThatWouldLoseACategoryOfARowIsRejected()
    {
        // The set accepts "LOW", but a copy with default equality would not.
        var hidden = new ReadOnlySet<string>(new HashSet<string>(["low", "high"], StringComparer.OrdinalIgnoreCase));

        var invalid = new ReadOnlySeries<string>(["LOW"], categories: ReadOnlyCategorySet.Create(hidden));
        var valid = new Series<int>([1]);
        Assert.Throws<ArgumentException>("values", () => Column.FromSeries(invalid));
        Assert.Throws<ArgumentException>("x", () => Plots.Points(invalid, valid));
        Assert.Throws<ArgumentException>("y", () => Plots.Points(valid, invalid));
        Assert.Throws<ArgumentException>("x", () => Plots.Line(invalid, valid));
        Assert.Throws<ArgumentException>("y", () => Plots.Line(valid, invalid));

        // Without such a row, nothing is lost.
        var same = Column.FromSeries(new ReadOnlySeries<string>(["low"], categories: ReadOnlyCategorySet.Create(hidden)));
        Assert.Equal(2, Assert.IsAssignableFrom<IReadOnlyCategorySet<string>>(same.Categories).Count);

        var column = Column.FromSeries(new ReadOnlySeries<string>(
            ["LOW"], categories: ReadOnlyCategorySet.Create(hidden, StringComparer.OrdinalIgnoreCase)));
        Assert.Contains("LOW", Assert.IsAssignableFrom<IReadOnlyCategorySet<string>>(column.Categories));
    }

    [Fact]
    public void AnEmptySourceGivesAnEmptyColumn()
    {
        Assert.Empty(Column.Copy(Array.Empty<string>()).Values);
        Assert.Empty(Column.Copy(ReadOnlySpan<DateOnly>.Empty).Values);
        Assert.Empty(Column.Share(ImmutableArray<int>.Empty).Values);
        Assert.Empty(Column.FromSeries(new Series<double>([])).Values);
    }

    [Fact]
    public void AMissingSourceIsRejected()
    {
        Assert.Throws<ArgumentNullException>("values", () => Column.Copy((double[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Column.FromSeries((IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentException>("values", () => Column.Share(default(ImmutableArray<double>)));
    }

    [Fact]
    public void ARowOutsideTheColumnIsRejected()
    {
        // The answer must not depend on whether the column has a missing value.
        foreach (var column in new[] { Column.Copy([1.0]), Column.Copy([double.NaN]) })
        {
            Assert.Throws<ArgumentOutOfRangeException>("row", () => column.IsValid(-1));
            Assert.Throws<ArgumentOutOfRangeException>("row", () => column.IsValid(1));
        }
    }

    [Fact]
    public void NoOtherMethodSharesStorage()
    {
        // Sharing a plain array or Memory<T> would let the caller change a figure.
        var factories = typeof(Column).GetMethods().Where(method => method.IsStatic).Select(method =>
            $"{method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.Name))})");

        Assert.Equal(
            [
                "Categorical(ReadOnlySpan`1, ReadOnlySpan`1)",
                "Categorical(T[], T[])",
                "Copy(ReadOnlySpan`1)",
                "Copy(ReadOnlySpan`1, ReadOnlySpan`1)",
                "Copy(T[])",
                "Copy(T[], Boolean[])",
                "FromNullable(Nullable`1[])",
                "FromNullable(ReadOnlySpan`1)",
                "FromNullable(ReadOnlySpan`1)",
                "FromNullable(T[])",
                "FromSeries(IReadOnlySeries`1)",
                "FromTensor(ReadOnlyTensorSpan`1&)",
                "Share(ImmutableArray`1)",
            ],
            factories.Order(StringComparer.Ordinal));
    }
}
