// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer QqPlot<T>(Layer layer, QqPlotData<T> data)
        where T : notnull
    {
        var rows = OrderSample(layer, data.Values, data.Missing, _y, "y", out var omitted);
        var n = rows.Length;
        var probabilities = ImmutableArray.CreateBuilder<ExactNumber>(n);
        var theoretical = ImmutableArray.CreateBuilder<double>(n);
        var observed = ImmutableArray.CreateBuilder<T>(n);
        var sources = ImmutableArray.CreateBuilder<ImmutableArray<int>>(n);
        for (var i = 0; i < n; i++)
        {
            cancellation.Check();

            // Compute the smaller tail directly. Subtracting the rounded probability from one loses digits.
            var quantile = i < (n + 1L) / 2
                ? data.Distribution.Quantile((i + 0.5) / n)
                : data.Distribution.UpperQuantile((n - i - 0.5) / n);
            if (!double.IsFinite(quantile))
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData, "The distribution gave a nonfinite quantile.",
                    key, layer.Key, "x", rows[i]));
                return new(layer.Key!, MarkKind.Points, layer.Title, [], [], new QuantileSource(), null);
            }

            probabilities.Add(ExactNumber.FromInteger((2L * i) + 1) / ExactNumber.FromInteger(2L * n));
            theoretical.Add(quantile);
            observed.Add(data.Values.Values[rows[i]]);
            sources.Add([rows[i]]);
        }

        var x = Column.Share(theoretical.MoveToImmutable());
        var y = Column.Share(observed.MoveToImmutable());
        ImmutableArray<RowRun> runs = n == 0 ? [] : [new(0, n)];
        _x.Add(layer.Key!, x, runs, rank => rows[rank]);
        var table = new PreparedTable([
            new FractionColumn("probability", probabilities.MoveToImmutable()),
            new PreparedColumn<double>("theoretical", x),
            new PreparedColumn<T>("observed", y),
        ])
        {
            SourceRows = sources.MoveToImmutable(),
            OmittedRows = omitted,
        };

        return new(layer.Key!, MarkKind.Points, layer.Title,
            [new PreparedColumn<double>("x", x), new PreparedColumn<T>("y", y)], runs, new QuantileSource(), table);
    }
}

/// <summary>One row per observation, in stable rank order at midpoint probabilities.</summary>
internal sealed record QuantileSource : SourceMap;
