// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// Compares a series or a frame with the one that was read back. <see cref="Assert.Equivalent"/> ignores the order of
/// the values, any extra ones and every name, and <c>Assert.Equal</c> ignores the names of the columns of a frame.
/// </summary>
internal static class RoundTrip
{
    /// <summary>Asserts that two series have the same name, values, categories and value labels.</summary>
    public static void AssertSeries<T>(IReadOnlySeries<T> expected, IReadOnlySeries<T>? actual)
        where T : IEquatable<T>
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.AsReadOnlySpan().ToArray(), actual.AsReadOnlySpan().ToArray());

        Assert.Equal(expected.IsCategorical, actual.IsCategorical);
        var categories = (IReadOnlySet<T>)actual.Categories;
        Assert.True(categories.SetEquals((IReadOnlySet<T>)expected.Categories), "The categories differ.");
        Assert.Equal(expected.IsOrdinal, actual.IsOrdinal);
        if (expected.IsOrdinal)
        {
            Assert.Equal(((IReadOnlySet<T>)expected.Categories).ToArray(), categories.ToArray());
        }

        Assert.Equal(expected.ValueLabels.ToArray(), actual.ValueLabels.ToArray());
    }

    /// <summary>Asserts that two frames have the same name and the same columns in the same order.</summary>
    public static void AssertFrame(IReadOnlyDataFrame expected, IReadOnlyDataFrame? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Count, actual.Count);

        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].ItemType, actual[i].ItemType);

            // The element type of a column is known only when the test runs.
            AssertSeries((dynamic)expected[i], (dynamic)actual[i]);
        }
    }
}
