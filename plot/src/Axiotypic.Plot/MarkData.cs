// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Plot;

/// <summary>The inputs for a layer, including the samples of a function evaluated when the layer was created.</summary>
internal abstract record MarkData
{
    /// <summary>Gets which method of <see cref="Mark"/> made the layer. Several methods can draw the same <see cref="MarkKind"/>.</summary>
    public abstract LayerKind LayerKind { get; }

    /// <summary>Gets whether the mark has a stroke with a width and dashes of its own.</summary>
    public virtual bool SupportsStroke => false;

    /// <summary>Gets whether the mark draws points, such as the outliers of a box plot.</summary>
    public virtual bool SupportsMarker => false;

    /// <summary>Gets whether the mark draws a pattern over its fill.</summary>
    public virtual bool SupportsPattern => false;

    /// <summary>Gets whether the layer is a reference line across the panel.</summary>
    public virtual bool IsRule => false;

    /// <summary>Gets whether the layer names positions with text. It is then no series.</summary>
    public virtual bool IsText => false;

    /// <summary>Gets whether the heights are numbers of observations.</summary>
    public virtual bool IsCount => false;

    /// <summary>Gets the number of rows that can each have a color, or null if the mark has one color.</summary>
    public virtual int? ColorRows => null;

    /// <summary>Checks the data for a panel, and works out what to draw.</summary>
    /// <summary>Gets whether the mark is a grid of cells that take their colors from the data. It is then no series.</summary>
    public virtual bool IsHeatMap => false;

    public abstract PreparedLayer Prepare(Layer layer, PanelPreparation panel);
}

/// <summary>How a layer draws its columns.</summary>
internal enum MarkKind
{
    Points,
    Line,
    Ecdf,
    Bars,
    Rectangles,
    RuleX,
    RuleY,
    RangeX,
    RangeY,
    Band,
    BoxPlot,
    Violin,
    Text,
    HeatMap,
}

/// <summary>Two columns of equal length. The same row of each gives one position.</summary>
internal sealed record PairData<TX, TY>(MarkKind Kind, Column<TX> X, Column<TY> Y) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override LayerKind LayerKind => Kind switch
    {
        MarkKind.Points => LayerKind.Points,
        MarkKind.Line => LayerKind.Line,
        _ => LayerKind.Bars,
    };

    public override bool SupportsStroke => Kind == MarkKind.Line;

    public override bool SupportsMarker => Kind == MarkKind.Points;

    public override bool SupportsPattern => Kind == MarkKind.Bars;

    public override int? ColorRows => Kind == MarkKind.Points ? X.Values.Length : null;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        return panel.PreparePair(layer, this);
    }
}

/// <summary>A straight line from an existing fit.</summary>
internal sealed record FittedLineData(LinearRegressionResult Fit, Domain Domain) : MarkData
{
    public override LayerKind LayerKind => LayerKind.FittedLine;

    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        return Domain.PrepareFittedLine(layer, this, panel);
    }
}
