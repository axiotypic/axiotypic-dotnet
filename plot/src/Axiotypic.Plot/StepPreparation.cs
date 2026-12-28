// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Step<TX, TY>(Layer layer, StepData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        var runs = CurveRows(layer, data.X, data.Y, "Step", out var sources, out var omitted);
        var x = _x.BindContinuous(layer.Key!, data.X, runs);
        var y = _y.BindContinuous(layer.Key!, data.Y, runs);
        var table = new PreparedTable([
            KeepRows("x", data.X, runs, sources.Length),
            KeepRows("y", data.Y, runs, sources.Length),
        ])
        {
            SourceRows = sources,
            OmittedRows = omitted,
        };

        return new(layer.Key!, MarkKind.Line, layer.Title, [x, y], runs, new StepSource(data.Position), table);
    }
}

internal sealed record StepSource(StepPosition Position) : SourceMap;
