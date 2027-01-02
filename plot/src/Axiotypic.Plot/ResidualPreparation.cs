// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Residuals(Layer layer, ResidualData data)
    {
        var runs = FindRuns(data.Fitted, data.Residuals);
        // Bind the original columns so validation, clipping and projection still refer to input rows.
        var x = _x.BindContinuous(layer.Key!, data.Fitted, runs);
        var y = _y.BindContinuous(layer.Key!, data.Residuals, runs);
        var rows = new CompleteRows(runs, data.Fitted.Values.Length);
        var table = new PreparedTable(
            [rows.Keep("fitted", data.Fitted, cancellation), rows.Keep("residual", data.Residuals, cancellation)], rows, cancellation);
        return new(layer.Key!, MarkKind.Points, layer.Title, [x, y], runs, new ResidualSource(), table);
    }
}

/// <summary>Signed residuals paired with their fitted values, in observation order.</summary>
internal sealed record ResidualSource : SourceMap;
