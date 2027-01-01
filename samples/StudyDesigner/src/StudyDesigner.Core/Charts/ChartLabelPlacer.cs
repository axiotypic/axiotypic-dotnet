// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace StudyDesigner.Core.Charts;

/// <summary>Chooses a place for each label so that labels stay on the page and off each other.</summary>
internal static class ChartLabelPlacer
{
    /// <summary>
    /// Takes the labels in order. Each one gets its first place that is free, or the one that covers least if none is.
    /// </summary>
    /// <param name="labels">The point, size, places and gap of each label.</param>
    /// <param name="page">The area that a label should not leave.</param>
    /// <param name="taken">Areas that a label should not cover, such as markers.</param>
    public static ImmutableArray<RectD> Place(
        IEnumerable<(PointD Anchor, SizeD Size, ImmutableArray<LabelPlace> Places, double Gap)> labels, RectD page,
        IEnumerable<RectD> taken)
    {
        var occupied = taken.ToList();
        var placed = ImmutableArray.CreateBuilder<RectD>();
        foreach (var (anchor, size, places, gap) in labels)
        {
            // MinBy keeps the first of several equal places, and a free place has no cost. Rounding hides the tiny cost that
            // the arithmetic can give a free place.
            var best = places.Select(place => GetArea(anchor, size, place, gap))
                .MinBy(area => double.Round(Outside(area, page) + occupied.Sum(other => Overlap(area, other)), 3));
            occupied.Add(best);
            placed.Add(best);
        }

        return placed.ToImmutable();
    }

    private static RectD GetArea(PointD anchor, SizeD size, LabelPlace place, double gap)
    {
        var x = place switch
        {
            LabelPlace.Left => anchor.X - gap - size.Width,
            LabelPlace.AboveLeft or LabelPlace.BelowLeft => anchor.X - gap - size.Width,
            LabelPlace.Right or LabelPlace.AboveRight or LabelPlace.BelowRight => anchor.X + gap,
            _ => anchor.X - (size.Width / 2),
        };
        var y = place switch
        {
            LabelPlace.Above or LabelPlace.AboveLeft or LabelPlace.AboveRight => anchor.Y - gap - size.Height,
            LabelPlace.Below or LabelPlace.BelowLeft or LabelPlace.BelowRight => anchor.Y + gap,
            _ => anchor.Y - (size.Height / 2),
        };
        return new(x, y, size.Width, size.Height);
    }

    private static double Overlap(RectD first, RectD second) =>
        double.Max(0, double.Min(first.Right, second.Right) - double.Max(first.X, second.X))
        * double.Max(0, double.Min(first.Bottom, second.Bottom) - double.Max(first.Y, second.Y));

    private static double Outside(RectD area, RectD page) => (area.Width * area.Height) - Overlap(area, page);
}
