// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Collections that contain themselves have no end to their nesting. Without a check, these tests would end the process.
/// </summary>
public class NestedCollectionTests
{
    private static readonly Dictionary<string, Func<Link[], object>> s_kinds = new()
    {
        ["ValueCollection"] = items => new ValueCollection<Link>(items),
        ["ReadOnlyValueCollection"] = items => new ReadOnlyValueCollection<Link>(items),
        ["ValueSet"] = items => new ValueSet<Link>(items),
        ["ReadOnlyValueSet"] = items => new ReadOnlyValueSet<Link>(items),
        ["ValueDictionary"] = items => new ValueDictionary<string, Link>(Entries(items)),
        ["ReadOnlyValueDictionary"] = items => new ReadOnlyValueDictionary<string, Link>(Entries(items)),
        ["ReadOnlySortedValueDictionary"] = items => new ReadOnlySortedValueDictionary<string, Link>(Entries(items)),
        ["ReadOnlyKeyedValueCollection"] = items => new KeyedLinks(items),
    };

    private static IEnumerable<KeyValuePair<string, Link>> Entries(Link[] items) =>
        items.Select(item => KeyValuePair.Create("self", item));

    public static TheoryData<string> Kinds => [.. s_kinds.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Equality_rejects_nesting_that_is_too_deep(string kind)
    {
        var left = SelfContaining(kind, deepHash: false);
        var right = SelfContaining(kind, deepHash: false);

        _ = Assert.Throws<InsufficientExecutionStackException>(() => left.Equals(right));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Hashing_rejects_nesting_that_is_too_deep(string kind)
    {
        var collection = SelfContaining(kind, deepHash: true);

        _ = Assert.Throws<InsufficientExecutionStackException>(() => collection.GetHashCode());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Answers_that_use_no_item_do_not_need_the_stack(string kind)
    {
        var empty = s_kinds[kind]([]);
        var otherEmpty = s_kinds[kind]([]);
        var filled = SelfContaining(kind, deepHash: false);

        var expected = Answers();
        Assert.True(expected.EqualsEmpty);
        Assert.False(expected.EqualsFilled);
        Assert.Equal(expected, CallWithLittleStackLeft(Answers));

        (bool EqualsEmpty, bool EqualsFilled, int Hash) Answers() =>
            (empty.Equals(otherEmpty), empty.Equals(filled), empty.GetHashCode());
    }

    [Fact]
    public void Equality_and_hashing_accept_ordinary_nesting()
    {
        var left = Nested();
        var right = Nested();

        Assert.True(left.Equals(right));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());

        static ReadOnlyValueCollection<object> Nested()
        {
            ReadOnlyValueCollection<object> items = [1];
            for (var depth = 0; depth < 1000; depth++)
            {
                items = [items];
            }

            return items;
        }
    }

    /// <summary>
    /// Returns a new collection that contains itself inside a link.
    /// </summary>
    private static object SelfContaining(string kind, bool deepHash)
    {
        var link = new Link(deepHash);
        var collection = s_kinds[kind]([link]);
        link.Target = collection;
        return collection;
    }

    // Optimized code can turn the call to itself into a loop, which uses no stack and never ends.
    [MethodImpl(MethodImplOptions.NoOptimization)]
    private static T CallWithLittleStackLeft<T>(Func<T> call) =>
        RuntimeHelpers.TryEnsureSufficientExecutionStack() ? CallWithLittleStackLeft(call) : call();

    /// <summary>
    /// An item that compares its target. A set compares hash codes before it compares items, so a test of equality
    /// needs hash codes that do not go to the target as well.
    /// </summary>
    private sealed class Link(bool deepHash)
    {
        public object Target { get; set; } = new();

        public override bool Equals(object? obj) => obj is Link other && Target.Equals(other.Target);

        public override int GetHashCode() => deepHash ? Target.GetHashCode() : 0;
    }

    private sealed class KeyedLinks(Link[] items) : ReadOnlyKeyedValueCollection<string, Link>(items)
    {
        protected override string GetKeyForItem(Link item) => "self";
    }
}
