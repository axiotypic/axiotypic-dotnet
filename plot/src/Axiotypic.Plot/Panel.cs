// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>An ordered list of layers that share a horizontal and a vertical axis.</summary>
/// <remarks>
/// <para>
/// A panel never changes, and threads can share one. Each method returns a new panel that shares the layers it keeps. Two
/// panels are equal when they have equal layers in the same order, equal axes and the same settings.
/// </para>
/// <para>
/// Each layer has its own key. A layer without one gets <c>layer-1</c> as the first layer, <c>layer-2</c> as the second,
/// and so on. If an earlier layer has that key, the next free number is used. A default key belongs to one panel. The same
/// layer can get another one when it is added to another panel.
/// </para>
/// </remarks>
public sealed class Panel : IContentSource
{
    private Panel(
        ImmutableArray<Layer> layers, Axis? x, Axis? y, BarLayout barLayout = BarLayout.Overlay, bool equalUnits = false,
        ColorScale? colorScale = null)
    {
        Layers = layers;
        X = x;
        Y = y;
        BarLayout = barLayout;
        EqualUnits = equalUnits;
        ColorScale = colorScale;
    }

    /// <summary>Gets the layers in paint order. The last one is on top. Each has a key.</summary>
    public ImmutableArray<Layer> Layers { get; }

    /// <summary>Gets the horizontal axis that <see cref="WithX"/> set, or null when there is none.</summary>
    /// <remarks>
    /// <para>
    /// A panel without an axis of its own takes one from its data, or from a panel that shares the axis, when the figure is prepared.
    /// This property does not read the data and does not change then. For the scale that a figure drew, see
    /// <see cref="PanelLayout.X"/>.
    /// </para>
    /// <para>
    /// To change one setting and keep the others, call a method of this axis and give the result to <see cref="WithX"/>.
    /// </para>
    /// </remarks>
    public Axis? X { get; }

    /// <summary>Gets the vertical axis that <see cref="WithY"/> set, or null when there is none.</summary>
    /// <remarks>See <see cref="X"/>, which follows the same rules.</remarks>
    public Axis? Y { get; }

    /// <summary>Gets how the panel arranges bars and counts. The default is <see cref="BarLayout.Overlay"/>.</summary>
    public BarLayout BarLayout { get; }

    /// <summary>Gets whether one unit has the same length on the page on both axes.</summary>
    internal bool EqualUnits { get; }

    /// <summary>Gets the color scale that the caller set, or null for the default.</summary>
    internal ColorScale? ColorScale { get; }

    /// <summary>Makes a panel from layers in paint order. A panel can start with no layers.</summary>
    /// <exception cref="ArgumentException">A layer is null, or two layers have the same key.</exception>
    public static Panel Create(params ReadOnlySpan<Layer> layers)
    {
        // A single layer has no earlier key to check.
        if (layers.Length == 1 && layers[0] is { } single)
        {
            return new([single.HasOwnKey ? single : single.WithDefaultKey("layer-1")], null, null);
        }

        var keyed = ImmutableArray.CreateBuilder<Layer>(layers.Length);
        var positions = new Dictionary<string, int>(layers.Length, StringComparer.Ordinal);
        Func<string, bool> inUse = positions.ContainsKey;
        var nextNumber = 1;
        foreach (var layer in layers)
        {
            if (layer is null)
            {
                throw new ArgumentException($"Layer {keyed.Count + 1} is null.", nameof(layers));
            }

            // Every smaller number is already in use or below this layer's place.
            nextNumber = Math.Max(nextNumber, keyed.Count + 1);
            var added = layer.HasOwnKey ? layer : layer.WithDefaultKey(NextKey(ref nextNumber, inUse));
            if (!positions.TryAdd(added.Key!, keyed.Count))
            {
                throw UsedTwice(added.Key!, positions[added.Key!], keyed.Count, nameof(layers));
            }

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
        if (!layer.HasOwnKey)
        {
            var nextNumber = Layers.Length + 1;
            var key = DefaultKey(nextNumber++);
            if (IndexOf(key) >= 0)
            {
                // A run of reserved numbers would otherwise scan the panel once per candidate.
                var keys = new HashSet<string>(Layers.Length, StringComparer.Ordinal);
                foreach (var item in Layers)
                {
                    keys.Add(item.Key!);
                }

                key = NextKey(ref nextNumber, keys.Contains);
            }

            layer = layer.WithDefaultKey(key);
        }
        else if (IndexOf(layer.Key!) is >= 0 and var used)
        {
            throw UsedTwice(layer.Key!, used, Layers.Length, nameof(layer));
        }

        return new(Layers.Add(layer), X, Y, BarLayout, EqualUnits, ColorScale);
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
        var index = IndexOf(key);
        if (index < 0)
        {
            var keys = NameList.Describe(Layers.Select(item => item.Key!), Layers.Length);
            throw new ArgumentException(
                $"The panel has no layer with the key '{MessageText.Describe(key)}'. {(keys.Length == 0 ? "It has no layers." : $"Its keys are {keys}.")}",
                nameof(key));
        }

        if (!layer.HasOwnKey)
        {
            layer = layer.WithKeyOf(Layers[index]);
        }
        else if (IndexOf(layer.Key!) is >= 0 and var used && used != index)
        {
            throw UsedTwice(layer.Key!, used, index, nameof(layer));
        }

        return new(Layers.SetItem(index, layer), X, Y, BarLayout, EqualUnits, ColorScale);
    }

    /// <summary>Returns a panel with this horizontal axis in place of any earlier one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public Panel WithX(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(Layers, axis, Y, BarLayout, EqualUnits, ColorScale);
    }

    /// <summary>Returns a panel with this vertical axis in place of any earlier one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is null.</exception>
    public Panel WithY(Axis axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new(Layers, X, axis, BarLayout, EqualUnits, ColorScale);
    }

    /// <summary>Returns a panel with this scale for the numbers that color its layers, in place of any earlier one.</summary>
    /// <remarks>
    /// All layers of a panel use one scale. It has no effect on a panel without color values and heat maps, unless the panel shares
    /// it with others. See <see cref="Layer.WithColorValues{T}(Column{T})"/> and <see cref="Figure.WithSharedColorScale"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="scale"/> is null.</exception>
    public Panel WithColorScale(ColorScale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return new(Layers, X, Y, BarLayout, EqualUnits, scale);
    }

    /// <summary>Chooses how the panel arranges bars and counts. Other layers keep their positions.</summary>
    /// <remarks>The setting applies to layers added later as well. Categories must agree in key and order.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The layout is unknown.</exception>
    public Panel WithBarLayout(BarLayout layout)
    {
        if (!Enum.IsDefined(layout))
        {
            throw new ArgumentOutOfRangeException(nameof(layout), layout, "Choose a known bar layout.");
        }

        return new(Layers, X, Y, layout, EqualUnits, ColorScale);
    }

    /// <summary>Gives one unit of the horizontal axis and one unit of the vertical axis the same length on the page.</summary>
    /// <remarks>
    /// <para>
    /// A reader can then compare distances in any direction. The plot area becomes narrower or lower and moves to the middle of the
    /// space that it had. The limits stay the same, so the setting hides no value and adds none.
    /// </para>
    /// <para>
    /// Both axes must be linear. Another kind of axis gives <see cref="PlotDiagnosticCode.AxisTypeMismatch"/> when the figure is
    /// prepared. If the limits leave one axis too short for its labels, layout reports
    /// <see cref="PlotDiagnosticCode.NotEnoughSpace"/>.
    /// </para>
    /// <para>
    /// Panels that share an axis keep plot areas of the same length along it. So all panels that share an axis with this one, directly
    /// or through another panel, can become smaller.
    /// </para>
    /// </remarks>
    /// <param name="equal">False to let each axis fill the space again, which is the default for a panel.</param>
    public Panel WithEqualUnits(bool equal = true) => new(Layers, X, Y, BarLayout, equal, ColorScale);

    /// <summary>Describes the panel as a figure of its own, which has no title.</summary>
    /// <inheritdoc cref="Figure.ToContent(ContentOptions)"/>
    public RichContent ToContent(ContentOptions options) => Figure.Single(this).ToContent(options);

    /// <summary>Writes the summary of the panel as text. If the panel has problems, writes those instead.</summary>
    /// <remarks>This prepares the panel, which reads every value. It does not lay the panel out.</remarks>
    public override string ToString() => Figure.Single(this).ToString();

    /// <summary>Says whether another panel has equal layers in the same order, equal axes and the same settings.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Panel other
                && Equals(X, other.X)
                && Equals(Y, other.Y)
                && BarLayout == other.BarLayout
                && EqualUnits == other.EqualUnits
                && Equals(ColorScale, other.ColorScale)
                && Layers.AsSpan().SequenceEqual(other.Layers.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(X);
        hash.Add(Y);
        hash.Add(BarLayout);
        hash.Add(EqualUnits);
        hash.Add(ColorScale);
        foreach (var layer in Layers)
        {
            hash.Add(layer);
        }

        return hash.ToHashCode();
    }

    private static string DefaultKey(int number) => string.Create(CultureInfo.InvariantCulture, $"layer-{number}");

    private static string NextKey(ref int nextNumber, Func<string, bool> inUse)
    {
        string key;
        do
        {
            key = DefaultKey(nextNumber++);
        }
        while (inUse(key));

        return key;
    }

    private int IndexOf(string key)
    {
        for (var i = 0; i < Layers.Length; i++)
        {
            if (Layers[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    private static ArgumentException UsedTwice(string key, int first, int second, string parameter)
    {
        return new(
            $"Layers {Math.Min(first, second) + 1} and {Math.Max(first, second) + 1} both have the key '{MessageText.Describe(key)}'. " +
            $"Give each layer of a panel its own key with {nameof(Layer.WithKey)}.",
            parameter);
    }
}
