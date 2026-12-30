// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Function(Layer layer, FunctionData data)
    {
        var count = data.X.Values.Length;
        var runs = FindRuns(count, data.Y.IsValid);
        // The requested grid fixes the horizontal extent even when an endpoint is a gap.
        var x = _x.BindContinuous(layer.Key!, data.X, [new(0, count)], static _ => null);
        var y = _y.BindContinuous(layer.Key!, data.Y, runs, static _ => null);
        var table = new PreparedTable([x, y])
        {
            OmittedRows = [.. Enumerable.Range(0, count).Where(i => !data.Y.IsValid(i))],
        };

        return new(layer.Key!, MarkKind.Line, layer.Title, [x, y], runs, new FunctionSource(), table);
    }
}

/// <summary>The indices are positions in a fixed grid. There are no input rows.</summary>
internal sealed record FunctionSource : SourceMap;
