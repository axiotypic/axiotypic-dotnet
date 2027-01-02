// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Plot.Tests;

public class CategoriesTests
{
    private const int Count = 2_000;

    [Fact]
    public void KeysChosenToShareADefaultHashAreSpread()
    {
        // The default hash of a 64-bit number is the exclusive or of its halves.
        long[] keys = [.. Enumerable.Range(1, Count).Select(half => ((long)half << 32) | (uint)half)];
        AssertSpread(keys);
        AssertSpread([.. keys.Select(ticks => new DateTime(ticks, DateTimeKind.Utc))]);

        static void AssertSpread<T>(T[] keys)
            where T : notnull
        {
            _ = Assert.Single(keys.Select(key => key.GetHashCode()).Distinct());
            var field = typeof(Categories<T>).GetField("_seen", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var seen = Assert.IsType<Dictionary<T, int>>(field.GetValue(new Categories<T>(Column.Copy(keys), default)));

            // Random 32-bit hashes of this many values almost never coincide.
            Assert.InRange(keys.Select(seen.Comparer.GetHashCode).Distinct().Count(), Count - 5, Count);
        }
    }

    [Fact]
    public void AKeyOfATypeWithoutTypedEqualityStillFindsItsCategory()
    {
        var table = Figure.Single(Panel.Create(Mark.Counts(Column.Copy([DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Friday]))))
            .Prepare(TestContext.Current.CancellationToken).GetTable("layer-1");
        Assert.Equal([DayOfWeek.Friday, DayOfWeek.Monday], table.Values<DayOfWeek>("category"));
        Assert.Equal([2, 1], table.Values<int>("count"));
    }
}
