// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer BoxPlot<TKey, T>(Layer layer, BoxPlotData<TKey, T> data)
        where TKey : notnull
        where T : notnull
    {
        if (GroupSamples(layer, data.Categories, data.Values, data.Missing, "box plot") is not { } samples)
        {
            return new(layer.Key!, MarkKind.BoxPlot, layer.Title, [], [], new GroupSource(), null);
        }

        var (groups, keys, reader, omitted) = samples;
        var boxes = new List<Box>();
        for (var i = 0; i < groups.Length; i++)
        {
            cancellation.Check();

            // An unused declared level still has a tick, but has no quartiles.
            if (!groups[i].IsEmpty)
            {
                boxes.Add(Summarize(i, groups[i], data.Values.Values, reader));
            }
        }

        var outliers = Column.Share<ImmutableArray<T>>(
            [.. boxes.Select(box => ImmutableArray.CreateRange(box.Outliers, row => data.Values.Values[row]))]);
        var table = new PreparedTable([
            new PreparedColumn<TKey>("category", data.Categories.WithValues([.. boxes.Select(box => keys[box.Category])])) { IsCategory = true },
            new PreparedColumn<int>("count", Column.Share<int>([.. boxes.Select(box => box.Rows.Length)])),
            new PreparedColumn<QuantileMethod>("method", Column.Share<QuantileMethod>([.. Enumerable.Repeat(QuantileMethod.Linear, boxes.Count)])),
            new FractionColumn("lowerWhisker", [.. boxes.Select(box => box.LowerWhisker)]),
            new FractionColumn("lowerQuartile", [.. boxes.Select(box => box.LowerQuartile)]),
            new FractionColumn("median", [.. boxes.Select(box => box.Median)]),
            new FractionColumn("upperQuartile", [.. boxes.Select(box => box.UpperQuartile)]),
            new FractionColumn("upperWhisker", [.. boxes.Select(box => box.UpperWhisker)]),
            new PreparedColumn<ImmutableArray<T>>(PreparedTable.Outliers, outliers),
        ])
        {
            SourceRows = [.. boxes.Select(box => box.Rows)],
            OutlierRows = [.. boxes.Select(box => box.Outliers)],
            DisplayOutlier = OutlierDisplay(outliers),
            OmittedRows = omitted,
        };

        // Each run starts with the positions of the box in table order. Include every outlier in the same run
        // so that layout checks its precision along with the box and the other layers.
        var runs = ImmutableArray.CreateBuilder<RowRun>(boxes.Count);
        var x = ImmutableArray.CreateBuilder<int>();
        var y = ImmutableArray.CreateBuilder<ExactNumber>();
        foreach (var box in boxes)
        {
            cancellation.Check();
            var length = PreparedLayer.BoxSummaryLength + box.Outliers.Length;
            runs.Add(new(y.Count, length));
            x.AddRange(Enumerable.Repeat(box.Category, length));
            y.Add(box.LowerWhisker);
            y.Add(box.LowerQuartile);
            y.Add(box.Median);
            y.Add(box.UpperQuartile);
            y.Add(box.UpperWhisker);
            foreach (var row in box.Outliers)
            {
                cancellation.Check();
                y.Add(reader.ToExact(data.Values.Values[row]));
            }
        }

        return new(layer.Key!, MarkKind.BoxPlot, layer.Title,
            [new PreparedColumn<int>("x", Column.Share(x.DrainToImmutable())), new FractionColumn("y", y.DrainToImmutable())],
            runs.MoveToImmutable(), new GroupSource(), table);

        // Capture only the outliers. The preparation also has the caller's full columns in scope.
        static Func<int, int, object> OutlierDisplay(Column<ImmutableArray<T>> values) =>
            (box, index) => PreparedColumn<T>.DisplayValue(values.Values[box][index]);
    }

    private sealed record Box(
        int Category, ImmutableArray<int> Rows, ExactNumber LowerWhisker, ExactNumber LowerQuartile, ExactNumber Median,
        ExactNumber UpperQuartile, ExactNumber UpperWhisker, ImmutableArray<int> Outliers);

    private Box Summarize<T>(int category, ImmutableArray<int> rows, ImmutableArray<T> values, NumberReader<T> reader)
        where T : notnull
    {
        // Only the summary, outliers and their neighbors need fractions.
        var order = SortRows(rows, values);
        var lower = Quartile(order, 1, values, reader);
        var upper = Quartile(order, 3, values, reader);
        var reach = (upper - lower) * ExactNumber.FromDecimal(1.5m);
        var lowFence = lower - reach;
        var highFence = upper + reach;
        var first = 0;
        var last = order.Length - 1;
        while (At(first).CompareTo(lowFence) < 0)
        {
            cancellation.Check();
            first++;
        }

        while (At(last).CompareTo(highFence) > 0)
        {
            cancellation.Check();
            last--;
        }

        // Restore source order, keeping every occurrence of an outlier.
        int[] outliers = [.. order.AsSpan(0, first), .. order.AsSpan(last + 1)];
        PreparationCancellation.Sort(outliers, (a, b) =>
        {
            cancellation.Check();
            return a.CompareTo(b);
        });
        return new(category, rows, At(first), lower, Quartile(order, 2, values, reader), upper, At(last), [.. outliers]);

        ExactNumber At(int index) => reader.ToExact(values[order[index]]);
    }
}
