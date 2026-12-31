// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>Immutable coding choices for the factors of a hierarchical count model.</summary>
public sealed class CodingOptions
{
    private readonly int? _defaultReference;
    private readonly ImmutableDictionary<string, (TableAxis Axis, int? Reference)> _choices;

    private CodingOptions(int? defaultReference, ImmutableDictionary<string, (TableAxis, int?)> choices)
    {
        _defaultReference = defaultReference;
        _choices = choices;
    }

    /// <summary>Gets treatment coding with the first declared key as the reference on every axis.</summary>
    public static CodingOptions Treatment { get; } = new(0, ImmutableDictionary<string, (TableAxis, int?)>.Empty);

    /// <summary>Gets sum coding with the last level contributing minus one to each contrast.</summary>
    public static CodingOptions Sum { get; } = new(null, ImmutableDictionary<string, (TableAxis, int?)>.Empty);

    /// <summary>Returns a new choice with a treatment reference or sum coding for one axis.</summary>
    /// <remarks>The reference is resolved immediately to a position in the declared level order.</remarks>
    /// <exception cref="ArgumentException">The coding requires an unknown key or a design without an intercept.</exception>
    public CodingOptions With(TableAxis axis, Coding coding)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(coding);
        if (coding.Kind == CodingKind.Indicators)
            throw new ArgumentException("A hierarchical table includes an intercept. Choose treatment or sum coding.", nameof(coding));
        // Keep the declared position, since a separate lookup key can change after this call.
        int? reference = coding.Kind == CodingKind.Sum ? null : coding.Reference is { } key ? axis.IndexOfKey(key) : 0;
        if (reference < 0)
            throw new ArgumentException(
                $"Unknown reference key for '{MessageText.Describe(axis.Name)}'.", nameof(coding));
        return new CodingOptions(_defaultReference, _choices.SetItem(axis.Name, (axis, reference)));
    }

    // Validate the choices against the original table with Bind before taking a margin.
    internal CodingOptions ForMargin(CountTable margin)
    {
        if (_choices.IsEmpty)
            return this;
        var choices = _choices.RemoveRange(_choices.Keys.Except(margin.Axes.Select(axis => axis.Name), StringComparer.Ordinal));
        return choices == _choices ? this : new CodingOptions(_defaultReference, choices);
    }

    internal ImmutableArray<TableCoding> Bind(CountTable table, string parameter)
    {
        var result = ImmutableArray.CreateBuilder<TableCoding>(table.Axes.Count);
        var matched = 0;
        foreach (var axis in table.Axes)
        {
            var reference = _defaultReference;
            if (_choices.TryGetValue(axis.Name, out var choice))
            {
                if (!axis.SameKeys(choice.Axis))
                    throw new ArgumentException(
                        $"Inconsistent ordered levels for '{MessageText.Describe(axis.Name)}'.", parameter);
                reference = choice.Reference;
                matched++;
            }

            result.Add(new TableCoding(axis, reference));
        }

        if (matched != _choices.Count)
        {
            var missing = _choices.Keys.Except(table.Axes.Select(axis => axis.Name), StringComparer.Ordinal).First();
            throw new ArgumentException($"Unknown coding axis '{MessageText.Describe(missing)}'.", parameter);
        }

        return result.MoveToImmutable();
    }
}
