// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Xunit.Sdk;

namespace Axiotypic.DataFrames;

public class RoundTripTests
{
    [Fact]
    public void AssertSeries_FailsForEveryDifference()
    {
        var expected = Create([1, 2, 3]);

        RoundTrip.AssertSeries(expected, Create([1, 2, 3]));
        RoundTrip.AssertSeries(expected, Create([1, 2, 3]).AsReadOnly());

        Rejects(null);
        Rejects(Create([3, 2, 1]));
        Rejects(Create([1, 2, 3, 3]));
        Rejects(Create([1, 2]));
        Rejects(Create([1, 2, 3], name: null));
        Rejects(Create([1, 2, 3], name: "other"));
        Rejects(Create([1, 2, 3], categories: [1, 2, 3]));
        Rejects(Create([1, 2, 3], categories: [1, 2, 3, 4, 5]));
        Rejects(Create([1, 2, 3], label: "two"));
        Rejects(Series.Create([1, 2, 3], "test"));

        void Rejects(Series<int>? actual)
        {
            _ = Assert.ThrowsAny<XunitException>(() => RoundTrip.AssertSeries(expected, actual));
        }
    }

    [Fact]
    public void AssertSeries_OfOrderedCategories_ComparesTheirOrder()
    {
        var expected = Series.Create([1, 2], "test", CategorySet.CreateOrdered([1, 2]));

        RoundTrip.AssertSeries(expected, Series.Create([1, 2], "test", CategorySet.CreateOrdered([1, 2])));
        _ = Assert.ThrowsAny<XunitException>(() =>
            RoundTrip.AssertSeries(expected, Series.Create([1, 2], "test", CategorySet.CreateOrdered([2, 1]))));
        _ = Assert.ThrowsAny<XunitException>(() =>
            RoundTrip.AssertSeries(expected, Series.Create([1, 2], "test", new CategorySet<int>([1, 2]))));
    }

    [Fact]
    public void AssertFrame_FailsForEveryDifference()
    {
        var first = Series.Create([1, 2], "a");
        var second = Series.Create([1.5, double.NaN], "b");
        var expected = new DataFrame([first, second], "frame");

        RoundTrip.AssertFrame(expected, new DataFrame([first, second], "frame"));
        RoundTrip.AssertFrame(expected, expected.AsReadOnly());

        Rejects(null);
        Rejects(new DataFrame([first, second], "other"));
        Rejects(new DataFrame([first], "frame"));
        Rejects(new DataFrame([first, second, first], "frame"));
        Rejects(new DataFrame([second, first], "frame"));
        Rejects(new DataFrame([Series.Create([1, 2], "z"), second], "frame"));
        Rejects(new DataFrame([Series.Create([2, 1], "a"), second], "frame"));
        Rejects(new DataFrame([Series.Create([1L, 2L], "a"), second], "frame"));

        void Rejects(DataFrame? actual)
        {
            _ = Assert.ThrowsAny<XunitException>(() => RoundTrip.AssertFrame(expected, actual));
        }
    }

    private static Series<int> Create(
        int[] values,
        string? name = "test",
        int[]? categories = null,
        string label = "one")
    {
        return Series.Create(
            values,
            name,
            new CategorySet<int>(categories ?? [1, 2, 3, 4]),
            new ValueLabelCollection<int>([new(1, label)]));
    }
}
