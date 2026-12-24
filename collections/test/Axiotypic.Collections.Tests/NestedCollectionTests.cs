// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Collections that contain themselves have no end to their nesting. Without a check, these tests would end the process.
/// </summary>
public class NestedCollectionTests
{
    // Each function returns a new collection that contains itself inside a link. The argument is Link's second one.
    private static readonly Dictionary<string, Func<bool, object>> s_kinds = new()
    {
        ["ValueCollection"] = deepHash => Filled(new ValueCollection<Link>(), deepHash),
        ["ReadOnlyValueCollection"] = deepHash => Filled(new ReadOnlyValueCollection<Link>(), deepHash),
        ["ValueSet"] = deepHash => Filled(new ValueSet<Link>(), deepHash),
        ["ReadOnlyValueSet"] = deepHash => Filled(new ReadOnlyValueSet<Link>(), deepHash),
        ["ValueDictionary"] = deepHash => FilledDictionary(new ValueDictionary<string, Link>(), deepHash),
        ["ReadOnlyValueDictionary"] = deepHash => FilledDictionary(new ReadOnlyValueDictionary<string, Link>(), deepHash),
        ["ReadOnlySortedValueDictionary"] = deepHash => FilledDictionary(new ReadOnlySortedValueDictionary<string, Link>(), deepHash),
        ["ReadOnlyKeyedValueCollection"] = deepHash => Filled(new KeyedLinks(), deepHash),
    };

    public static TheoryData<string> Kinds => [.. s_kinds.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Equality_rejects_nesting_that_is_too_deep(string kind)
    {
        var left = s_kinds[kind](false);
        var right = s_kinds[kind](false);

        _ = Assert.Throws<InsufficientExecutionStackException>(() => left.Equals(right));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Hashing_rejects_nesting_that_is_too_deep(string kind)
    {
        var collection = s_kinds[kind](true);

        _ = Assert.Throws<InsufficientExecutionStackException>(() => collection.GetHashCode());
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

    private static ICollection<Link> Filled(ICollection<Link> collection, bool deepHash)
    {
        collection.Add(new(collection, deepHash));
        return collection;
    }

    private static IDictionary<string, Link> FilledDictionary(IDictionary<string, Link> dictionary, bool deepHash)
    {
        dictionary.Add("self", new(dictionary, deepHash));
        return dictionary;
    }

    /// <summary>
    /// An item that compares its target. A set compares hash codes before it compares items, so a test of equality
    /// needs hash codes that do not go to the target as well.
    /// </summary>
    private sealed class Link(object target, bool deepHash)
    {
        private readonly object _target = target;

        public override bool Equals(object? obj) => obj is Link other && _target.Equals(other._target);

        public override int GetHashCode() => deepHash ? _target.GetHashCode() : 0;
    }

    private sealed class KeyedLinks : ReadOnlyKeyedValueCollection<string, Link>
    {
        protected override string GetKeyForItem(Link item) => "self";
    }
}
