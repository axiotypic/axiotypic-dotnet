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
        var before = faults.Count;
        var omitted = ImmutableArray.CreateBuilder<int>();
        var reader = NumberReader.Find<T>();
        var valid = FindRuns(data.Values.Values.Length, Complete);
        var (indices, keys) = _x.Categorize(layer.Key!, data.Categories, valid, CategoryUse.Positions);
        if (reader is null)
        {
            faults.Add(new(PlotDiagnosticCode.AxisTypeMismatch, "A box plot needs numeric observations.", key, layer.Key, "y"));
        }
        else
        {
            // Include outliers in the limits, and check all observations against any nonlinear scale.
            _y.Add(layer.Key!, data.Values, valid);
        }

        if (reader is null || faults.Count != before)
        {
            return new(layer.Key!, MarkKind.BoxPlot, layer.Title, [], [], new GroupSource(), null);
        }

        var groups = Groups(keys.Length);
        foreach (var run in valid)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                groups[indices[row]].Add(row);
            }
        }

        var boxes = new List<Box>();
        for (var i = 0; i < groups.Length; i++)
        {
            // An unused declared level still has a tick, but has no quartiles.
            if (groups[i].Count > 0)
            {
                boxes.Add(Summarize(i, groups[i].DrainToImmutable(), data.Values.Values, reader));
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
            OmittedRows = omitted.DrainToImmutable(),
        };

        // Each run starts with the positions of the box in table order. Include every outlier in the same run
        // so that layout checks its precision along with the box and the other layers.
        var runs = ImmutableArray.CreateBuilder<RowRun>(boxes.Count);
        var x = ImmutableArray.CreateBuilder<int>();
        var y = ImmutableArray.CreateBuilder<ExactNumber>();
        foreach (var box in boxes)
        {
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
                y.Add(reader.ToExact(data.Values.Values[row]));
            }
        }

        return new(layer.Key!, MarkKind.BoxPlot, layer.Title,
            [new PreparedColumn<int>("x", Column.Share(x.DrainToImmutable())), new FractionColumn("y", y.DrainToImmutable())],
            runs.MoveToImmutable(), new GroupSource(), table);

        // Capture only the outliers. The preparation also has the caller's full columns in scope.
        static Func<int, int, object> OutlierDisplay(Column<ImmutableArray<T>> values) =>
            (box, index) => PreparedColumn<T>.DisplayValue(values.Values[box][index]);

        bool Complete(int row)
        {
            var hasCategory = data.Categories.IsValid(row);
            var hasValue = data.Values.IsValid(row);
            if (hasCategory && hasValue)
            {
                return true;
            }

            if (data.Missing == MissingValues.Reject)
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData, "A box plot needs a category and a value or explicit omission.",
                    key, layer.Key, hasCategory ? "y" : "x", row));
            }

            // Omission of a missing input cannot hide an infinity in the other column.
            if ((hasValue && reader?.IsFinite(data.Values.Values[row]) == false)
                || (hasCategory && NumberReader.Find<TKey>()?.IsFinite(data.Categories.Values[row]) == false))
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData, "A box plot needs finite inputs.",
                    key, layer.Key, hasCategory ? "x" : "y", row));
            }

            omitted.Add(row);
            return false;
        }
    }

    private sealed record Box(
        int Category, ImmutableArray<int> Rows, ExactNumber LowerWhisker, ExactNumber LowerQuartile, ExactNumber Median,
        ExactNumber UpperQuartile, ExactNumber UpperWhisker, ImmutableArray<int> Outliers);

    private static Box Summarize<T>(int category, ImmutableArray<int> rows, ImmutableArray<T> values, NumberReader<T> reader)
        where T : notnull
    {
        // Sort indices in the original numeric type. Only the summary, outliers and their neighbors need fractions.
        var order = rows.ToArray();
        Array.Sort(order, (a, b) => Comparer<T>.Default.Compare(values[a], values[b]));
        var lower = Quartile(1);
        var upper = Quartile(3);
        var reach = (upper - lower) * ExactNumber.FromDecimal(1.5m);
        var lowFence = lower - reach;
        var highFence = upper + reach;
        var first = 0;
        var last = order.Length - 1;
        while (At(first).CompareTo(lowFence) < 0)
        {
            first++;
        }

        while (At(last).CompareTo(highFence) > 0)
        {
            last--;
        }

        // Restore source order, keeping every occurrence of an outlier.
        ImmutableArray<int> outliers = [.. order.AsSpan(0, first), .. order.AsSpan(last + 1)];
        return new(category, rows, At(first), lower, Quartile(2), upper, At(last), outliers.Sort());

        ExactNumber At(int index) => reader.ToExact(values[order[index]]);

        // QuantileMethod.Linear at k/4 has zero-based rank (n - 1) * k/4. Stats.Quantiles returns floating-point
        // results. Keep the interpolation exact here because a rounded fence could change which rows are outliers.
        ExactNumber Quartile(int k)
        {
            var rank = (order.Length - 1L) * k;
            var index = (int)(rank / 4);
            var remainder = rank % 4;
            var a = At(index);
            return remainder == 0 ? a : a + ((At(index + 1) - a) * ExactNumber.FromInteger(remainder) / ExactNumber.FromInteger(4));
        }
    }
}
