// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// An ordered sequence of values with lookup by key. Equality compares values in insertion order and ignores keys.
/// </summary>
/// <remarks>
/// Enumeration, <see cref="CopyTo"/>, <see cref="Keys"/> and JSON follow the order in which the items were added.
/// A copy keeps the order of its source.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// A derived class cannot override this equality. To compare by another rule, use an <see cref="IEqualityComparer{T}"/>.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// All interface members that would change the collection throw <see cref="NotSupportedException"/>.
/// For JSON, register <see cref="JsonKeyedValueCollectionConverter{TCollection,TKey,TValue}"/> for the concrete type.
/// </remarks>
public abstract class ReadOnlyKeyedValueCollection<TKey, TValue>
    : ICollection<TValue>,
      IReadOnlyCollection<TValue>,
      IEquatable<ReadOnlyKeyedValueCollection<TKey, TValue>>
    where TKey : notnull
{
    // The values are also the sequence, so the order of the entries must be part of the type's contract. That of
    // Dictionary<TKey, TValue> is unspecified.
    private readonly OrderedDictionary<TKey, TValue> _dictionary;

    // Null if the keys come from GetKeyForItem.
    private readonly Func<TValue, TKey>? _keySelector;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyKeyedValueCollection{TKey, TValue}"/>.
    /// </summary>
    protected ReadOnlyKeyedValueCollection()
    {
        _dictionary = [];
    }

    /// <summary>
    /// Initializes an empty read-only collection.
    /// </summary>
    /// <param name="isReadOnly">Retained for compatibility. Both values create a read-only collection.</param>
    protected ReadOnlyKeyedValueCollection(bool isReadOnly) : this()
    {
    }

    /// <summary>
    /// Copies the keys and values of a collection of the same runtime type. For other sources,
    /// derives each key with <see cref="GetKeyForItem"/>.
    /// </summary>
    /// <remarks>
    /// Use this constructor to keep the keys of a collection of the same type, or if <see cref="GetKeyForItem"/> uses
    /// nothing that the derived constructor sets. Otherwise, pass a key selector. A copy of the same type also keeps
    /// the selector of its source, if it has one.
    /// </remarks>
    /// <exception cref="ArgumentException">Two items have the same key.</exception>
    protected ReadOnlyKeyedValueCollection(IEnumerable<TValue> list)
    {
        ArgumentNullException.ThrowIfNull(list);

        // A copy constructor may still need to initialize the selector after this constructor returns.
        if (list is ReadOnlyKeyedValueCollection<TKey, TValue> other && other.GetType() == GetType())
        {
            _dictionary = new(other._dictionary);
            _keySelector = other._keySelector;
        }
        else
        {
            _dictionary = CreateIndex(list, GetKeyForItem);
        }
    }

    /// <summary>
    /// Copies the items and derives each key with <paramref name="keySelector"/>, even if the source has the same type.
    /// </summary>
    /// <remarks>
    /// The collection keeps the selector. <see cref="Contains"/> and
    /// <see cref="JsonKeyedValueCollectionConverter{TCollection,TKey,TValue}"/> use it too, and nothing in this class
    /// then calls <see cref="GetKeyForItem"/>. Give both the same rule, so that derived classes can call either.
    /// The selector can use the arguments of the derived constructor, which has not run yet.
    /// <para>
    /// If a class derives from one that passes a selector, overriding <see cref="GetKeyForItem"/> there does not change
    /// the keys. To let it choose them, give the class between them a constructor that takes a selector.
    /// </para>
    /// <para>
    /// JSON holds only the items. The converter creates the collection with its parameterless constructor and uses the
    /// selector that this constructor passes, not that of the collection that was written.
    /// </para>
    /// <para>
    /// The collection and its copies keep everything that the selector refers to in memory. To use a value from another
    /// collection, such as a prefix, copy the value to a parameter first, so that the selector does not hold the
    /// collection.
    /// </para>
    /// </remarks>
    /// <param name="items">The items, in order.</param>
    /// <param name="keySelector">Returns the key of an item. It must always return the same key for the same item.</param>
    /// <exception cref="ArgumentNullException">
    /// An argument is null, or the selector returns null. The second case names <paramref name="keySelector"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Two items have the same key.</exception>
    /// <example>
    /// <code language="csharp">
    /// using System.Globalization;
    /// using Axiotypic.Collections.Generic;
    ///
    /// public sealed class Codes : ReadOnlyKeyedValueCollection&lt;string, int&gt;
    /// {
    ///     private readonly string prefix;
    ///
    ///     public Codes(IEnumerable&lt;int&gt; items, string prefix) : base(items, item =&gt; Key(prefix, item))
    ///         =&gt; this.prefix = prefix;
    ///
    ///     protected override string GetKeyForItem(int item) =&gt; Key(prefix, item);
    ///
    ///     // The key of an item must not change with the current culture.
    ///     private static string Key(string prefix, int item) =&gt; prefix + item.ToString(CultureInfo.InvariantCulture);
    /// }
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Collections.Generic
    ///
    /// type Codes(items: seq&lt;int&gt;, prefix: string) =
    ///     inherit ReadOnlyKeyedValueCollection&lt;string, int&gt;(items, fun item -&gt; prefix + string item)
    ///     override _.GetKeyForItem item = prefix + string item
    /// </code>
    /// </example>
    protected ReadOnlyKeyedValueCollection(IEnumerable<TValue> items, Func<TValue, TKey> keySelector)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(keySelector);
        _keySelector = keySelector;
        _dictionary = CreateIndex(items, item => keySelector(item)
            ?? throw new ArgumentNullException(nameof(keySelector), "The key selector returned null."));
    }

    private static OrderedDictionary<TKey, TValue> CreateIndex(IEnumerable<TValue> items, Func<TValue, TKey> keySelector)
    {
        var index = new OrderedDictionary<TKey, TValue>(items.TryGetNonEnumeratedCount(out var count) ? count : 0);
        foreach (var item in items)
        {
            index.Add(keySelector(item), item);
        }

        return index;
    }

    // A derived key selector can depend on fields initialized by its parameterless constructor.
    // Only the JSON converter calls this, and it decides which exception reports the index of an item with a repeated
    // key. An exception from the selector passes through.
    internal static TCollection FromItems<TCollection>(IEnumerable<TValue> items, Func<IEnumerable<TValue>, int, Exception> repeatedKey)
        where TCollection : ReadOnlyKeyedValueCollection<TKey, TValue>, new()
    {
        var collection = new TCollection();
        var index = 0;
        foreach (var item in items)
        {
            if (!collection._dictionary.TryAdd(collection.KeyOf(item), item))
            {
                throw repeatedKey(items, index);
            }

            index++;
        }

        return collection;
    }

    /// <inheritdoc/>
    public int Count => _dictionary.Count;

    /// <summary>
    /// Gets the value associated with the specified key.
    /// </summary>
    public TValue this[TKey key] => _dictionary[key];

    /// <summary>
    /// Gets a read-only collection of the keys, in the order of their items.
    /// </summary>
    public IReadOnlyCollection<TKey> Keys => field ??= new DictionaryView<TKey>(_dictionary.Keys);

    /// <summary>
    /// When implemented in a derived class, returns the key for the specified item.
    /// </summary>
    /// <remarks>
    /// When deriving keys, the constructor that takes only a sequence calls this method before the derived constructor
    /// body runs. A field that the body sets still has its default value then. Pass a key selector to the constructor to
    /// avoid this. This class does not call the method for a collection that has a selector.
    /// </remarks>
    protected abstract TKey GetKeyForItem(TValue item);

    private TKey KeyOf(TValue item) => _keySelector is { } selector ? selector(item) : GetKeyForItem(item);

    /// <summary>
    /// Attempts to get the item associated with the specified key.
    /// </summary>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue item)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _dictionary.TryGetValue(key, out item);
    }

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.

    bool ICollection<TValue>.IsReadOnly => true;

    void ICollection<TValue>.Add(TValue item)
    {
        throw ReadOnlyGuard.Error();
    }

    void ICollection<TValue>.Clear()
    {
        throw ReadOnlyGuard.Error();
    }

    bool ICollection<TValue>.Remove(TValue item)
    {
        throw ReadOnlyGuard.Error();
    }

#pragma warning restore CA1033

    /// <summary>
    /// Checks for an equal value under the key returned by the key selector or, if the collection has none, by
    /// <see cref="GetKeyForItem"/>. For a null value, searches all values without deriving a key.
    /// </summary>
    public bool Contains(TValue item)
    {
        if (item is null)
        {
            // GetKeyForItem may refuse null, so look for a stored null without it.
            return _dictionary.ContainsValue(item);
        }

        return _dictionary.TryGetValue(KeyOf(item), out var existing)
            && EqualityComparer<TValue>.Default.Equals(existing, item);
    }

    /// <summary>
    /// Determines whether the collection contains an item with the specified key.
    /// </summary>
    public bool ContainsKey(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _dictionary.ContainsKey(key);
    }

    /// <inheritdoc/>
    public void CopyTo(TValue[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        _dictionary.Values.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public bool Equals(ReadOnlyKeyedValueCollection<TKey, TValue>? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || Count != other.Count)
        {
            return false;
        }

        NestingGuard.EnsureStack<TValue>(Count);
        var left = _dictionary.Values.GetEnumerator();
        var right = other._dictionary.Values.GetEnumerator();
        while (left.MoveNext() && right.MoveNext())
        {
            if (!EqualityComparer<TValue>.Default.Equals(left.Current, right.Current))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public sealed override bool Equals(object? obj)
    {
        return Equals(obj as ReadOnlyKeyedValueCollection<TKey, TValue>);
    }

    /// <summary>
    /// Indicates whether the two collections contain the same sequence of values.
    /// </summary>
    public static bool operator ==(ReadOnlyKeyedValueCollection<TKey, TValue>? left, ReadOnlyKeyedValueCollection<TKey, TValue>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two collections do not contain the same sequence of values.
    /// </summary>
    public static bool operator !=(ReadOnlyKeyedValueCollection<TKey, TValue>? left, ReadOnlyKeyedValueCollection<TKey, TValue>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public sealed override int GetHashCode()
    {
        NestingGuard.EnsureStack<TValue>(Count);
        var hash = new HashCode();

        foreach (var i in _dictionary.Values)
        {
            hash.Add(i);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public IEnumerator<TValue> GetEnumerator()
    {
        return _dictionary.Values.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_dictionary.Values).GetEnumerator();
    }

    /// <summary>
    /// Creates a mutable copy of the dictionary. The order of its entries is unspecified.
    /// </summary>
    public Dictionary<TKey, TValue> ToDictionary()
    {
        return new(_dictionary);
    }
}
