// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Area<TX, TY>(Layer layer, AreaData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        var runs = CurveRows(layer, data.X, data.Y, "Area", out var sources, out var omitted);
        var x = _x.BindContinuous(layer.Key!, data.X, runs);
        var y = _y.BindContinuous(layer.Key!, data.Y, runs);

        // Check the reference once. It contributes to the limits only with at least one complete pair.
        var reader = NumberReader.Find<TY>()!;
        var value = reader.ToExact(data.Baseline);
        _y.CheckValue(value, layer.Key);
        if (!runs.IsEmpty)
        {
            _y.Include(value, reader.IsBinaryFloat, isBaseline: true);
        }

        var baseline = Column.Share(ImmutableArray.CreateRange(Enumerable.Repeat(data.Baseline, data.X.Values.Length)));
        var table = new PreparedTable([
            KeepRows("x", data.X, runs, sources.Length),
            KeepRows("y", data.Y, runs, sources.Length),
            KeepRows("baseline", baseline, runs, sources.Length),
        ])
        {
            SourceRows = sources,
            OmittedRows = omitted,
        };

        // Trace the actual curve and return along the constant boundary. Taking the smaller and larger
        // value at each x would turn a crossing into a strip of positive width.
        return new(layer.Key!, MarkKind.Band, layer.Title,
            [x, y, new PreparedColumn<TY>("y", baseline)], runs,
            new AreaSource(new PreparedColumn<TY>("baseline", Column.Share<TY>([data.Baseline]))), table);
    }
}

internal sealed record AreaSource(PreparedColumn Baseline) : SourceMap;
