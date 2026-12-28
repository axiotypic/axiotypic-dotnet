// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Modeling.Tables;

/// <summary>Immutable coding choices for the factors of a hierarchical count model.</summary>
public sealed class CodingOptions
{
    private readonly Coding _default;
    private readonly ImmutableDictionary<string, (TableAxis Axis, Coding Choice)> _choices;

    private CodingOptions(Coding fallback, ImmutableDictionary<string, (TableAxis, Coding)> choices)
    {
        _default = fallback;
        _choices = choices;
    }

    /// <summary>Gets treatment coding with the first declared key as the reference on every axis.</summary>
    public static CodingOptions Treatment { get; } = new(Coding.Default, ImmutableDictionary<string, (TableAxis, Coding)>.Empty);

    /// <summary>Gets sum coding with the last level contributing minus one to each contrast.</summary>
    public static CodingOptions Sum { get; } = new(Coding.Sum(), ImmutableDictionary<string, (TableAxis, Coding)>.Empty);

    /// <summary>Returns a new choice with a treatment reference or sum coding for one axis.</summary>
    /// <exception cref="ArgumentException">The coding requires an unknown key or a design without an intercept.</exception>
    public CodingOptions With(TableAxis axis, Coding coding)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(coding);
        if (coding.Kind == CodingKind.Indicators)
            throw new ArgumentException("A hierarchical table includes an intercept. Choose treatment or sum coding.", nameof(coding));
        if (coding.Reference is { } key && axis.IndexOfKey(key) < 0)
            throw new ArgumentException($"Unknown reference key for '{axis.Name}'.", nameof(coding));
        return new CodingOptions(_default, _choices.SetItem(axis.Name, (axis, coding)));
    }

    internal ImmutableArray<TableCoding> Bind(CountTable table)
    {
        var result = ImmutableArray.CreateBuilder<TableCoding>(table.Axes.Count);
        var matched = 0;
        foreach (var axis in table.Axes)
        {
            var coding = _default;
            if (_choices.TryGetValue(axis.Name, out var choice))
            {
                if (!axis.SameKeys(choice.Axis))
                    throw new ArgumentException($"Inconsistent ordered levels for '{axis.Name}'.", nameof(table));
                coding = choice.Choice;
                matched++;
            }

            result.Add(new TableCoding(axis, coding));
        }

        if (matched != _choices.Count)
        {
            var missing = _choices.Keys.Except(table.Axes.Select(axis => axis.Name), StringComparer.Ordinal).First();
            throw new ArgumentException($"Unknown coding axis '{missing}'.", nameof(table));
        }

        return result.MoveToImmutable();
    }
}
