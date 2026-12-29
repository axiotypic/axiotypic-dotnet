// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

// A sorted set of text with no stated comparer sorts by the culture of whoever compares. Danish sorts Aa after Z.
public sealed class CategoryCultureTests
{
    private static readonly string[] s_cities = ["Aarhus", "Bergen", "Copenhagen"];

    [Fact]
    public void ADesignReadsItsOwnRowsUnderAnotherCulture()
    {
        var series = Series.Create(s_cities, name: "city", categories: CategorySet.Create(new SortedSet<string>(s_cities)));
        AssertSameRows(series, () => new DesignMatrixBuilder().Intercept().Categorical(series).Build());
    }

    [Fact]
    public void SoDoesOneWithTextThatCanBeMissing()
    {
        var cities = Array.ConvertAll(s_cities, city => (NaValue<string>)city);
        var series = Series.Create(cities, name: "city", categories: CategorySet.Create(new SortedSet<NaValue<string>>(cities)));
        AssertSameRows(series, () => new DesignMatrixBuilder().Intercept().Categorical(series, levels: cities).Build());
    }

    [Fact]
    public void AGroupMapsItsOwnKeysUnderAnotherCulture()
    {
        var groups = Under("en-US", () => GroupIndex.Create(
            Series.Create(s_cities, name: "city", categories: CategorySet.Create(new SortedSet<string>(s_cities)))));
        Assert.Equal([0, 1, 2], Under("da-DK", () => groups.Map(s_cities).Codes.ToArray()));
    }

    private static void AssertSameRows(ReadOnlySeries series, Func<DesignMatrix> build)
    {
        var frame = ReadOnlyDataFrame.Create([series]);
        var design = Under("en-US", build);
        Assert.Equal([1, 0, 0, 1, 1, 0, 1, 0, 1], Under("da-DK", () => Values(design.Schema.Transform(frame))));

        static double[] Values(DesignMatrix rows) =>
            [.. Enumerable.Range(0, rows.RowCount).SelectMany(row => rows.RowSpan(row).ToArray())];
    }

    private static T Under<T>(string culture, Func<T> call)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            return call();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
