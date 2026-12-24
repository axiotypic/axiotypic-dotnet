// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Lists what is wrong with the titles and tick labels that a layout chose.</summary>
internal static class LabelProblems
{
    /// <summary>
    /// Finds the problems in the order of the page's texts: the title of the figure, the titles of the axes, then the tick
    /// labels of each axis. A text with several problems has one diagnostic for each.
    /// </summary>
    /// <param name="title">The title of the figure, or null.</param>
    /// <param name="panel">The panel, for its key and the titles of its axes.</param>
    /// <param name="xTicks">The horizontal ticks of the last attempt.</param>
    /// <param name="yTicks">The vertical ticks of the last attempt.</param>
    /// <param name="text">What sets the texts.</param>
    /// <returns>The problems that stop the layout, and the labels that show a replacement.</returns>
    public static (ImmutableArray<PlotDiagnostic> Faults, ImmutableArray<PlotDiagnostic> Replaced) Find(
        string? title, PreparedPanel panel, ImmutableArray<Tick> xTicks, ImmutableArray<Tick> yTicks, TextMeasurer text)
    {
        var faults = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var replaced = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        Check("title of the figure", title, null);
        Check($"title of the x axis of panel '{panel.Key}'", panel.X.Title, "x");
        Check($"title of the y axis of panel '{panel.Key}'", panel.Y.Title, "y");
        CheckTicks(xTicks, "x");
        CheckTicks(yTicks, "y");
        return (faults.DrainToImmutable(), replaced.DrainToImmutable());

        void CheckTicks(ImmutableArray<Tick> ticks, string channel)
        {
            foreach (var tick in ticks)
            {
                Check($"tick label of the {channel} axis of panel '{panel.Key}'", tick.Label, channel);
            }
        }

        void Check(string name, string? label, string? channel)
        {
            // A blank title takes no room and is not drawn.
            if (string.IsNullOrWhiteSpace(label))
            {
                return;
            }

            var problems = text.FindProblems(label);
            foreach (var problem in problems.Items)
            {
                var outcome = problems.StopsLayout ? "cannot be drawn" : "shows a replacement glyph";
                (problems.StopsLayout ? faults : replaced).Add(new(
                    PlotDiagnosticCode.UnsupportedLabel,
                    $"The {name}, '{Preparation.Shorten(label)}', {outcome}. {problem.Message}",
                    channel is null ? null : panel.Key,
                    channel: channel,
                    label: label,
                    text: problem));
            }
        }
    }
}
