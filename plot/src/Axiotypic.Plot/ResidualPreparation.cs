// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Residuals(Layer layer, ResidualData data)
    {
        var runs = FindRuns(data.Fitted, data.Residuals);
        // Bind the original columns so validation, clipping and projection still refer to input rows.
        var x = _x.BindContinuous(layer.Key!, data.Fitted, runs);
        var y = _y.BindContinuous(layer.Key!, data.Residuals, runs);
        var count = runs.Sum(run => run.Length);
        var sources = ImmutableArray.CreateBuilder<ImmutableArray<int>>(count);
        var omitted = ImmutableArray.CreateBuilder<int>(data.Fitted.Values.Length - count);
        for (var row = 0; row < data.Fitted.Values.Length; row++)
        {
            if (data.Fitted.IsValid(row) && data.Residuals.IsValid(row))
            {
                sources.Add([row]);
            }
            else
            {
                omitted.Add(row);
            }
        }

        var table = new PreparedTable([
            KeepRows("fitted", data.Fitted, runs, count),
            KeepRows("residual", data.Residuals, runs, count),
        ])
        {
            SourceRows = sources.MoveToImmutable(),
            OmittedRows = omitted.MoveToImmutable(),
        };
        return new(layer.Key!, MarkKind.Points, layer.Title, [x, y], runs, new ResidualSource(), table);
    }
}

/// <summary>Signed residuals paired with their fitted values, in observation order.</summary>
internal sealed record ResidualSource : SourceMap;
