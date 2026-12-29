// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.DataFrames;

public class ValueLabelCollectionTests
{
    [Fact]
    public void RelabelingKeepsTheOtherPairsAndDoesNotHashThemAgain()
    {
        const int Count = 100;
        var hashes = new StrongBox<int>();
        var keys = Enumerable.Range(0, Count).Select(i => new CountedKey(i, hashes)).ToArray();
        var labels = new ValueLabelCollection<CountedKey>(keys.Select(key => new ValueLabel<CountedKey>(key, $"old {key.Value}")));
        var expected = labels.ToList();
        hashes.Value = 0;
        foreach (var key in keys)
        {
            Assert.False(labels.Remove(new(key, "other")));
            Assert.True(labels.Remove(new(key, $"old {key.Value}")));
            labels.Add(key, $"new {key.Value}");
            expected.RemoveAt(0);
            expected.Add(new(key, $"new {key.Value}"));
            Assert.Equal(expected, labels);
        }

        // Each step looks up, removes or adds its own key a few times. Hashing every later key takes 9,900 more.
        Assert.InRange(hashes.Value, Count, 10 * Count);
        foreach (var key in keys)
        {
            Assert.Equal($"new {key.Value}", labels[key]);
            Assert.True(labels.TryGetValue($"new {key.Value}", out var value) && value.Equals(key));
            Assert.False(labels.TryGetValue($"old {key.Value}", out _));
        }
    }

    private readonly struct CountedKey(int value, StrongBox<int> hashes) : IEquatable<CountedKey>
    {
        public int Value => value;

        public bool Equals(CountedKey other) => value == other.Value;

        public override bool Equals(object? obj) => obj is CountedKey other && Equals(other);

        public override int GetHashCode()
        {
            hashes.Value++;
            return value;
        }
    }

    [Fact]
    public void Add_WithALabelInUse_AddsNothing()
    {
        var labels = new ValueLabelCollection<int> { { 1, "one" } };

        Assert.Throws<ArgumentException>(() => labels.Add(2, "one"));
        Assert.Throws<ArgumentException>(() => labels.Add(1, "two"));

        Assert.False(labels.ContainsValue(2));
        Assert.False(labels.ContainsLabel("two"));
        labels.Add(2, "two");
        Assert.Equal("one", labels[1]);
        Assert.Equal("two", labels[2]);
    }

    [Fact]
    public void Add_WithANullValue_NamesTheParameter()
    {
        var labels = new ValueLabelCollection<string>();

        Assert.Throws<ArgumentNullException>("data", () => labels.Add(null!, "label"));
        Assert.Throws<ArgumentNullException>("label", () => labels.Add("value", null!));
        Assert.Throws<ArgumentNullException>("label", () => labels.Add(new ValueLabel<string>(null!, "label")));
        Assert.Throws<ArgumentNullException>(
            "dataLabels", () => new ValueLabelCollection<string>([new ValueLabel<string>(null!, "label")]));
        Assert.Empty(labels);
    }

    [Fact]
    public void Remove_middle_item_preserves_label_lookup_for_shifted_entries()
    {
        // Removing a label must leave both lookups for the remaining entries intact.
        var collection = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
            { 3, "three" },
        };

        Assert.True(collection.Remove((2, "two")));

        Assert.True(collection.TryGetValue("three", out var threeValue));
        Assert.Equal(3, threeValue);

        Assert.True(collection.TryGetValue("one", out var oneValue));
        Assert.Equal(1, oneValue);

        Assert.False(collection.ContainsLabel("two"));
        Assert.True(collection.ContainsLabel("three"));
    }

    [Fact]
    public void Remove_middle_item_preserves_value_lookup_for_shifted_entries()
    {
        var collection = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
            { 3, "three" },
        };

        Assert.True(collection.Remove((2, "two")));

        Assert.True(collection.TryGetLabel(3, out var label3));
        Assert.Equal("three", label3);

        Assert.True(collection.TryGetLabel(1, out var label1));
        Assert.Equal("one", label1);

        Assert.False(collection.ContainsValue(2));
    }

    [Fact]
    public void Add_distinct_values_with_colliding_hash_codes_does_not_throw()
    {
        // Regression: lookups were keyed only by hash, so two distinct values
        // with the same GetHashCode() were treated as duplicates.
        var collection = new ValueLabelCollection<CollidingKey>
        {
            { new CollidingKey(1), "one" },
            { new CollidingKey(2), "two" }
        };

        Assert.Equal(2, collection.Count);
    }

    [Fact]
    public void TryGetLabel_returns_correct_label_when_hash_codes_collide()
    {
        var collection = new ValueLabelCollection<CollidingKey>
        {
            { new CollidingKey(1), "one" },
            { new CollidingKey(2), "two" },
        };

        Assert.True(collection.TryGetLabel(new CollidingKey(1), out var label1));
        Assert.Equal("one", label1);

        Assert.True(collection.TryGetLabel(new CollidingKey(2), out var label2));
        Assert.Equal("two", label2);
    }

    [Fact]
    public void Contains_uses_equality_not_hash_when_hash_codes_collide()
    {
        var collection = new ValueLabelCollection<CollidingKey>
        {
            { new CollidingKey(1), "one" },
        };

        Assert.Contains(new ValueLabel<CollidingKey>(new CollidingKey(1), "one"), collection);
        Assert.DoesNotContain(new ValueLabel<CollidingKey>(new CollidingKey(2), "one"), collection);
        Assert.DoesNotContain(new ValueLabel<CollidingKey>(new CollidingKey(1), "two"), collection);
    }

    [Fact]
    public void ReadOnly_TryGetLabel_returns_correct_label_when_hash_codes_collide()
    {
        var collection = ReadOnlyValueLabelCollection.Create(
        [
            new ValueLabel<CollidingKey>(new CollidingKey(1), "one"),
            new ValueLabel<CollidingKey>(new CollidingKey(2), "two"),
        ]);

        Assert.True(collection.TryGetLabel(new CollidingKey(1), out var label1));
        Assert.Equal("one", label1);

        Assert.True(collection.TryGetLabel(new CollidingKey(2), out var label2));
        Assert.Equal("two", label2);
    }

    [Fact]
    public void Indexer_set_adds_new_label_and_duplicate_value_throws()
    {
        var collection = new ValueLabelCollection<int>();

        collection[1] = "one";

        Assert.Equal("one", collection[1]);
        _ = Assert.Throws<ArgumentException>(() => collection[1] = "uno");
    }

    [Fact]
    public void ExplicitCopyTo_copies_labels_at_requested_offset()
    {
        var collection = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
        };
        var destination = new ValueLabel<int>[3];

        ((ICollection<ValueLabel<int>>)collection).CopyTo(destination, 1);

        Assert.Equal(default, destination[0]);
        Assert.Equal(new ValueLabel<int>(1, "one"), destination[1]);
        Assert.Equal(new ValueLabel<int>(2, "two"), destination[2]);
    }

    [Fact]
    public void ExplicitCopyTo_WithTooSmallDestination_ShouldThrowArgumentException()
    {
        var collection = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
        };

        _ = Assert.Throws<ArgumentException>(() => ((ICollection<ValueLabel<int>>)collection).CopyTo(new ValueLabel<int>[1], 0));
    }

    [Fact]
    public void TryGetValue_WithNullLabel_ShouldThrowArgumentNullException()
    {
        var collection = new ValueLabelCollection<int>();

        _ = Assert.Throws<ArgumentNullException>(() => collection.TryGetValue(null!, out _));
    }

    [Fact]
    public void ReadOnlyValueLabelCollection_Constructor_RejectsDuplicatesAndNullLabels()
    {
        _ = Assert.Throws<ArgumentException>(() => ReadOnlyValueLabelCollection.Create<int>(
        [
            new ValueLabel<int>(1, "one"),
            new ValueLabel<int>(1, "uno"),
        ]));

        _ = Assert.Throws<ArgumentException>(() => ReadOnlyValueLabelCollection.Create<int>(
        [
            new ValueLabel<int>(1, "dup"),
            new ValueLabel<int>(2, "dup"),
        ]));

        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyValueLabelCollection.Create<int>(
        [
            default,
        ]));
    }

    private readonly struct CollidingKey : IEquatable<CollidingKey>
    {
        public CollidingKey(int value)
        {
            Value = value;
        }

        public int Value { get; }

        public bool Equals(CollidingKey other)
        {
            return Value == other.Value;
        }

        public override bool Equals(object? obj)
        {
            return obj is CollidingKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return 0;
        }

        public static bool operator ==(CollidingKey left, CollidingKey right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(CollidingKey left, CollidingKey right)
        {
            return !left.Equals(right);
        }
    }
}
