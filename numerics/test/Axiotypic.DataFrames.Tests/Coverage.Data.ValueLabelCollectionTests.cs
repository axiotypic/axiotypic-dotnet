// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public class CoverageDataValueLabelCollectionTests
{
    [Fact]
    public void NewCollection_IsEmptyAndFindsNothing()
    {
        var collection = new ValueLabelCollection<int>();

        Assert.Empty(collection);
        Assert.False(collection.ContainsValue(1));
        Assert.False(collection.ContainsLabel("one"));
        Assert.False(Has(collection, new(1, "one")));
        Assert.False(collection.Remove((1, "one")));

        Assert.False(collection.TryGetLabel(1, out var label));
        Assert.Equal(string.Empty, label);
        Assert.False(collection.TryGetValue("one", out var value));
        Assert.Equal(0, value);

        var ex = Assert.Throws<KeyNotFoundException>(() => collection[1]);
        Assert.Contains("1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_CopiesTheSeed()
    {
        var seed = new List<ValueLabel<int>> { new(1, "one"), new(2, "two") };

        var collection = new ValueLabelCollection<int>(seed);
        seed.Add(new(3, "three"));

        Assert.Equal(2, collection.Count);
        Assert.Equal("one", collection[1]);
        Assert.Equal("two", collection[2]);
        Assert.False(collection.ContainsValue(3));
        Assert.Equal([new ValueLabel<int>(1, "one"), new ValueLabel<int>(2, "two")], collection.ToArray());
    }

    [Fact]
    public void Constructor_RejectsNullSeedDuplicateValuesDuplicateLabelsAndNullLabels()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ValueLabelCollection<int>(null!));

        var duplicateValue = Assert.Throws<ArgumentException>(
            () => new ValueLabelCollection<int>([new(1, "one"), new(1, "uno")]));
        Assert.Contains("Duplicate value '1'", duplicateValue.Message, StringComparison.Ordinal);

        var duplicateLabel = Assert.Throws<ArgumentException>(
            () => new ValueLabelCollection<int>([new(1, "same"), new(2, "same")]));
        Assert.Contains("Duplicate label 'same'", duplicateLabel.Message, StringComparison.Ordinal);

        _ = Assert.Throws<ArgumentNullException>(() => new ValueLabelCollection<int>([new(1, "one"), new(2, null!)]));
    }

    [Fact]
    public void Add_RejectsADuplicateValueADuplicateLabelAndANullLabel_AndLeavesTheCollectionUnchanged()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" } };

        _ = Assert.Throws<ArgumentException>(() => collection.Add(1, "uno"));
        _ = Assert.Throws<ArgumentException>(() => collection.Add(2, "one"));
        _ = Assert.Throws<ArgumentException>(() => collection.Add(new ValueLabel<int>(1, "one")));
        _ = Assert.Throws<ArgumentNullException>(() => collection.Add(2, null!));
        _ = Assert.Throws<ArgumentNullException>(() => collection.Add(new ValueLabel<int>(2, null!)));
        _ = Assert.Throws<ArgumentNullException>(() => collection[2] = null!);

        Assert.Equal([new ValueLabel<int>(1, "one")], collection.ToArray());
        Assert.False(collection.ContainsValue(2));
    }

    [Fact]
    public void Labels_AreCaseSensitive()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "ONE" } };

        Assert.True(collection.TryGetValue("ONE", out var value));
        Assert.Equal(2, value);
        Assert.False(collection.ContainsLabel("One"));
    }

    [Fact]
    public void Lookups_HitAndMiss()
    {
        var collection = new ValueLabelCollection<string> { { "a", "alpha" }, { "b", "beta" } };

        Assert.True(collection.ContainsValue("b"));
        Assert.False(collection.ContainsValue("c"));
        Assert.True(collection.ContainsLabel("beta"));
        Assert.False(collection.ContainsLabel("gamma"));

        Assert.True(collection.TryGetLabel("b", out var label));
        Assert.Equal("beta", label);
        Assert.False(collection.TryGetLabel("c", out var missingLabel));
        Assert.Equal(string.Empty, missingLabel);

        Assert.True(collection.TryGetValue("alpha", out var value));
        Assert.Equal("a", value);
        Assert.False(collection.TryGetValue("gamma", out var missingValue));
        Assert.Null(missingValue);

        _ = Assert.Throws<KeyNotFoundException>(() => collection["c"]);
        _ = Assert.Throws<ArgumentNullException>(() => collection.ContainsLabel(null!));
    }

    [Fact]
    public void Contains_NeedsBothValueAndLabelToMatch()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "two" } };

        Assert.True(Has(collection, new(2, "two")));
        Assert.False(Has(collection, new(2, "one")));
        Assert.False(Has(collection, new(3, "two")));
    }

    [Fact]
    public void Remove_NeedsBothValueAndLabelToMatch()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "two" } };

        Assert.False(collection.Remove((3, "three")));
        Assert.False(collection.Remove((2, "deux")));
        Assert.Equal(2, collection.Count);

        Assert.True(collection.Remove((1, "one")));

        Assert.Equal([new ValueLabel<int>(2, "two")], collection.ToArray());
        Assert.Equal("two", collection[2]);
        Assert.False(collection.ContainsLabel("one"));
        Assert.False(collection.Remove((1, "one")));
    }

    [Fact]
    public void Remove_ThenAdd_RelabelsAValue()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "two" } };

        Assert.True(collection.Remove((1, "one")));
        collection.Add(1, "uno");

        Assert.Equal("uno", collection[1]);
        Assert.True(collection.TryGetValue("uno", out var value));
        Assert.Equal(1, value);
        Assert.Equal([new ValueLabel<int>(2, "two"), new ValueLabel<int>(1, "uno")], collection.ToArray());
    }

    [Fact]
    public void Clear_RemovesEverythingAndTheCollectionCanBeRefilled()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "two" } };

        collection.Clear();

        Assert.Empty(collection);
        Assert.False(collection.ContainsValue(1));
        Assert.False(collection.ContainsLabel("two"));

        collection.Add(1, "uno");
        Assert.Equal("uno", collection[1]);
        Assert.False(collection.ContainsLabel("one"));
    }

    [Fact]
    public void Clear_OnANewCollection_DoesNothing()
    {
        var collection = new ValueLabelCollection<int>();

        collection.Clear();

        Assert.Empty(collection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANullValue_HasNoLabel_WhetherOrNotTheCollectionIsEmpty(bool isEmpty)
    {
        var collection = isEmpty ? new ValueLabelCollection<string>() : new ValueLabelCollection<string> { { "a", "A" } };
        var readOnly = collection.AsReadOnly();

        Assert.False(collection.ContainsValue(null!));
        Assert.False(readOnly.ContainsValue(null!));
        Assert.False(((ICollection<ValueLabel<string>>)collection).Contains(default));
        Assert.False(readOnly.Contains(default));
        Assert.False(collection.TryGetLabel(null!, out var label));
        Assert.Equal(string.Empty, label);
        Assert.False(readOnly.TryGetLabel(null!, out label));
        Assert.Equal(string.Empty, label);
        Assert.False(collection.Remove(default));
        _ = Assert.Throws<KeyNotFoundException>(() => collection[null!]);
        _ = Assert.Throws<KeyNotFoundException>(() => readOnly[null!]);
    }

    [Fact]
    public void ANullValue_CannotBeLabeled()
    {
        var collection = new ValueLabelCollection<string>();

        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => collection.Add(null!, "x")).ParamName);
        Assert.Equal("label", Assert.Throws<ArgumentNullException>(() => collection.Add(new ValueLabel<string>(null!, "x"))).ParamName);
        Assert.Equal(
            "dataLabels",
            Assert.Throws<ArgumentNullException>(() => new ValueLabelCollection<string>([new(null!, "x")])).ParamName);
        Assert.Empty(collection);
    }

    [Fact]
    public void AMessage_EscapesAndShortensTheTextOfAValueOrLabel()
    {
        // A message shows 64 characters: these two and 62 of the others.
        var text = "a\n" + new string('x', 5_000);
        var shown = "a\\u000a" + new string('x', 62) + "...";

        var value = Assert.Throws<ArgumentException>(
            () => new ValueLabelCollection<string>([(text, "a"), (text, "b")]));
        Assert.StartsWith($"Duplicate value '{shown}'", value.Message, StringComparison.Ordinal);
        var label = Assert.Throws<ArgumentException>(
            () => new ReadOnlyValueLabelCollection<string>([("a", text), ("b", text)]));
        Assert.StartsWith($"Duplicate label '{shown}'", label.Message, StringComparison.Ordinal);

        var collection = new ValueLabelCollection<string>();
        Assert.Equal($"Data {shown} not found.", Assert.Throws<KeyNotFoundException>(() => collection[text]).Message);
        Assert.Equal(
            $"Value {shown} not found.",
            Assert.Throws<KeyNotFoundException>(() => collection.AsReadOnly()[text]).Message);
    }

    [Fact]
    public void AnInvalidPair_IsReportedUnderTheNameOfTheCallersParameter()
    {
        ValueLabel<int>[] duplicateValue = [(1, "a"), (1, "b")];
        ValueLabel<int>[] duplicateLabel = [(1, "a"), (2, "a")];
        ValueLabel<int>[] missingLabel = [(1, null!)];

        Check("dataLabels", static pairs => new ValueLabelCollection<int>(pairs));
        Check("valueLabels", static pairs => new ReadOnlyValueLabelCollection<int>(pairs));
        Check("valueLabels", static pairs => ReadOnlyValueLabelCollection.Create((IEnumerable<ValueLabel<int>>)pairs));
        Check("valueLabels", static pairs => ReadOnlyValueLabelCollection.Create(ReadOnlyListCollection.Create(pairs)));
        Check("span", static pairs => ReadOnlyValueLabelCollection.Create(pairs.AsSpan()));

        var collection = new ValueLabelCollection<int> { { 1, "a" } };
        Assert.Equal("value", Assert.Throws<ArgumentException>(() => collection[1] = "b").ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentException>(() => collection[2] = "a").ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentNullException>(() => collection[2] = null!).ParamName);
        Assert.Equal("label", Assert.Throws<ArgumentException>(() => collection.Add(1, "b")).ParamName);
        Assert.Equal("label", Assert.Throws<ArgumentNullException>(() => collection.Add(2, null!)).ParamName);
        Assert.Equal([new ValueLabel<int>(1, "a")], collection);

        void Check(string expected, Func<ValueLabel<int>[], object> create)
        {
            Assert.Equal(expected, Assert.Throws<ArgumentException>(() => create(duplicateValue)).ParamName);
            Assert.Equal(expected, Assert.Throws<ArgumentException>(() => create(duplicateLabel)).ParamName);
            Assert.Equal(expected, Assert.Throws<ArgumentNullException>(() => create(missingLabel)).ParamName);
        }
    }

    [Fact]
    public void Enumerator_FailsWhenTheCollectionChanges()
    {
        var collection = new ValueLabelCollection<int> { { 1, "a" }, { 2, "b" }, { 3, "c" } };
        var seen = new List<string>();

        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var item in collection)
            {
                seen.Add(item.Label);
                _ = collection.Remove(item);
            }
        });

        Assert.Equal(["a"], seen);
    }

    [Fact]
    public void NonGenericEnumerator_YieldsThePairsInOrder()
    {
        var collection = new ValueLabelCollection<int> { { 2, "two" }, { 1, "one" } };

        var items = CoverageDataEnumeration.NonGeneric<ValueLabel<int>>(collection);

        Assert.Equal([new ValueLabel<int>(2, "two"), new ValueLabel<int>(1, "one")], items);
    }

    [Fact]
    public void ExplicitCollectionMembers_ReportWritable_AndCopyToValidatesItsArguments()
    {
        ICollection<ValueLabel<int>> collection = new ValueLabelCollection<int> { { 1, "one" } };

        Assert.False(collection.IsReadOnly);
        _ = Assert.Throws<ArgumentNullException>(() => collection.CopyTo(null!, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => collection.CopyTo(new ValueLabel<int>[1], -1));
        _ = Assert.Throws<ArgumentException>(() => collection.CopyTo(new ValueLabel<int>[1], 1));
    }

    [Fact]
    public void AsReadOnly_TakesASnapshot()
    {
        var collection = new ValueLabelCollection<int> { { 1, "one" }, { 2, "two" } };

        var readOnly = collection.AsReadOnly();
        Assert.True(collection.Remove((1, "one")));
        collection.Add(3, "three");

        Assert.Equal(2, readOnly.Count);
        Assert.Equal("one", readOnly[1]);
        Assert.Equal("two", readOnly[2]);
        Assert.False(readOnly.ContainsValue(3));
    }

    [Fact]
    public void AsReadOnly_OfAnEmptyCollection_IsEmpty()
    {
        Assert.Empty(new ValueLabelCollection<int>().AsReadOnly());
    }

    // Calls the collection's own Contains: Assert.Contains enumerates instead.
    private static bool Has(ValueLabelCollection<int> collection, ValueLabel<int> item)
    {
        return collection.Contains(item);
    }
}
