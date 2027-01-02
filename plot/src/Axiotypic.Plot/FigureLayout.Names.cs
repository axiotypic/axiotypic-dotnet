// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <remarks>
/// <para>
/// <b>Category names.</b> The names of a horizontal axis go on one line, then on up to two and up to three lines, and last turn by
/// 90 degrees. Layout uses the first of these that fits. Each one needs less width than the one before, and nearly always more height.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
{
    /// <summary>How the names of the categories on a horizontal axis are drawn, in the order to try.</summary>
    private enum NameShape
    {
        OneLine,
        TwoLines,
        ThreeLines,
        Turned,
    }

    private bool HasNames => HasXTicks && !_panel.X.Categories.IsEmpty;

    /// <summary>Returns the height of the strip for the labels of the horizontal axis.</summary>
    private double XLabelHeight(NameShape names) => !HasXTicks ? 0
        : names == NameShape.OneLine || !HasNames ? _lineHeight
        : names == NameShape.Turned ? _panel.X.Categories.Max(_text.Measure)
        : CountLines(names) * _lineHeight;

    private static int CountLines(NameShape names) => (int)names + 1;

    /// <summary>Chooses the margins of a panel, and the first shape of its category names that fits unless other panels settle it.</summary>
    private Margins ChooseMargins(SharedSpace? space = null, AxisRequest? request = null)
    {
        var first = ChooseMargins(space, request, space?.Names ?? NameShape.OneLine);
        if (space is not null || first.Fits || !HasNames)
        {
            return first;
        }

        var margins = first;
        for (var names = NameShape.TwoLines; names <= NameShape.Turned; names++)
        {
            margins = ChooseMargins(space, request, names);
            if (margins.Fits)
            {
                return margins;
            }
        }

        return FindCause(first, margins);
    }

    /// <summary>Returns the margins to report, from those for names on one line and those for the last shape.</summary>
    /// <remarks>If even one line is too high, the names are not the cause. Then say only what else they need.</remarks>
    private static Margins FindCause(Margins first, Margins last) =>
        last.Fits || first.Y.Fits ? last : first.X.Fits ? first : first with { X = last.X };

    /// <summary>Returns whether the names on one line set the height of the strip below the plot, and would take less if they turned.</summary>
    private bool IsLowerTurned(SharedSpace space) =>
        HasNames && XLabelHeight(NameShape.Turned) < _lineHeight && space.Bottom <= BottomStrip(NameShape.OneLine);

    private static ImmutableArray<Tick> ListCategories(PreparedScale scale)
    {
        return [.. scale.Categories.Select((label, i) => new Tick(ExactNumber.FromInteger(i), (i + 0.5) / scale.Categories.Length, label))];
    }

    /// <summary>Places the names on several lines or turned. See <see cref="Stretch"/> for the limits.</summary>
    private AxisFit FitNames(NameShape names, double first, double left, double right, double after, double most)
    {
        var ticks = ListCategories(_panel.X);
        if (names == NameShape.Turned)
        {
            return Arrange(_ => _lineHeight, ticks.Length * _lineHeight) with { ReadsUpward = true };
        }

        // A break hides how many spaces were there, so names that differ only in their spaces would look the same.
        if (ticks.Select(tick => TitleLines.JoinWords(tick.Label)).Distinct(StringComparer.Ordinal).Count() < ticks.Length)
        {
            return new(ticks, left, right - after - left, double.PositiveInfinity);
        }

        // Each name stays within its share of the axis. It then never reaches past the axis or another name.
        var gap = _lineHeight / 2;
        var length = Math.Min(right - after - left, most);
        var room = (length / ticks.Length) - (ticks.Length > 1 ? gap : 0);
        var lines = ImmutableArray.CreateBuilder<ImmutableArray<string>>(ticks.Length);
        foreach (var tick in ticks)
        {
            if (!(room > 0) || TitleLines.Break(tick.Label, room, _text, CountLines(names)) is not { Fits: true } broken)
            {
                return new(ticks, left, length, double.PositiveInfinity);
            }

            lines.Add(broken.Lines);
        }

        return Arrange(Widest, Room(ticks, Widest, gap)) with { Lines = lines.MoveToImmutable() };

        double Widest(int i) => lines[i].Select(_text.Measure).Append(0).Max();

        AxisFit Arrange(Func<int, double> measure, double required)
        {
            var labels = ticks.Select((tick, i) => (_panel.X.Reversed ? 1 - tick.Fraction : tick.Fraction, measure(i) / 2)).ToArray();
            return Stretch(ticks, labels, required, first, left, right, after, most);
        }
    }

    /// <summary>Finds the longest turned name if it leaves too little height for the vertical axis.</summary>
    private (string Name, double Need, double Room)? FindTallName(Margins margins)
    {
        if (!HasNames || margins.Names != NameShape.Turned)
        {
            return null;
        }

        // The ticks that did not fit are those that need the smallest page.
        var highest = Padding + _titleStrip;
        var ticks = margins.Y.Ticks;
        var least = PageFor(HalvesY(ticks), RoomY(ticks), highest, Math.Max(highest, _edge.Y), BelowAxis);
        var room = _size.Height - Padding - _legendStrip - _xTitleStrip - least;
        var longest = _panel.X.Categories.MaxBy(_text.Measure)!;
        var need = _text.Measure(longest);
        return need > room + Slack ? (longest, need, room) : null;
    }
}
