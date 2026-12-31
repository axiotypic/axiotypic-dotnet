// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitOfMeasureTests
{
    [Fact]
    public void Every_way_to_compare_gives_the_same_order_with_null_first()
    {
        // The lists hold equal units in different instances, so a comparison cannot rely on the reference.
        var lefts = CreateUnitsInOrder();
        var rights = CreateUnitsInOrder();

        for (var i = 0; i < lefts.Length; i++)
        {
            for (var j = 0; j < rights.Length; j++)
            {
                var left = lefts[i];
                var right = rights[j];
                var expected = Math.Sign(i.CompareTo(j));

                Assert.Equal(expected == 0, left == right);
                Assert.Equal(expected != 0, left != right);
                Assert.Equal(expected < 0, left < right);
                Assert.Equal(expected <= 0, left <= right);
                Assert.Equal(expected > 0, left > right);
                Assert.Equal(expected >= 0, left >= right);
                Assert.Equal(expected, Math.Sign(Comparer<UnitOfMeasure<double>?>.Default.Compare(left, right)));

                if (left is not null)
                {
                    Assert.Equal(expected, Math.Sign(left.CompareTo(right)));
                    Assert.Equal(expected, Math.Sign(((IComparable<UnitOfMeasure<double>>)left).CompareTo(right)));
                    Assert.Equal(expected == 0, left.Equals(right));
                    Assert.Equal(expected == 0, left.Equals((object?)right));
                }
            }
        }
    }

    [Fact]
    public void Operators_order_null_operands_of_a_derived_type()
    {
        UnitOfMass? none = null;

        Assert.True(none < UnitOfMass.Gram);
        Assert.True(UnitOfMass.Gram > none);
        Assert.True(none <= null);
        Assert.True(none >= null);
        Assert.False(none < null);
        Assert.False(none > null);
        Assert.True(Comparer<UnitOfMass?>.Default.Compare(none, UnitOfMass.Gram) < 0);
        Assert.True(Comparer<UnitOfMass?>.Default.Compare(UnitOfMass.Gram, none) > 0);
    }

    [Fact]
    public void Sorted_collections_put_null_first()
    {
        var expected = CreateUnitsInOrder();
        UnitOfMeasure<double>?[] reversed = [.. expected.Reverse()];

        // The default comparer can handle null itself. This one passes it to CompareTo.
        var direct = Comparer<UnitOfMeasure<double>?>.Create(
            (x, y) => x is null ? (y is null ? 0 : -1) : x.CompareTo(y));
        foreach (var comparer in (Comparer<UnitOfMeasure<double>?>[])[Comparer<UnitOfMeasure<double>?>.Default, direct])
        {
            Assert.Equal(expected, new SortedSet<UnitOfMeasure<double>?>(reversed, comparer));
            Assert.Equal(expected, reversed.Order(comparer));

            var list = new List<UnitOfMeasure<double>?>(reversed);
            list.Sort(comparer);
            Assert.Equal(expected, list);

            var set = new SortedSet<UnitOfMeasure<double>?>(expected, comparer);
            Assert.False(set.Add(null));
            Assert.False(set.Add(new UnitOfMass(1, "Gram", "g")));
        }
    }

    // Scale first, then abbreviation, name and type. Text is ordinal, so an uppercase letter sorts before a lowercase
    // one.
    private static UnitOfMeasure<double>?[] CreateUnitsInOrder()
    {
        return
        [
            null,
            new UnitOfMass(0.001, "Milligram", "mg"),
            new UnitOfMass(1, "custom", "cu"),
            new UnitOfVolume(1, "custom", "cu"),
            new UnitOfMass(1, "Gram", "g"),
            new UnitOfMass(1, "gram", "g"),
            new UnitOfMass(1000, "Kilogram", "kg"),
        ];
    }
}
