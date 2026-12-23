// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A mark and its data. Make one with a method of <see cref="Mark"/>.</summary>
/// <remarks>
/// A layer never changes, and threads can share one. Two layers are equal when they draw the same kind of mark from equal
/// data, with the same title and key, and the caller chose both keys or neither. A panel can replace a key that it chose.
/// </remarks>
public sealed class Layer
{
    // Says that a panel chose the key. Another panel can then choose its own.
    private readonly bool _hasDefaultKey;

    internal Layer(MarkData data)
        : this(data, null, null, false)
    {
    }

    private Layer(MarkData data, string? title, string? key, bool hasDefaultKey)
    {
        Data = data;
        Title = title;
        Key = key;
        _hasDefaultKey = hasDefaultKey;
    }

    /// <summary>Gets the key that names the layer within its panel, or null when it has none yet.</summary>
    /// <remarks>
    /// Every layer in <see cref="Panel.Layers"/> has a key. A panel gives a layer without one a default key.
    /// </remarks>
    public string? Key { get; }

    internal MarkData Data { get; }

    internal string? Title { get; }

    /// <summary>Gets whether the caller chose the key.</summary>
    internal bool HasOwnKey => Key is not null && !_hasDefaultKey;

    /// <summary>Returns a layer with this title and the same data.</summary>
    /// <param name="title">The text that describes the layer to a reader. It can change without changing the key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Layer WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Data, title, Key, _hasDefaultKey);
    }

    /// <summary>Returns a layer with this key and the same data.</summary>
    /// <param name="key">
    /// The name to find the layer by. Each layer in a panel needs its own. Keys that differ only in case are different.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is null, empty or only white space.</exception>
    public Layer WithKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return new(Data, Title, key, false);
    }

    /// <summary>Says whether another layer draws the same mark from equal data, with the same title and key.</summary>
    /// <remarks>
    /// A key that the caller chose differs from the same key when a panel chose it, because another panel keeps only the
    /// first.
    /// </remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Layer other
                && Key == other.Key
                && _hasDefaultKey == other._hasDefaultKey
                && Title == other.Title
                && Data.Equals(other.Data));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Key, _hasDefaultKey, Title, Data);
    }

    internal Layer WithDefaultKey(string key)
    {
        return new(Data, Title, key, true);
    }

    /// <summary>Returns this layer with the key of the layer that it replaces.</summary>
    internal Layer WithKeyOf(Layer replaced)
    {
        return new(Data, Title, replaced.Key, replaced._hasDefaultKey);
    }
}
