// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Collections that contain themselves have no end to their nesting. Without a check, these tests would end the process.
/// </summary>
public class NestedCollectionTests
{
    private static readonly Dictionary<string, Func<object>> s_kinds = new()
    {
        ["ValueCollection"] = () => new ValueCollection<Link>(),
        ["ReadOnlyValueCollection"] = () => new ReadOnlyValueCollection<Link>(),
        ["ValueSet"] = () => new ValueSet<Link>(),
        ["ReadOnlyValueSet"] = () => new ReadOnlyValueSet<Link>(),
        ["ValueDictionary"] = () => new ValueDictionary<string, Link>(),
        ["ReadOnlyValueDictionary"] = () => new ReadOnlyValueDictionary<string, Link>(),
        ["ReadOnlySortedValueDictionary"] = () => new ReadOnlySortedValueDictionary<string, Link>(),
        ["ReadOnlyKeyedValueCollection"] = () => new KeyedLinks(),
    };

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
        var empty = s_kinds[kind]();
        var otherEmpty = s_kinds[kind]();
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
        var collection = s_kinds[kind]();
        var link = new Link(collection, deepHash);
        if (collection is IDictionary<string, Link> dictionary)
        {
            dictionary.Add("self", link);
        }
        else
        {
            ((ICollection<Link>)collection).Add(link);
        }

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
