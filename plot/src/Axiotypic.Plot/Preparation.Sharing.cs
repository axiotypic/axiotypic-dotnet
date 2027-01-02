// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Assigns colors, patterns and marker shapes in first appearance order, before drawing any panel.</summary>
internal sealed class SeriesIndex(bool shared, ImmutableArray<PlotDiagnostic>.Builder faults)
{
    private readonly Dictionary<(bool Explicit, string Key), Series> _entries = [];
    private readonly HashSet<(int Color, int Look)> _taken = [];
    private int _next;

    /// <summary>Returns the number of the layer's series, or null for text, a heat map or a rule without a title, which are not series.</summary>
    /// <param name="panel">The key of the panel.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="look">The number of the default marker, dashes and fill pattern. It is 0, the plainest, for text, a heat map and a layer without a title.</param>
    public int? Index(string panel, Layer layer, out int look)
    {
        look = 0;
        if (layer.Data.IsText || layer.Data.IsHeatMap)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(layer.Title))
        {
            // No legend names this layer, so a style would tell a reader nothing. Its color still tells it from the others.
            return layer.Data.IsRule ? null : _next++;
        }

        // Generated keys identify positions within a panel. They say nothing about the identity of a series.
        var byKey = shared && layer.HasOwnKey;
        var key = byKey ? layer.Key! : layer.Title;
        if (!_entries.TryGetValue((byKey, key), out var series))
        {
            var color = _next++;
            _entries.Add((byKey, key), series = new(color, ChooseLook(color % PanelPainter.ColorCount)));
        }

        if (shared && series.Add(panel, layer) is { } other)
        {
            faults.Add(new(PlotDiagnosticCode.InvalidData,
                $"Series '{MessageText.Describe(key)}' in panels '{other}' and '{panel}' needs the same title and style for a shared legend.",
                panel, layer.Key, "legend"));
        }

        look = series.Look;
        return series.Index;
    }

    /// <summary>Chooses the look of the next titled series, so that it differs from each earlier one in color or in look.</summary>
    /// <remarks>
    /// The first six series differ in look alone. The looks then start again one further on, because the colors start again too. An
    /// untitled layer takes a color and no look, so the two can fall out of step. A pair that is taken then moves on to the next look.
    /// Each color comes six times in the first 36 layers and has six looks, so the series among those layers always differ.
    /// </remarks>
    private int ChooseLook(int color)
    {
        const int Count = PanelPainter.LookCount;
        var place = _entries.Count;
        var first = ((place % Count) + (place / Count)) % Count;
        for (var i = 0; i < Count; i++)
        {
            var look = (first + i) % Count;
            if (_taken.Add((color, look)))
            {
                return look;
            }
        }

        return first;
    }

    /// <summary>One series, with the first of its layers that can use each setting.</summary>
    private sealed class Series(int index, int look)
    {
        private (string Panel, Layer Layer)? _first;
        private (string Panel, Layer Layer)? _marked;
        private (string Panel, Layer Layer)? _colored;
        private (string Panel, Layer Layer)? _dashed;
        private (string Panel, Layer Layer)? _patterned;

        public int Index => index;

        public int Look => look;

        /// <summary>Adds a layer, and returns the panel of an earlier one that it cannot share a legend sample with, or null.</summary>
        /// <remarks>
        /// A line has no marker and points have no dashes or line width, so those settings count only between two layers that can use
        /// them. They are compared as they will be drawn, as in <see cref="LegendEntry"/>, so a choice that repeats the default changes nothing.
        /// </remarks>
        public string? Add(string panel, Layer layer)
        {
            var data = layer.Data;
            return Check(ref _first, true, layer => (layer.Title, layer.Style.TakeCommon()))
                ?? Check(ref _marked, data.SupportsMarker, layer => (PanelPainter.Shape(layer.Style, look), PanelPainter.MarkerSize(layer.Style)))
                ?? Check(ref _colored, data.SupportsMarker, layer => layer.ColorValues is not null)
                ?? Check(ref _dashed, data.SupportsStroke, layer => (PanelPainter.Dashes(layer.Style, look), PanelPainter.LineWidth(layer.Style)))
                ?? Check(ref _patterned, data.SupportsPattern, layer => PanelPainter.Pattern(layer.Style, look));

            string? Check<T>(ref (string Panel, Layer Layer)? first, bool applies, Func<Layer, T> read)
            {
                if (!applies)
                {
                    return null;
                }

                first ??= (panel, layer);
                return EqualityComparer<T>.Default.Equals(read(first.Value.Layer), read(layer)) ? null : first.Value.Panel;
            }
        }
    }
}

internal sealed partial class ScalePreparation
{
    private bool _reversed = axis?.IsReversed ?? false;
    private bool _startsAtTop;
    private SharedTicks? _sharedTicks;
    private SharedTicks? _sharedMinorTicks;

    private TickRequest? Ticks => _sharedTicks?.Request ?? axis?.Ticks;

    private TickRequest? MinorTicks => _sharedMinorTicks?.Request ?? axis?.MinorTicks;

    private sealed record SharedTicks(TickRequest Request, ImmutableArray<TickPosition>? Positions);

    // A conflict can pair a tick request with another kind of scale, such as logarithmic ticks with a zero limit.
    private SharedTicks? ProjectSharedTicks(TickRequest? shared, PreparedDomain? limits) =>
        faults.Count == 0 && shared is { } request
            ? new(request, limits is null ? null : request.Project(limits, _kind, cancellation))
            : null;

    /// <summary>Puts the first category at the top, as in a printed table. An axis that the caller reversed then starts at the bottom.</summary>
    public void StartAtTop()
    {
        if (!_startsAtTop)
        {
            _startsAtTop = true;
            _reversed = !_reversed;
        }
    }

    // Only panels share axes.
    private string PanelKey => panel!;

    private PreparationCancellation Cancellation => cancellation;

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

        // The rows of a heat map set the direction for the panels beside it.
        if (group.Any(scale => scale._startsAtTop))
        {
            foreach (var scale in group)
            {
                scale.StartAtTop();
            }
        }

        const string SameScale = "the same scale kind, category keys, order and labels";
        var labels = first._labels;
        var fixedScale = group.FirstOrDefault(scale => scale._limits is not null);
        var fixedLimits = fixedScale?._limits;
        var tickScale = group.FirstOrDefault(scale => scale.Ticks is not null);
        var minorScale = group.FirstOrDefault(scale => scale.MinorTicks is not null);
        var formatScale = group.FirstOrDefault(scale => scale._format is not null);
        var marginScale = fixedScale is null && !first.IsCategorical
            ? group.FirstOrDefault(scale => scale._margin is not null)
            : null;
        foreach (var scale in group)
        {
            scale.Cancellation.Check();
            if (!scale.Specified)
            {
                continue;
            }

            if (!first.Matches(scale))
            {
                scale.Conflict(first, PlotDiagnosticCode.AxisTypeMismatch, SameScale);
                continue;
            }

            if (labels is not null && scale._labels is not null)
            {
                if (labels.Merge(scale._labels, scale.Cancellation) is not { } merged)
                {
                    // The conflict can be with a later panel than the first. Two sets of labels agree with a third only if all pairs agree.
                    var other = group.First(other =>
                        other._labels is not null && first.Matches(other) && other._labels.Merge(scale._labels, scale.Cancellation) is null);
                    scale.Conflict(other, PlotDiagnosticCode.AxisTypeMismatch, SameScale);
                    continue;
                }

                labels = merged;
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
            else if (scale.Ticks is { } ticks && tickScale is not null && ticks != tickScale.Ticks)
            {
                scale.Conflict(tickScale, PlotDiagnosticCode.InvalidData, "the same tick positions and labels");
            }
            else if (scale.MinorTicks is { } minor && minorScale is not null && minor != minorScale.MinorTicks)
            {
                scale.Conflict(minorScale, PlotDiagnosticCode.InvalidData, "the same minor tick positions");
            }
            else if (scale == minorScale && scale.Ticks is null && tickScale?.Ticks is { } major
                && scale.MinorTicks!.FindShared(major, scale.Cancellation) is not null)
            {
                // A panel that sets both kinds has already compared its own.
                scale.Conflict(tickScale, PlotDiagnosticCode.InvalidData, "different positions for major and minor ticks");
            }
            else if (scale._format is not null && formatScale is not null && !scale._format.Equals(formatScale._format))
            {
                scale.Conflict(formatScale, PlotDiagnosticCode.InvalidData, "the same tick format");
            }
            else if (scale == formatScale && tickScale?.Ticks?.Literal == true)
            {
                scale.Conflict(tickScale, PlotDiagnosticCode.InvalidData, "either literal tick labels or a tick format, not both,");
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
        var sharedTicks = tickScale?.ProjectSharedTicks(tickScale.Ticks, limits);
        var sharedMinorTicks = minorScale?.ProjectSharedTicks(minorScale.MinorTicks, limits);
        var hasSingles = group.Any(scale => scale._hasSingles);
        var hasCounts = group.Any(scale => scale._hasCounts);
        var hasOtherLayers = group.Any(scale => scale._hasOtherLayers);
        foreach (var scale in group)
        {
            scale._kind = first._kind;
            scale._labels = labels;
            scale._reversed = first._reversed;
            scale._limits = limits;
            scale._sharedTicks = sharedTicks;
            scale._sharedMinorTicks = sharedMinorTicks;
            scale._format = formatScale?._format;
            scale._hasSingles = hasSingles;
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

    /// <summary>Says whether two scales have the same kind and equal category keys. It does not compare the labels.</summary>
    private bool Matches(ScalePreparation other)
    {
        if (_matchesKeys is not null)
        {
            return other._keys is null
                ? other._kind is ScaleKind.Category or ScaleKind.Ordinal
                : _kind == other._kind && _matchesKeys(other._keys);
        }

        return _kind == other._kind;
    }

    /// <summary>Reports a setting in which this panel differs from an earlier one that shares the scale.</summary>
    public void Conflict(ScalePreparation first, PlotDiagnosticCode code, string requirement) =>
        Report(code, $"Panels '{first.PanelKey}' and '{panel}' need {requirement} to share the {Place}.");
}
