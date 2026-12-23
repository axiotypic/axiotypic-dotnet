// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>An ordered list of layers that share a horizontal and a vertical axis.</summary>
/// <remarks>
/// <para>
/// A panel never changes, and threads can share one. Each method returns a new panel that shares the layers it keeps. Two
/// panels are equal when they have equal layers in the same order, and equal axes.
/// </para>
/// <para>
/// Each layer has its own key. A layer without one gets <c>layer-1</c> as the first layer, <c>layer-2</c> as the second,
/// and so on. If an earlier layer has that key, the next free number is used. A default key belongs to one panel. The same
/// layer can get another one when it is added to another panel.
/// </para>
/// </remarks>
public sealed class Panel
{
    private Panel(ImmutableArray<Layer> layers, Axis? x, Axis? y)
    {
        Layers = layers;
        X = x;
        Y = y;
    }

    /// <summary>Gets the layers in paint order. The last one is on top. Each has a key.</summary>
    public ImmutableArray<Layer> Layers { get; }

    /// <summary>Gets the horizontal axis, or null when it follows from the columns.</summary>
    internal Axis? X { get; }

    /// <summary>Gets the vertical axis, or null when it follows from the columns.</summary>
    internal Axis? Y { get; }

    /// <summary>Makes a panel from layers in paint order. A panel can start with no layers.</summary>
    /// <exception cref="ArgumentException">A layer is null, or two layers have the same key.</exception>
    public static Panel Create(params ReadOnlySpan<Layer> layers)
    {
        var keyed = ImmutableArray.CreateBuilder<Layer>(layers.Length);
        var positions = new Dictionary<string, int>(layers.Length, StringComparer.Ordinal);
        var nextNumber = 1;
        foreach (var layer in layers)
        {
            if (layer is null)
            {
                throw new ArgumentException($"Layer {keyed.Count + 1} is null.", nameof(layers));
            }

            var added = GiveKey(
                layer, keyed.Count, key => positions.GetValueOrDefault(key, -1), ref nextNumber, nameof(layers));
            positions.Add(added.Key!, keyed.Count);
            keyed.Add(added);
        }

        return new(keyed.MoveToImmutable(), null, null);
    }

    /// <summary>Returns a panel with one more layer, painted on top of the others.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is null.</exception>
    /// <exception cref="ArgumentException">The panel already has a layer with the same key.</exception>
    public Panel Add(Layer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var nextNumber = 1;
        return new(
            Layers.Add(GiveKey(layer, Layers.Length, key => IndexOf(Layers, key), ref nextNumber, nameof(layer))), X, Y);
    }

    /// <summary>Returns a panel with another layer in the place of the one that has a key.</summary>
    /// <param name="key">The key of the layer to replace.</param>
    /// <param name="layer">
    /// The new layer. It takes over the key, unless <see cref="Layer.WithKey"/> gave it one of its own.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// No layer has the key, or another layer already has the new layer's own key.
    /// </exception>
    public Panel ReplaceLayer(string key, Layer layer)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(layer);
        var index = IndexOf(Layers, key);
        if (index < 0)
        {
            var keys = string.Join(", ", Layers.Select(item => $"'{item.Key}'"));
            throw new ArgumentException(
                $"The panel has no layer with the key '{key}'. {(keys.Length == 0 ? "It has no layers." : $"Its keys are {keys}.")}",
                nameof(key));
        }

        if (!layer.HasOwnKey)
        {
            layer = layer.WithKeyOf(Layers[index]);
        }
        else if (IndexOf(Layers, layer.Key!) is >= 0 and var used && used != index)
        {
            throw UsedTwice(layer.Key!, used, index, nameof(layer));
        }

        return new(Layers.SetItem(index, layer), X, Y);
    }

    /// <summary>Returns a panel with this horizontal axis in place of any earlier one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public Panel WithX(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(Layers, axis, Y);
    }

    /// <summary>Returns a panel with this vertical axis in place of any earlier one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public Panel WithY(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(Layers, X, axis);
    }

    /// <summary>Says whether another panel has equal layers in the same order, and equal axes.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Panel other
                && Equals(X, other.X)
                && Equals(Y, other.Y)
                && Layers.AsSpan().SequenceEqual(other.Layers.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(X);
        hash.Add(Y);
        foreach (var layer in Layers)
        {
            hash.Add(layer);
        }

        return hash.ToHashCode();
    }

    // Looks only at earlier layers, so adding a layer never changes a key that the caller has seen. Each number below the
    // next one is used or below the layer's place, so a list of many layers tries each number once.
    private static Layer GiveKey(
        Layer layer, int position, Func<string, int> positionOf, ref int nextNumber, string parameter)
    {
        if (layer.HasOwnKey)
        {
            var used = positionOf(layer.Key!);
            return used < 0 ? layer : throw UsedTwice(layer.Key!, used, position, parameter);
        }

        nextNumber = Math.Max(nextNumber, position + 1);
        string key;
        do
        {
            key = string.Create(CultureInfo.InvariantCulture, $"layer-{nextNumber}");
            nextNumber++;
        }
        while (positionOf(key) >= 0);

        return layer.WithDefaultKey(key);
    }

    private static int IndexOf(IReadOnlyList<Layer> layers, string key)
    {
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    private static ArgumentException UsedTwice(string key, int first, int second, string parameter)
    {
        return new(
            $"Layers {Math.Min(first, second) + 1} and {Math.Max(first, second) + 1} both have the key '{key}'. " +
            $"Give each layer of a panel its own key with {nameof(Layer.WithKey)}.",
            parameter);
    }
}
