// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Assigns colors, patterns and marker shapes in first appearance order, before drawing any panel.</summary>
internal sealed class SeriesIndex(bool shared, ImmutableArray<PlotDiagnostic>.Builder faults)
{
    private readonly Dictionary<(bool Explicit, string Key), (int Index, string Panel, Layer Layer)> _entries = [];
    private int _next;

    /// <summary>Returns the number of the layer's series, or null for a rule without a title, which is not a series.</summary>
    public int? Index(string panel, Layer layer)
    {
        if (string.IsNullOrWhiteSpace(layer.Title))
        {
            return layer.Data.IsRule ? null : _next++;
        }

        // Generated keys identify positions within a panel. They say nothing about the identity of a series.
        var byKey = shared && layer.HasOwnKey;
        var key = byKey ? layer.Key! : layer.Title;
        if (!_entries.TryGetValue((byKey, key), out var first))
        {
            _entries.Add((byKey, key), (_next, panel, layer));
            return _next++;
        }

        if (shared && (layer.Title != first.Layer.Title || layer.Style != first.Layer.Style))
        {
            faults.Add(new(PlotDiagnosticCode.InvalidData,
                $"Series '{MessageText.Describe(key)}' in panels '{first.Panel}' and '{panel}' needs the same title and style for a shared legend.",
                panel, layer.Key, "legend"));
        }

        return first.Index;
    }
}

internal sealed partial class ScalePreparation
{
    private bool _reversed = axis?.Reversed ?? false;

    private string PanelKey => panel;

    /// <summary>Gets the limits that the caller fixed. After <see cref="Share"/> it is the range of the whole group.</summary>
    public PreparedDomain? FixedLimits => _limits;

    private bool Specified => axis is not null || _numeric || IsCategorical;

    /// <summary>Unites observations before single-value padding or margins. A panel with no data or axis can inherit any scale.</summary>
    public static void Share(ScalePreparation[] group)
    {
        // Prefer a declared order over a category axis that has no levels yet.
        var first = group.FirstOrDefault(scale => scale._keys is not null) ?? group.FirstOrDefault(scale => scale.Specified);
        if (first is null || group.Length == 1)
        {
            return;
        }

        var fixedScale = group.FirstOrDefault(scale => scale._limits is not null);
        var fixedLimits = fixedScale?._limits;
        var tickScale = group.FirstOrDefault(scale => scale._ticks is not null);
        var marginScale = fixedScale is null && !first.IsCategorical
            ? group.FirstOrDefault(scale => scale._margin is not null)
            : null;
        foreach (var scale in group)
        {
            if (!scale.Specified)
            {
                continue;
            }

            if (!first.Matches(scale))
            {
                scale.Conflict(first, PlotDiagnosticCode.AxisTypeMismatch, "the same scale kind, category keys, order and labels");
                continue;
            }

            if (scale._reversed != first._reversed)
            {
                scale.Conflict(first, PlotDiagnosticCode.InvalidData, "the same direction");
            }
            else if (scale._limits is not null && fixedScale is not null && scale._limits != fixedScale._limits)
            {
                scale.Conflict(fixedScale, PlotDiagnosticCode.InvalidData, "the same fixed limits");
            }
            else if (scale._margin is not null && marginScale is not null && scale._margin != marginScale._margin)
            {
                scale.Conflict(marginScale, PlotDiagnosticCode.InvalidData, "the same margin");
            }
            else if (scale._ticks is not null && tickScale is not null && scale._ticks != tickScale._ticks)
            {
                scale.Conflict(tickScale, PlotDiagnosticCode.InvalidData, "the same tick positions and labels");
            }

            // Both fixed limits have the same type. As for equal data limits, one binary float
            // is enough to use short text, regardless of which panel comes first.
            if (scale._limits is { StartFromDouble: true } typed && typed == fixedLimits)
            {
                fixedLimits = typed;
            }

            if (scale._smallest is { } low && scale._largest is { } high)
            {
                first.Include(low, scale._smallestFromDouble, scale._smallestIsBaseline);
                first.Include(high, scale._largestFromDouble, scale._largestIsBaseline);
                first._hasOnlyIntegers &= scale._hasOnlyIntegers;
            }
        }

        // The margin belongs to the united range, so add it once here. Finish uses the limits of a shared axis as they are.
        first._margin = marginScale?._margin;
        var limits = fixedLimits ?? first.FindTypedLimits();
        var hasCounts = group.Any(scale => scale._hasCounts);
        var hasOtherLayers = group.Any(scale => scale._hasOtherLayers);
        foreach (var scale in group)
        {
            scale._kind = first._kind;
            scale._categories = first._categories;
            scale._reversed = first._reversed;
            scale._limits = limits;
            scale._ticks = tickScale?._ticks;
            scale._hasCounts = hasCounts;
            scale._hasOtherLayers = hasOtherLayers;
        }
    }

    /// <summary>Gives a group one title, for a guide that is drawn once. Panels with a shared axis each draw their own title.</summary>
    /// <remarks>
    /// A title that the caller set comes before the name of a column. Without one, the columns of the whole group follow the rule
    /// for a single axis, so different names give no title.
    /// </remarks>
    public static void ShareTitle(ScalePreparation[] group)
    {
        var titled = group.FirstOrDefault(scale => scale._title is not null);
        foreach (var scale in group.Where(scale => scale._title is not null && scale._title != titled!._title))
        {
            scale.Conflict(titled!, PlotDiagnosticCode.InvalidData, "the same title");
        }

        var first = group[0];
        foreach (var scale in group)
        {
            first.AddName(scale._columnName);
            first._hasSeveralNames |= scale._hasSeveralNames;
        }

        foreach (var scale in group)
        {
            (scale._title, scale._columnName, scale._hasSeveralNames) = (titled?._title, first._columnName, first._hasSeveralNames);
        }
    }

    private bool Matches(ScalePreparation other)
    {
        if (_matchesKeys is not null)
        {
            return other._keys is null
                ? other._kind is ScaleKind.Category or ScaleKind.Ordinal
                : _kind == other._kind && _matchesKeys(other._keys) && _categories.SequenceEqual(other._categories);
        }

        return _kind == other._kind;
    }

    /// <summary>Reports a setting in which this panel differs from an earlier one that shares the scale.</summary>
    public void Conflict(ScalePreparation first, PlotDiagnosticCode code, string requirement) =>
        Report(code, $"Panels '{first.PanelKey}' and '{panel}' need {requirement} to share the {Place}.");
}
