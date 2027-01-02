// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    private int[] OrderSample<T>(
        Layer layer, Column<T> sample, MissingValues missing, ScalePreparation axis, string channel, out ImmutableArray<int> omitted)
        where T : notnull
    {
        var before = faults.Count;
        omitted = Missing(layer, sample, missing, channel);
        if (NumberReader.Find<T>() is null)
        {
            faults.Add(new(PlotDiagnosticCode.AxisTypeMismatch, "The sample needs numeric observations.", key, layer.Key, channel));
        }
        else
        {
            axis.Add(layer.Key!, sample, FindRuns(sample.Values.Length, sample.IsValid));
        }

        // A stable sort in the source type keeps ties in row order and distinguishes adjacent large integers.
        return faults.Count == before
            ? Enumerable.Range(0, sample.Values.Length).Where(sample.IsValid).OrderBy(row => sample.Values[row]).ToArray()
            : [];
    }

    public PreparedLayer Ecdf<T>(Layer layer, EcdfData<T> data)
        where T : notnull
    {
        var sample = data.Values;
        var rows = OrderSample(layer, sample, data.Missing, _x, "x", out var omitted);
        _y.RequireNumeric(layer.Key!);
        var distinct = ImmutableArray.CreateBuilder<T>();
        var counts = ImmutableArray.CreateBuilder<int>();
        var probabilities = ImmutableArray.CreateBuilder<ExactNumber>();
        var sources = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        var total = ExactNumber.FromInteger(rows.Length);
        var start = 0;
        while (start < rows.Length)
        {
            var value = sample.Values[rows[start]];
            var end = start + 1;
            while (end < rows.Length && Comparer<T>.Default.Compare(value, sample.Values[rows[end]]) == 0)
            {
                end++;
            }

            distinct.Add(value);
            counts.Add(end - start);
            probabilities.Add(ExactNumber.FromInteger(end) / total);
            sources.Add(ImmutableArray.Create(rows, start, end - start));
            start = end;
        }

        if (rows.Length > 0)
        {
            // The curve does not grow from zero, and its flat ends should stay clear of the axis lines.
            _y.IncludeZero(layer.Key!, isBaseline: false);
            _y.Include(ExactNumber.FromInteger(1));
        }

        var values = Column.Share(distinct.DrainToImmutable());
        var shares = probabilities.DrainToImmutable();
        var table = new PreparedTable([
            new PreparedColumn<T>("value", values),
            new PreparedColumn<int>("count", Column.Share(counts.DrainToImmutable())),
            new FractionColumn("probability", shares),
        ])
        {
            SourceRows = sources.DrainToImmutable(),
            OmittedRows = omitted,
        };

        ImmutableArray<RowRun> runs = shares.IsEmpty ? [] : [new(0, shares.Length)];
        return new(layer.Key!, MarkKind.Ecdf, layer.Title,
            [new PreparedColumn<T>("x", values), new FractionColumn("y", shares)], runs, new GroupSource(), table);
    }
}
