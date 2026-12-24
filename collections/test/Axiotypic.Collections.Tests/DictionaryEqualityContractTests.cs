// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

public class DictionaryEqualityContractTests
{
    [Theory]
    [InlineData("hash")]
    [InlineData("readonly")]
    [InlineData("sorted-value")]
    [InlineData("sorted")]
    [InlineData("custom")]
    public void Different_key_spellings_are_unequal_in_both_directions(string kind)
    {
        var ordinal = Create(kind, "a", StringComparer.Ordinal);
        var ignoreCase = Create(kind, "A", StringComparer.OrdinalIgnoreCase);

        AssertRelation(ordinal, ignoreCase, equal: false);
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("readonly")]
    [InlineData("sorted-value")]
    [InlineData("sorted")]
    [InlineData("custom")]
    public void Equal_lookup_comparers_do_not_erase_actual_key_spelling(string kind)
    {
        var lower = Create(kind, "a", StringComparer.OrdinalIgnoreCase);
        var upper = Create(kind, "A", StringComparer.OrdinalIgnoreCase);

        AssertRelation(lower, upper, equal: false);
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("readonly")]
    [InlineData("sorted-value")]
    [InlineData("sorted")]
    [InlineData("custom")]
    public void Same_entries_are_equal_across_lookup_comparers(string kind)
    {
        var ordinal = Create(kind, "a", StringComparer.Ordinal);
        var ignoreCase = Create(kind, "a", StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, int> ordinary = new Dictionary<string, int> { ["a"] = 1 };

        AssertRelation(ordinal, ignoreCase, equal: true);
        AssertRelation(ignoreCase, ordinary, equal: true);
        AssertRelation(ordinal, ordinary, equal: true);
    }

    [Fact]
    public void All_source_types_follow_the_same_equivalence_relation()
    {
        string[] kinds = ["hash", "readonly", "sorted-value", "sorted", "custom", "value"];
        var dictionaries = kinds.SelectMany(kind => new[]
        {
            (Group: 0, Dictionary: Create(kind, "a", StringComparer.Ordinal)),
            (Group: 0, Dictionary: Create(kind, "a", StringComparer.OrdinalIgnoreCase)),
            (Group: 1, Dictionary: Create(kind, "A", StringComparer.OrdinalIgnoreCase)),
            (Group: 2, Dictionary: Create(kind, "a", StringComparer.OrdinalIgnoreCase, value: 2))
        }).ToArray();

        foreach (var left in dictionaries)
        {
            var set = new HashSet<IReadOnlyDictionary<string, int>>(DictionaryEqualityComparer<string, int>.Default) { left.Dictionary };
            foreach (var right in dictionaries)
            {
                var equal = left.Group == right.Group;
                AssertRelation(left.Dictionary, right.Dictionary, equal);
                Assert.Equal(equal, set.Contains(right.Dictionary));
            }
        }
    }

    [Fact]
    public void Arbitrary_readonly_dictionaries_compare_by_entries_without_using_lookup()
    {
        IReadOnlyDictionary<string, int> custom = new EnumerationDictionary<string, int>([new("a", 1), new("b", 2)]);
        IReadOnlyDictionary<string, int> ordinary = new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 };

        AssertRelation(custom, ordinary, equal: true);
    }

    [Fact]
    public void Entries_match_as_a_multiset_wherever_their_order_first_differs()
    {
        KeyValuePair<string, int>[] entries = [new("a", 1), new("a", 2), new("b", 1)];
        List<KeyValuePair<string, int>[]> sequences = [[]];
        for (var start = 0; sequences[start].Length < 4; start++)
        {
            sequences.AddRange(entries.Select(entry => sequences[start].Append(entry).ToArray()));
        }

        foreach (var left in sequences)
        {
            foreach (var right in sequences)
            {
                var equal = left.OrderBy(e => (e.Key, e.Value)).SequenceEqual(right.OrderBy(e => (e.Key, e.Value)));
                AssertRelation(new EnumerationDictionary<string, int>(left), new EnumerationDictionary<string, int>(right), equal);
            }
        }
    }

    [Fact]
    public void Sorted_dictionaries_compare_entries_after_the_first_difference_in_order()
    {
        KeyValuePair<string, int>[] entries = [new("a", 1), new("b", 2), new("c", 3), new("d", 4)];
        var ascending = new ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.Ordinal);
        var same = new ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.Ordinal);
        var descending = new ReadOnlySortedValueDictionary<string, int>(entries,
            Comparer<string>.Create((x, y) => string.CompareOrdinal(y, x)));
        var lastDiffers = new ReadOnlySortedValueDictionary<string, int>([.. entries[..3], new("d", 5)], StringComparer.Ordinal);

        AssertRelation(ascending, same, equal: true);
        AssertRelation(ascending, descending, equal: true);
        AssertRelation(ascending, lastDiffers, equal: false);
        AssertRelation(descending, lastDiffers, equal: false);
    }

    [Fact]
    public void Sorted_dictionaries_in_the_same_fixed_order_stop_at_the_first_difference()
    {
        AssertStopsAtFirstDifference(1L, 2L, 3L, 4L);
        AssertStopsAtFirstDifference(1m, 2m, 3m, 4m);
        AssertStopsAtFirstDifference((Int128)1, (Int128)2, (Int128)3, (Int128)4);
        AssertStopsAtFirstDifference(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday);
        AssertStopsAtFirstDifference(new Guid(1, 0, 0, new byte[8]), new Guid(2, 0, 0, new byte[8]),
            new Guid(3, 0, 0, new byte[8]), new Guid(4, 0, 0, new byte[8]));
        AssertStopsAtFirstDifference(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 3), new DateOnly(2026, 1, 4));
        AssertStopsAtFirstDifference("a", "b", "c", "d", StringComparer.Ordinal);
        AssertStopsAtFirstDifference("a", "b", "c", "d", StringComparer.OrdinalIgnoreCase);
    }

    private static void AssertStopsAtFirstDifference<TKey>(TKey first, TKey second, TKey third, TKey fourth, IComparer<TKey>? comparer = null)
        where TKey : notnull
    {
        // A comparison that goes on after the first difference has to hash the values, and these throw.
        KeyValuePair<TKey, Unhashable>[] entries = [new(first, new(1)), new(second, new(1)), new(third, new(1))];
        KeyValuePair<TKey, Unhashable>[] otherValue = [new(first, new(1)), new(second, new(2)), new(third, new(1))];
        KeyValuePair<TKey, Unhashable>[] otherKey = [new(first, new(1)), new(second, new(1)), new(fourth, new(1))];
        var equality = DictionaryEqualityComparer<TKey, Unhashable>.Default;

        foreach (var left in AllKinds(entries))
        {
            Assert.All(AllKinds(entries), right => Assert.True(equality.Equals(left, right)));
            Assert.All(AllKinds(otherValue), right => Assert.False(equality.Equals(left, right)));
            Assert.All(AllKinds(otherKey), right => Assert.False(equality.Equals(left, right)));
        }

        IReadOnlyDictionary<TKey, Unhashable>[] AllKinds(KeyValuePair<TKey, Unhashable>[] source) =>
        [
            new ReadOnlySortedValueDictionary<TKey, Unhashable>(source, comparer),
            new SortedDictionary<TKey, Unhashable>(source.ToDictionary(), comparer),
            new SortedList<TKey, Unhashable>(source.ToDictionary(), comparer),
        ];
    }

    [Fact]
    public void Equal_sorted_dictionaries_can_list_strings_in_the_order_of_different_cultures()
    {
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        KeyValuePair<string, int>[] entries = [new("\u00f6", 1), new("z", 2)];
        var english = SortedIn("en-US");
        var swedish = SortedIn("sv-SE");

        // Without this the test could pass because both orders are the same.
        Assert.NotEqual(english.Keys, swedish.Keys);
        AssertRelation(english, swedish, equal: true);

        ReadOnlySortedValueDictionary<string, int> SortedIn(string culture)
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                return new(entries);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }
    }

    [Fact]
    public void Equal_sorted_dictionaries_can_share_a_comparer_that_separates_equal_keys()
    {
        // These are the same moment, so they are equal keys that this comparer keeps apart.
        var utc = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var sameMoment = utc.ToOffset(TimeSpan.FromHours(1));
        var byOffset = Comparer<DateTimeOffset>.Create((x, y) => x.Offset.CompareTo(y.Offset));
        IReadOnlyDictionary<DateTimeOffset, int> left = new ReadOnlySortedValueDictionary<DateTimeOffset, int>([new(utc, 1), new(sameMoment, 2)], byOffset);
        IReadOnlyDictionary<DateTimeOffset, int> right = new ReadOnlySortedValueDictionary<DateTimeOffset, int>([new(utc, 2), new(sameMoment, 1)], byOffset);

        AssertRelation(left, right, equal: true);
    }

    [Fact]
    public void Equal_sorted_dictionaries_can_have_keys_whose_order_ignores_equality()
    {
        IReadOnlyDictionary<Ranked, int> left = new SortedDictionary<Ranked, int> { [new("a", 1)] = 1, [new("b", 2)] = 2 };
        IReadOnlyDictionary<Ranked, int> right = new ReadOnlySortedValueDictionary<Ranked, int>([new(new("a", 2), 1), new(new("b", 1), 2)]);

        AssertRelation(left, right, equal: true);
    }

    [Fact]
    public void Equal_entry_pairs_do_not_all_cancel_out_of_the_hash()
    {
        var comparer = DictionaryEqualityComparer<Key, int>.Default;
        var hashes = new HashSet<int>();
        for (var i = 0; i < 256; i++)
        {
            IReadOnlyDictionary<Key, int> dictionary = ReferenceDictionary(("a", i), ("a", i));
            _ = hashes.Add(comparer.GetHashCode(dictionary));
        }

        Assert.True(hashes.Count > 240);
    }

    [Fact]
    public void Sorted_copies_enumerate_derived_framework_dictionaries()
    {
        var source = new ProjectedSortedDictionary { ["hidden"] = 1 };
        var fromDictionary = new ReadOnlySortedValueDictionary<string, int>(source);
        var fromSequence = new ReadOnlySortedValueDictionary<string, int>(source.AsEnumerable());

        Assert.Equal(new KeyValuePair<string, int>("visible", 2), Assert.Single(fromDictionary));
        Assert.Equal(new KeyValuePair<string, int>("visible", 2), Assert.Single(fromSequence));
    }

    [Fact]
    public void Copies_include_the_entries_exposed_by_derived_dictionaries()
    {
        KeyValuePair<string, int>[] entries = [new("visible", 1), new("second", 2)];
        var ordinary = new DerivedReadOnlyDictionary(entries);
        var sorted = new DerivedSortedDictionary(entries);
        IReadOnlyDictionary<string, int> expected = new Dictionary<string, int>(entries);

        AssertRelation(expected, new ReadOnlyValueDictionary<string, int>(ordinary), equal: true);
        AssertRelation(expected, new ReadOnlyValueDictionary<string, int>(ordinary.AsEnumerable()), equal: true);
        AssertRelation(expected, new ReadOnlySortedValueDictionary<string, int>(sorted), equal: true);
        AssertRelation(expected, new ReadOnlySortedValueDictionary<string, int>(sorted.AsEnumerable()), equal: true);
    }

    [Fact]
    public void Repeated_structural_entries_preserve_their_multiplicity()
    {
        IReadOnlyDictionary<Key, int> left = ReferenceDictionary(("a", 1), ("a", 1), ("b", 2));
        IReadOnlyDictionary<Key, int> equal = ReferenceDictionary(("b", 2), ("a", 1), ("a", 1));
        IReadOnlyDictionary<Key, int> different = ReferenceDictionary(("b", 2), ("a", 1), ("b", 2));

        AssertRelation(left, equal, equal: true);
        AssertRelation(left, different, equal: false);
    }

    [Fact]
    public void Repeated_keys_keep_their_values_and_value_multiplicities()
    {
        IReadOnlyDictionary<Key, int> left = ReferenceDictionary(("a", 1), ("a", 2), ("a", 2));
        IReadOnlyDictionary<Key, int> equal = ReferenceDictionary(("a", 2), ("a", 1), ("a", 2));
        IReadOnlyDictionary<Key, int> different = ReferenceDictionary(("a", 1), ("a", 1), ("a", 2));

        AssertRelation(left, equal, equal: true);
        AssertRelation(left, different, equal: false);
    }

    [Fact]
    public void Copying_a_readonly_dictionary_preserves_its_lookup_comparer_but_not_structural_case_folding()
    {
        var original = new ReadOnlyValueDictionary<string, int>([new("a", 1)], StringComparer.OrdinalIgnoreCase);
        var copy = new ReadOnlyValueDictionary<string, int>((IReadOnlyDictionary<string, int>)original);
        var upper = new ReadOnlyValueDictionary<string, int>([new("A", 1)]);

        Assert.True(copy.ContainsKey("A"));
        AssertRelation(original, copy, equal: true);
        AssertRelation(copy, upper, equal: false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Derived_dictionaries_compare_their_exposed_entries(bool readOnly)
    {
        KeyValuePair<string, int>[] entries = [new("a", 1), new("b", 2)];
        IReadOnlyDictionary<string, int> derived = readOnly ? new DerivedReadOnlyDictionary(entries) : new DerivedDictionary(entries);
        IReadOnlyDictionary<string, int> ordinary = new Dictionary<string, int>(entries);

        Assert.True(DictionaryEqualityComparer<string, int>.Default.Equals(derived, ordinary));
        Assert.True(DictionaryEqualityComparer<string, int>.Default.Equals(ordinary, derived));
        Assert.Equal(DictionaryEqualityComparer<string, int>.Default.GetHashCode(ordinary),
            DictionaryEqualityComparer<string, int>.Default.GetHashCode(derived));

        if (derived is ReadOnlyValueDictionary<string, int> concrete)
        {
            var copy = new DerivedReadOnlyDictionary(entries);
            Assert.True(DictionaryEqualityComparer<string, int>.Default.Equals(concrete, copy));
            Assert.Equal(DictionaryEqualityComparer<string, int>.Default.GetHashCode(derived),
                DictionaryEqualityComparer<string, int>.Default.GetHashCode(concrete));
        }
    }

    [Fact]
    public void Value_dictionary_equality_entry_points_agree()
    {
        var left = new ValueDictionary<string, int>([new("a", 1), new("b", 2)]);
        var right = new ValueDictionary<string, int>([new("b", 2), new("a", 1)]);

        AssertRelation(left, right, equal: true);
        AssertObjectEquality(left, right);
        Assert.True(left.Equals(right));
        Assert.True(left == right);
        Assert.False(left != right);
        AssertTypedNullEquality(left);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Readonly_value_dictionary_equality_entry_points_agree(bool sorted)
    {
        if (sorted)
        {
            var left = new ReadOnlySortedValueDictionary<string, int>([new("a", 1)], StringComparer.OrdinalIgnoreCase);
            var right = new ReadOnlySortedValueDictionary<string, int>([new("a", 1)], StringComparer.Ordinal);
            var upper = new ReadOnlySortedValueDictionary<string, int>([new("A", 1)], StringComparer.OrdinalIgnoreCase);
            AssertObjectEquality(left, right);
            Assert.True(left.Equals(right));
            Assert.True(left == right);
            Assert.False(left != right);
            AssertTypedNullEquality(left);
            Assert.False(left.Equals((object)upper));
            Assert.False(left == upper);
            Assert.True(left != upper);
        }
        else
        {
            var left = new ReadOnlyValueDictionary<string, int>([new("a", 1)], StringComparer.OrdinalIgnoreCase);
            var right = new ReadOnlyValueDictionary<string, int>([new("a", 1)], StringComparer.Ordinal);
            var upper = new ReadOnlyValueDictionary<string, int>([new("A", 1)], StringComparer.OrdinalIgnoreCase);
            AssertObjectEquality(left, right);
            Assert.True(left.Equals(right));
            Assert.True(left == right);
            Assert.False(left != right);
            AssertTypedNullEquality(left);
            Assert.False(left.Equals((object)upper));
            Assert.False(left == upper);
            Assert.True(left != upper);
        }
    }

    private static void AssertObjectEquality(object left, object right)
    {
        Assert.True(left.Equals(right));
        Assert.True(right.Equals(left));
        Assert.True(left.Equals(left));
        Assert.False(left.Equals(null));
        Assert.False(left.Equals("not a dictionary"));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.Contains(right, new HashSet<object> { left });
    }

    private static void AssertTypedNullEquality<T>(T dictionary) where T : class, IEquatable<T>
    {
        Assert.False(dictionary.Equals((T?)null));
    }

    [Fact]
    public void A_default_lookup_cannot_match_one_entry_twice()
    {
        IReadOnlyDictionary<Key, int> repeated = ReferenceDictionary(("a", 1), ("a", 1));
        IReadOnlyDictionary<Key, int> unique = new Dictionary<Key, int> { [new("a")] = 1, [new("b")] = 1 };

        AssertRelation(repeated, unique, equal: false);
    }

    [Fact]
    public void Case_insensitive_lookup_cannot_match_two_different_stored_keys_to_one_entry()
    {
        IReadOnlyDictionary<string, int> ordinal = new Dictionary<string, int>(StringComparer.Ordinal) { ["a"] = 1, ["A"] = 1 };
        IReadOnlyDictionary<string, int> ignoreCase = new ReadOnlyValueDictionary<string, int>(
            [new("a", 1), new("b", 1)], StringComparer.OrdinalIgnoreCase);

        AssertRelation(ordinal, ignoreCase, equal: false);
    }

    [Theory]
    [InlineData("\u03c3", "\u03a3")]
    [InlineData("\u03c2", "\u03a3")]
    [InlineData("key\0a", "KEY\0A")]
    [InlineData("a long stored key with mixed casing", "A LONG STORED KEY WITH MIXED CASING")]
    public void Ordinal_ignore_case_lookup_preserves_exact_stored_key_spelling(string lower, string upper)
    {
        IReadOnlyDictionary<string, int> left = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [lower] = 1 };
        IReadOnlyDictionary<string, int> equal = new ReadOnlyValueDictionary<string, int>([new(new string(lower.AsSpan()), 1)]);
        IReadOnlyDictionary<string, int> different = new ReadOnlyValueDictionary<string, int>([new(upper, 1)], StringComparer.OrdinalIgnoreCase);

        AssertRelation(left, equal, equal: true);
        AssertRelation(left, different, equal: false);
    }

    [Fact]
    public void String_reference_comparers_preserve_repeated_entry_multiplicities()
    {
        IReadOnlyDictionary<string, int> left = new Dictionary<string, int>(ReferenceEqualityComparer.Instance)
        {
            [new('a', 1)] = 1,
            [new('a', 1)] = 1,
            [new('b', 1)] = 2
        };
        IReadOnlyDictionary<string, int> equal = new Dictionary<string, int>(ReferenceEqualityComparer.Instance)
        {
            [new('b', 1)] = 2,
            [new('a', 1)] = 1,
            [new('a', 1)] = 1
        };
        IReadOnlyDictionary<string, int> different = new ReadOnlyValueDictionary<string, int>(
            [new(new('a', 1), 1), new(new('b', 1), 2), new(new('b', 1), 2)], ReferenceEqualityComparer.Instance);
        IReadOnlyDictionary<string, int> unique = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3 };

        AssertRelation(left, equal, equal: true);
        AssertRelation(left, different, equal: false);
        AssertRelation(left, unique, equal: false);
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("readonly")]
    public void Unknown_comparers_keep_default_structural_equality(string kind)
    {
        var customComparer = new DelegatingStringComparer();
        KeyValuePair<string, int>[] entries = [new("a", 1), new("b", 2)];
        IReadOnlyDictionary<string, int> custom = kind == "hash"
            ? new Dictionary<string, int>(entries, customComparer)
            : new ReadOnlyValueDictionary<string, int>(entries, customComparer);
        IReadOnlyDictionary<string, int> equal = new ReadOnlyValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, int> different = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["A"] = 1, ["b"] = 2 };

        AssertRelation(custom, equal, equal: true);
        AssertRelation(custom, different, equal: false);
    }

    [Fact]
    public void Sorting_equivalence_does_not_replace_key_equality()
    {
        IReadOnlyDictionary<OrderedKey, int> left = new SortedDictionary<OrderedKey, int> { [new(1, "a")] = 1 };
        IReadOnlyDictionary<OrderedKey, int> right = new SortedDictionary<OrderedKey, int> { [new(1, "b")] = 1 };

        AssertRelation(left, right, equal: false);
    }

    [Fact]
    public void Null_values_and_iteration_order_preserve_equality_and_hashes()
    {
        IReadOnlyDictionary<string, string?> left = new ReadOnlyValueDictionary<string, string?>(
            [new("a", null), new("b", "value")], StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, string?> right = new EnumerationDictionary<string, string?>(
            [new("b", "value"), new("a", null)]);

        AssertRelation(left, right, equal: true);
    }

    [Fact]
    public void Empty_dictionaries_compare_equally_regardless_of_source_type_or_comparer()
    {
        IReadOnlyDictionary<string, int> left = new ReadOnlyValueDictionary<string, int>(
            Array.Empty<KeyValuePair<string, int>>(), StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, int> right = new EnumerationDictionary<string, int>([]);

        AssertRelation(left, right, equal: true);
    }

    [Fact]
    public void Concrete_readonly_overloads_preserve_null_contracts()
    {
        var comparer = DictionaryEqualityComparer<string, int>.Default;
        var readOnly = new ReadOnlyValueDictionary<string, int>();
        var sorted = new ReadOnlySortedValueDictionary<string, int>();

        Assert.True(comparer.Equals((ReadOnlyValueDictionary<string, int>?)null, null));
        Assert.True(comparer.Equals((ReadOnlySortedValueDictionary<string, int>?)null, null));
        Assert.False(comparer.Equals(readOnly, null));
        Assert.False(comparer.Equals(null, readOnly));
        Assert.False(comparer.Equals(sorted, null));
        Assert.False(comparer.Equals(null, sorted));
        _ = Assert.Throws<ArgumentNullException>(() => comparer.GetHashCode((ReadOnlyValueDictionary<string, int>)null!));
        _ = Assert.Throws<ArgumentNullException>(() => comparer.GetHashCode((ReadOnlySortedValueDictionary<string, int>)null!));
    }

    private static IReadOnlyDictionary<string, int> Create(string kind, string key, StringComparer comparer, int value = 1)
    {
        KeyValuePair<string, int>[] entries = [new(key, value)];
        return kind switch
        {
            "hash" => new Dictionary<string, int>(entries, comparer),
            "readonly" => new ReadOnlyValueDictionary<string, int>(entries, comparer),
            "sorted-value" => new ReadOnlySortedValueDictionary<string, int>(entries, comparer),
            "sorted" => new SortedDictionary<string, int>(entries.ToDictionary(), comparer),
            "custom" => new EnumerationDictionary<string, int>(entries),
            "value" => new ValueDictionary<string, int>(entries),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private static Dictionary<Key, int> ReferenceDictionary(params (string Key, int Value)[] entries)
    {
        var dictionary = new Dictionary<Key, int>(ReferenceEqualityComparer.Instance);
        foreach (var entry in entries)
        {
            dictionary.Add(new Key(entry.Key), entry.Value);
        }

        return dictionary;
    }

    private static void AssertRelation<TKey, TValue>(
        IReadOnlyDictionary<TKey, TValue> left,
        IReadOnlyDictionary<TKey, TValue> right,
        bool equal)
        where TKey : notnull
    {
        var comparer = DictionaryEqualityComparer<TKey, TValue>.Default;
        Assert.Equal(equal, comparer.Equals(left, right));
        Assert.Equal(equal, comparer.Equals(right, left));
        if (equal)
        {
            Assert.Equal(comparer.GetHashCode(left), comparer.GetHashCode(right));
        }

        if (left is IDictionary<TKey, TValue> mutableLeft && right is IDictionary<TKey, TValue> mutableRight)
        {
            Assert.Equal(equal, comparer.Equals(mutableLeft, mutableRight));
            Assert.Equal(equal, comparer.Equals(mutableRight, mutableLeft));
            if (equal)
            {
                Assert.Equal(comparer.GetHashCode(mutableLeft), comparer.GetHashCode(mutableRight));
            }

            Assert.Equal(comparer.GetHashCode(left), comparer.GetHashCode(mutableLeft));
            Assert.Equal(comparer.GetHashCode(right), comparer.GetHashCode(mutableRight));
        }

        if (left is ReadOnlyValueDictionary<TKey, TValue> readOnlyLeft && right is ReadOnlyValueDictionary<TKey, TValue> readOnlyRight)
        {
            Assert.Equal(equal, comparer.Equals(readOnlyLeft, readOnlyRight));
            Assert.Equal(equal, comparer.Equals(readOnlyRight, readOnlyLeft));
            if (equal)
            {
                Assert.Equal(comparer.GetHashCode(readOnlyLeft), comparer.GetHashCode(readOnlyRight));
            }
        }

        if (left is ReadOnlySortedValueDictionary<TKey, TValue> sortedLeft && right is ReadOnlySortedValueDictionary<TKey, TValue> sortedRight)
        {
            Assert.Equal(equal, comparer.Equals(sortedLeft, sortedRight));
            Assert.Equal(equal, comparer.Equals(sortedRight, sortedLeft));
            if (equal)
            {
                Assert.Equal(comparer.GetHashCode(sortedLeft), comparer.GetHashCode(sortedRight));
            }
        }
    }

    private sealed record Key(string Value);

    private sealed class DelegatingStringComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => StringComparer.OrdinalIgnoreCase.Equals(x, y);
        public int GetHashCode(string obj) => StringComparer.OrdinalIgnoreCase.GetHashCode(obj);
    }

    private sealed record OrderedKey(int Order, string Value) : IComparable<OrderedKey>
    {
        public int CompareTo(OrderedKey? other) => other is null ? 1 : Order.CompareTo(other.Order);
    }

    private readonly record struct Unhashable(int Value)
    {
        public override int GetHashCode() => throw new InvalidOperationException("The comparison must not hash the values.");
    }

    // Equality uses the name only, and the order uses the rank only.
    private sealed record Ranked(string Name, int Rank) : IComparable<Ranked>
    {
        public int CompareTo(Ranked? other) => other is null ? 1 : Rank.CompareTo(other.Rank);
        public bool Equals(Ranked? other) => Name == other?.Name;
        public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
    }

    private sealed class DerivedDictionary(KeyValuePair<string, int>[] entries)
        : Dictionary<string, int>(new Dictionary<string, int> { ["hidden"] = 0 }), IReadOnlyDictionary<string, int>
    {
        int IReadOnlyCollection<KeyValuePair<string, int>>.Count => entries.Length;
        IEnumerable<string> IReadOnlyDictionary<string, int>.Keys => entries.Select(e => e.Key);
        IEnumerable<int> IReadOnlyDictionary<string, int>.Values => entries.Select(e => e.Value);
        int IReadOnlyDictionary<string, int>.this[string key] => entries.Single(e => e.Key == key).Value;
        bool IReadOnlyDictionary<string, int>.ContainsKey(string key) => entries.Any(e => e.Key == key);
        bool IReadOnlyDictionary<string, int>.TryGetValue(string key, out int value) => TryGetEntry(entries, key, out value);
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator() => ((IEnumerable<KeyValuePair<string, int>>)entries).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)entries).GetEnumerator();
    }

    private sealed class ProjectedSortedDictionary
        : SortedDictionary<string, int>, IEnumerable<KeyValuePair<string, int>>
    {
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator()
        {
            yield return new("visible", 2);
        }
    }

    private sealed class DerivedSortedDictionary(KeyValuePair<string, int>[] entries)
        : ReadOnlySortedValueDictionary<string, int>([new("hidden", 0)]), IEnumerable<KeyValuePair<string, int>>
    {
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator()
            => ((IEnumerable<KeyValuePair<string, int>>)entries).GetEnumerator();
    }

    private sealed class DerivedReadOnlyDictionary(KeyValuePair<string, int>[] entries)
        : ReadOnlyValueDictionary<string, int>([new("hidden", 0)]), IReadOnlyDictionary<string, int>
    {
        int IReadOnlyCollection<KeyValuePair<string, int>>.Count => entries.Length;
        IEnumerable<string> IReadOnlyDictionary<string, int>.Keys => entries.Select(e => e.Key);
        IEnumerable<int> IReadOnlyDictionary<string, int>.Values => entries.Select(e => e.Value);
        int IReadOnlyDictionary<string, int>.this[string key] => entries.Single(e => e.Key == key).Value;
        bool IReadOnlyDictionary<string, int>.ContainsKey(string key) => entries.Any(e => e.Key == key);
        bool IReadOnlyDictionary<string, int>.TryGetValue(string key, out int value) => TryGetEntry(entries, key, out value);
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator() => ((IEnumerable<KeyValuePair<string, int>>)entries).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)entries).GetEnumerator();
    }

    private static bool TryGetEntry(KeyValuePair<string, int>[] entries, string key, out int value)
    {
        foreach (var entry in entries)
        {
            if (entry.Key == key)
            {
                value = entry.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private sealed class EnumerationDictionary<TKey, TValue>(KeyValuePair<TKey, TValue>[] entries) : IReadOnlyDictionary<TKey, TValue>
        where TKey : notnull
    {
        public int Count => entries.Length;
        public IEnumerable<TKey> Keys => entries.Select(e => e.Key);
        public IEnumerable<TValue> Values => entries.Select(e => e.Value);
        public TValue this[TKey key] => throw new InvalidOperationException("Structural comparison must not use this lookup.");
        public bool ContainsKey(TKey key) => throw new InvalidOperationException("Structural comparison must not use this lookup.");
        public bool TryGetValue(TKey key, out TValue value) => throw new InvalidOperationException("Structural comparison must not use this lookup.");
        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => ((IEnumerable<KeyValuePair<TKey, TValue>>)entries).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
