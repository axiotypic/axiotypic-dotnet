// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Plot;

/// <summary>The inputs for a layer, including the samples of a function evaluated when the layer was created.</summary>
internal abstract record MarkData
{
    public virtual bool SupportsLineWidth => false;

    /// <summary>Gets whether the layer is a reference line across the panel.</summary>
    public virtual bool IsRule => false;

    /// <summary>Gets whether the heights are numbers of observations.</summary>
    public virtual bool IsCount => false;

    /// <summary>Checks the data for a panel, and works out what to draw.</summary>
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
}

/// <summary>Two columns of equal length. The same row of each gives one position.</summary>
internal sealed record PairData<TX, TY>(MarkKind Kind, Column<TX> X, Column<TY> Y) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override bool SupportsLineWidth => Kind == MarkKind.Line;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        return panel.PreparePair(layer, this);
    }
}

/// <summary>A straight line from an existing fit.</summary>
internal sealed record FittedLineData(LinearRegressionResult Fit, Domain Domain) : MarkData
{
    public override bool SupportsLineWidth => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        return Domain.PrepareFittedLine(layer, this, panel);
    }
}
