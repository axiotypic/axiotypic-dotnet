// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>What one view of a prepared figure shows: the visible range of each axis and the selected item.</summary>
/// <remarks>
/// <para>
/// A view never changes. Each action returns another one, or the same one if nothing is different. Keep one variable for each view in
/// an app. Several views can start from one prepared figure, and none affects another or the figure.
/// </para>
/// <para>
/// A visible range only says what to draw. It is not a filter, so every table, count and fitted line stays as it was prepared. To
/// leave out data, make another figure. A sampled function keeps its points too, so it does not get more detail or reach further.
/// </para>
/// <para>
/// Lay out <see cref="VisibleFigure"/> again after a change of the range or of the page size, and pass the new layout to the next
/// action. The ranges are shares of the axes and the selection is a row or a bin, so neither depends on the page.
/// </para>
/// <para>
/// Points and the bins of histograms can be selected. Axes of categories and axes without limits do not pan or zoom. Panels that share
/// an axis always show the same range of it. An axis can show one millionth of its prepared length, and up to ten lengths beyond each
/// end. It stops earlier at zero on a square-root axis, at 1,000 ticks of 100 ns or the first and last instants on a UTC axis, and at
/// 300 powers of ten beyond a logarithmic axis.
/// </para>
/// </remarks>
public sealed class ViewState
{
    private const double KeyZoom = 1.25;

    private const double KeyPan = 0.1;

    private readonly int _panelIndex;

    private ViewState(PreparedFigure visible, int panelIndex, PlotItem? selection)
    {
        VisibleFigure = visible;
        _panelIndex = panelIndex;
        Selection = selection;
    }

    /// <summary>Gets the figure that the view was made from, with its original ranges.</summary>
    public PreparedFigure Figure => VisibleFigure.Whole;

    /// <summary>Gets the figure with the visible ranges, to lay out and draw. Its tables are those of <see cref="Figure"/>.</summary>
    /// <remarks>
    /// Use <see cref="PreparedFigure.TryLayout(SizeD, Typography.TextStyle, out PlotLayout?, out ImmutableArray{PlotDiagnostic})"/>.
    /// The labels of another range can need more room, so a page that fits one range can be too small for another. A short range can
    /// also have no clear labels in a fixed tick format, such as years alone. An app can then keep the view that it had.
    /// </remarks>
    public PreparedFigure VisibleFigure { get; }

    /// <summary>Gets the key of the current panel, which <see cref="Apply"/> acts on. It starts as the first panel.</summary>
    /// <remarks>A selection makes its panel the current one, and so does a pointer action in another panel.</remarks>
    public string Panel => Figure.Panels[_panelIndex].Key;

    /// <summary>Gets the selected item, or null. It can be outside the visible range.</summary>
    public PlotItem? Selection { get; }

    /// <summary>Makes a view of a figure with nothing selected.</summary>
    /// <param name="figure">The figure. The <see cref="VisibleFigure"/> of another view gives the same ranges to start with.</param>
    /// <exception cref="ArgumentNullException"><paramref name="figure"/> is null.</exception>
    public static ViewState Create(PreparedFigure figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return new(figure, 0, null);
    }

    /// <summary>Selects the first item that <see cref="PlotLayout.FindItems"/> finds at a position, or clears the selection on a miss.</summary>
    /// <param name="layout">A layout of this view.</param>
    /// <param name="position">The position, in the units of the page size.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
    /// <exception cref="ArgumentException">The layout draws another prepared figure.</exception>
    public ViewState SelectAt(PlotLayout layout, PointD position)
    {
        Require(layout);
        var panel = PlacedItems.FindPanel(layout, position);
        return With(panel < 0 ? _panelIndex : panel, layout.FindItems(position).FirstOrDefault());
    }

    /// <summary>Selects an item, such as another one that <see cref="PlotLayout.FindItems"/> found, or clears the selection with null.</summary>
    /// <param name="item">A point or a bin of the same prepared figure, or null.</param>
    /// <exception cref="ArgumentException">The item belongs to another prepared figure.</exception>
    public ViewState Select(PlotItem? item)
    {
        item?.Require(Figure, nameof(item));
        return With(item?.PanelIndex ?? _panelIndex, item);
    }

    /// <summary>Moves the contents of a panel with the pointer.</summary>
    /// <remarks>A drag that starts outside the plot areas changes nothing.</remarks>
    /// <param name="layout">A layout of this view.</param>
    /// <param name="from">Where the pointer was. It decides the panel.</param>
    /// <param name="to">Where the pointer is now.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
    /// <exception cref="ArgumentException">The layout draws another prepared figure.</exception>
    public ViewState Pan(PlotLayout layout, PointD from, PointD to)
    {
        Require(layout);
        if (FindPlotArea(layout, from) is not { } panel)
        {
            return this;
        }

        var (place, shown) = (layout.Panels[panel], FindShown(layout, panel));
        return Change(
            panel,
            (range, reach) => range.Pan(Distance(place.X!, from.X, to.X) * shown.X.Length, reach),
            (range, reach) => range.Pan(Distance(place.Y!, from.Y, to.Y) * shown.Y.Length, reach));

        static double Distance(PlotScale scale, double from, double to) => scale.ShareAt(from) - scale.ShareAt(to);
    }

    /// <summary>Enlarges or shrinks the contents of a panel around a position, such as the pointer over a turning wheel.</summary>
    /// <remarks>
    /// The value at the position stays there, unless an axis reaches the end of its range. A position outside the plot areas changes
    /// nothing.
    /// </remarks>
    /// <param name="layout">A layout of this view.</param>
    /// <param name="position">What to keep in place. It decides the panel.</param>
    /// <param name="factor">How many times as large to draw everything. A number below one shows more of the axes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
    /// <exception cref="ArgumentException">The layout draws another prepared figure.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not a finite number above zero.</exception>
    public ViewState Zoom(PlotLayout layout, PointD position, double factor)
    {
        Require(layout);
        if (!double.IsFinite(factor) || factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "Use a finite number above zero.");
        }

        if (FindPlotArea(layout, position) is not { } panel)
        {
            return this;
        }

        var (place, shown) = (layout.Panels[panel], FindShown(layout, panel));
        return Change(
            panel,
            (range, reach) => range.Zoom(ShareOf(place.X!, position.X, shown.X), factor, reach),
            (range, reach) => range.Zoom(ShareOf(place.Y!, position.Y, shown.Y), factor, reach));

        static double ShareOf(PlotScale scale, double position, VisibleRange shown) => shown.Start + (scale.ShareAt(position) * shown.Length);
    }

    /// <summary>Does what a key or a button asks for. It needs no layout.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="action"/> is not a member of <see cref="ViewAction"/>.</exception>
    public ViewState Apply(ViewAction action)
    {
        return action switch
        {
            ViewAction.SelectNext => Step(1),
            ViewAction.SelectPrevious => Step(-1),
            ViewAction.SelectFirst => SelectEnd(1),
            ViewAction.SelectLast => SelectEnd(-1),
            ViewAction.SelectNextLayer => SelectLayer(1),
            ViewAction.SelectPreviousLayer => SelectLayer(-1),
            ViewAction.ClearSelection => Select(null),
            ViewAction.NextPanel => With(Math.Min(_panelIndex + 1, Figure.Panels.Length - 1), Selection),
            ViewAction.PreviousPanel => With(Math.Max(_panelIndex - 1, 0), Selection),
            ViewAction.PanLeft => PanByKey(-KeyPan, 0),
            ViewAction.PanRight => PanByKey(KeyPan, 0),
            ViewAction.PanUp => PanByKey(0, KeyPan),
            ViewAction.PanDown => PanByKey(0, -KeyPan),
            ViewAction.ZoomIn => ZoomByKey(KeyZoom),
            ViewAction.ZoomOut => ZoomByKey(1 / KeyZoom),
            ViewAction.Reset => WithRanges(Figure.Ranges, _panelIndex),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action."),
        };
    }

    /// <summary>Shows another figure, such as one with a changed layer, and keeps what still applies.</summary>
    /// <remarks>
    /// <para>
    /// The selection stays only if the same panel has a layer with the same key, the same kind of mark, equal values in the same rows
    /// and, for a bin, the same rows in each bin. On an axis of categories, their keys and labels must be the same too. A new style or
    /// title does not clear it. Any other change does, even if the selected row itself is the same, because nothing says that two
    /// rows with the same number are the same observation.
    /// </para>
    /// <para>
    /// An axis keeps its visible range only if its kind and its prepared limits are the same. Otherwise it shows all of the new axis,
    /// and so do the panels that share it. The current panel stays if the figure has its key, or else is the first one.
    /// </para>
    /// </remarks>
    /// <param name="figure">The new figure. If it comes from a view, the ranges of that view do not count.</param>
    /// <exception cref="ArgumentNullException"><paramref name="figure"/> is null.</exception>
    public ViewState WithFigure(PreparedFigure figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        figure = figure.Whole;
        if (ReferenceEquals(figure, Figure))
        {
            return this;
        }

        var ranges = figure.Panels.Select(panel =>
        {
            var index = Figure.Shape.Keys.IndexOf(panel.Key);
            return index < 0
                ? PanelRange.Whole
                : new(
                    Keep(Figure.Panels[index].X, panel.X, VisibleFigure.Ranges[index].X),
                    Keep(Figure.Panels[index].Y, panel.Y, VisibleFigure.Ranges[index].Y));
        }).ToArray();

        // Panels can share an axis that they did not share before.
        foreach (var group in figure.Shape.Groups(figure.Shape.Sharing.X).Where(group => group.Select(i => ranges[i].X).Distinct().Count() > 1))
        {
            foreach (var i in group)
            {
                ranges[i] = ranges[i] with { X = VisibleRange.Whole };
            }
        }

        foreach (var group in figure.Shape.Groups(figure.Shape.Sharing.Y).Where(group => group.Select(i => ranges[i].Y).Distinct().Count() > 1))
        {
            foreach (var i in group)
            {
                ranges[i] = ranges[i] with { Y = VisibleRange.Whole };
            }
        }

        return new(figure.Show([.. ranges]), Math.Max(0, figure.Shape.Keys.IndexOf(Panel)), Selection?.FindIn(figure));

        static VisibleRange Keep(PreparedScale old, PreparedScale scale, VisibleRange range) =>
            old.Kind == scale.Kind && old.Domain == scale.Domain ? range : VisibleRange.Whole;
    }

    private static PanelRange FindShown(PlotLayout layout, int panel)
    {
        var (whole, shown) = (layout.Figure.Whole.Panels[panel], layout.Figure.Panels[panel]);
        return new(AxisReach.FindShown(whole.X, shown.X), AxisReach.FindShown(whole.Y, shown.Y));
    }

    private static int? FindPlotArea(PlotLayout layout, PointD position)
    {
        var panels = layout.Panels;
        for (var i = 0; i < panels.Length; i++)
        {
            var area = panels[i].PlotArea;
            if (position.X >= area.Left && position.X <= area.Right && position.Y >= area.Top && position.Y <= area.Bottom)
            {
                return i;
            }
        }

        return null;
    }

    private void Require(PlotLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!ReferenceEquals(layout.Figure.Whole, Figure))
        {
            throw new ArgumentException("The layout draws another prepared figure.", nameof(layout));
        }
    }

    private ViewState With(int panelIndex, PlotItem? selection) =>
        panelIndex == _panelIndex && Equals(selection, Selection) ? this : new(VisibleFigure, panelIndex, selection);

    private ViewState WithRanges(ImmutableArray<PanelRange> ranges, int panelIndex) =>
        ranges.SequenceEqual(VisibleFigure.Ranges) ? With(panelIndex, Selection) : new(Figure.Show(ranges), panelIndex, Selection);

    /// <summary>Changes the ranges of one panel, and of the panels that share its axes.</summary>
    private ViewState Change(
        int panel, Func<VisibleRange, AxisReach, VisibleRange> changeX, Func<VisibleRange, AxisReach, VisibleRange> changeY)
    {
        var (figure, ranges) = (Figure, VisibleFigure.Ranges.ToBuilder());
        var (x, y) = ranges[panel];
        x = AxisReach.Find(figure.Panels[panel].X) is { } reachX ? changeX(x, reachX) : x;
        y = AxisReach.Find(figure.Panels[panel].Y) is { } reachY ? changeY(y, reachY) : y;
        foreach (var i in figure.Shape.Groups(figure.Shape.Sharing.X).First(group => group.Contains(panel)))
        {
            ranges[i] = ranges[i] with { X = x };
        }

        foreach (var i in figure.Shape.Groups(figure.Shape.Sharing.Y).First(group => group.Contains(panel)))
        {
            ranges[i] = ranges[i] with { Y = y };
        }

        return WithRanges(ranges.MoveToImmutable(), panel);
    }

    private ViewState PanByKey(double right, double up)
    {
        var panel = Figure.Panels[_panelIndex];
        return Change(
            _panelIndex,
            (range, reach) => range.Pan((panel.X.Reversed ? -right : right) * range.Length, reach),
            (range, reach) => range.Pan((panel.Y.Reversed ? -up : up) * range.Length, reach));
    }

    private ViewState ZoomByKey(double factor)
    {
        return Change(_panelIndex, Zoom, Zoom);

        VisibleRange Zoom(VisibleRange range, AxisReach reach) => range.Zoom(range.Start + (range.Length / 2), factor, reach);
    }

    private ImmutableArray<PreparedLayer> Layers => VisibleFigure.Panels[_panelIndex].Layers;

    // The place of the selected layer in the current panel, or -1.
    private int SelectedLayer => Selection is { } item && item.PanelIndex == _panelIndex
        ? Layers.IndexOf(item.Source, ReferenceEqualityComparer.Instance)
        : -1;

    private ViewState Step(int step)
    {
        return SelectedLayer < 0
            ? SelectEnd(1)
            : With(_panelIndex, PlacedItems.FindVisible(VisibleFigure, _panelIndex, Selection!.Source, Selection.Index + step, step) ?? Selection);
    }

    private ViewState SelectEnd(int step)
    {
        var from = step > 0 ? 0 : int.MaxValue;
        var candidates = SelectedLayer < 0 ? Layers : [Selection!.Source];
        return SelectFirstOf(candidates, from, step);
    }

    private ViewState SelectLayer(int step)
    {
        var selected = SelectedLayer;
        return SelectFirstOf(
            selected < 0 ? Layers : step > 0 ? Layers.Skip(selected + 1) : Layers.Take(selected).Reverse(), 0, 1);
    }

    private ViewState SelectFirstOf(IEnumerable<PreparedLayer> layers, int from, int step)
    {
        var item = layers.Select(layer => PlacedItems.FindVisible(VisibleFigure, _panelIndex, layer, from, step)).FirstOrDefault(found => found is not null);
        return item is null ? this : With(_panelIndex, item);
    }
}
