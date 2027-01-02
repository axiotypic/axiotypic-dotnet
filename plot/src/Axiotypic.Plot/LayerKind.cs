// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The method of <see cref="Mark"/> that made a <see cref="Layer"/>. See <see cref="Layer.Kind"/>.</summary>
/// <remarks>A later version can add kinds, so code that chooses by kind needs a case for the others.</remarks>
public enum LayerKind
{
    /// <summary>A marker at each position, from <c>Mark.Points</c>.</summary>
    Points,

    /// <summary>A line through the positions, from <c>Mark.Line</c>.</summary>
    Line,

    /// <summary>A line that holds each value until the next change, from <c>Mark.Step</c>.</summary>
    Step,

    /// <summary>A fill between a curve and a baseline, from <c>Mark.Area</c>.</summary>
    Area,

    /// <summary>A fill between lower and upper bounds, from <c>Mark.Band</c>.</summary>
    Band,

    /// <summary>A horizontal interval for each row, from <c>Mark.RangeX</c>.</summary>
    RangeX,

    /// <summary>A vertical interval for each row, from <c>Mark.RangeY</c>.</summary>
    RangeY,

    /// <summary>A vertical line at one horizontal position, from <c>Mark.RuleX</c>.</summary>
    RuleX,

    /// <summary>A horizontal line at one vertical position, from <c>Mark.RuleY</c>.</summary>
    RuleY,

    /// <summary>A bar for each category, from <c>Mark.Bars</c>.</summary>
    Bars,

    /// <summary>The number of observations in each category, from <c>Mark.Counts</c>.</summary>
    Counts,

    /// <summary>The observations in each interval, from <c>Mark.Histogram</c>.</summary>
    Histogram,

    /// <summary>A rectangle for each row, from <c>Mark.Rectangles</c>.</summary>
    Rectangles,

    /// <summary>A summary of each sample by its quartiles, from <c>Mark.BoxPlot</c>.</summary>
    BoxPlot,

    /// <summary>The estimated density of each sample, from <c>Mark.Violin</c>.</summary>
    Violin,

    /// <summary>An empirical cumulative distribution, from <c>Mark.Ecdf</c>.</summary>
    Ecdf,

    /// <summary>Sample quantiles against those of a distribution, from <c>Mark.QqPlot</c>.</summary>
    QqPlot,

    /// <summary>Residuals against fitted values, from <c>Mark.Residuals</c>.</summary>
    Residuals,

    /// <summary>The line of a linear regression, from <c>Mark.FittedLine</c>.</summary>
    FittedLine,

    /// <summary>A sampled function, from <c>Mark.Function</c>.</summary>
    Function,

    /// <summary>Lines of equal value over a grid, from <c>Mark.Contours</c>.</summary>
    Contours,

    /// <summary>Cells colored by their numbers, from <c>Mark.HeatMap</c>.</summary>
    HeatMap,

    /// <summary>A label at each position, from <c>Mark.Text</c>.</summary>
    Text,
}
