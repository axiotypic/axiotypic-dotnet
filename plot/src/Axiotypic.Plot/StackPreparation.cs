// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    private void StackBars()
    {
        var positive = new Dictionary<int, (ExactNumber Value, bool FromDouble)>();
        var negative = new Dictionary<int, (ExactNumber Value, bool FromDouble)>();
        _layers = ImmutableArray.CreateRange(_layers, layer => layer.Kind == MarkKind.Bars ? Stack(layer) : layer);

        PreparedLayer Stack(PreparedLayer layer)
        {
            // The category axis has already matched the keys. A declared order can differ from row order.
            var indices = ((PreparedColumn<int>)layer.Channels[0]).Values.Values;
            var heights = layer.Channels[1];
            var zero = ExactNumber.FromInteger(0);
            var fromDouble = heights.IsBinaryFloat;
            var starts = ImmutableArray.CreateBuilder<ExactNumber>(indices.Length);
            var ends = ImmutableArray.CreateBuilder<ExactNumber>(indices.Length);
            var table = layer.Table!;
            // Keep the original row indices across gaps. Counts have one row per level even without observations.
            for (var row = 0; row < indices.Length; row++)
            {
                cancellation.Check();
                var empty = layer.Source is GroupSource && layer.Runs.IsEmpty && positive.TryGetValue(indices[row], out var total)
                    ? total.Value
                    : zero;
                starts.Add(empty);
                ends.Add(empty);
            }

            foreach (var run in layer.Runs)
            {
                for (var row = run.Start; row < run.Start + run.Length; row++)
                {
                    cancellation.Check();
                    var value = heights.ReadExact(row);
                    var totals = value.Sign < 0 ? negative : positive;
                    var category = indices[row];
                    var (start, earlierFloat) = totals.GetValueOrDefault(category, (zero, false));
                    var end = start + value;
                    starts[row] = start;
                    ends[row] = end;
                    var endFromDouble = earlierFloat || fromDouble;
                    totals[category] = (end, endFromDouble);
                    _y.Include(end, endFromDouble);
                }
            }

            var from = new FractionColumn("y", starts.MoveToImmutable());
            var to = new FractionColumn("y", ends.MoveToImmutable());
            var rows = new CompleteRows(layer.Runs, indices.Length);
            var bounds = new PreparedTable(table, Bound("start", from), Bound("end", to));

            return layer with { Channels = [layer.Channels[0], from, to], IsStacked = true, Table = bounds };

            FractionColumn Bound(string name, FractionColumn column)
            {
                // Count tables include every declared level even when there are no runs to draw.
                return new(name, layer.Source is GroupSource ? column.Values : rows.Keep(column.Values, cancellation));
            }
        }
    }
}
