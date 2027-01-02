// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Rule<T>(Layer layer, RuleData<T> data)
        where T : notnull
    {
        var x = data.Kind == MarkKind.RuleX;
        var column = data.Coordinate;
        ImmutableArray<RowRun> runs = [new(0, 1)];
        if (!column.IsValid(0))
        {
            faults.Add(new(PlotDiagnosticCode.InvalidData, "A rule needs a finite coordinate.", key, layer.Key, x ? "x" : "y"));
            runs = [];
        }

        (x ? _x : _y).Add(layer.Key!, column, runs, static _ => null);
        return new(layer.Key!, data.Kind, layer.Title, [new PreparedColumn<T>(x ? "x" : "y", column)], runs, new RuleSource(), null);
    }

    public PreparedLayer Rectangles<TX, TY>(Layer layer, RectangleData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        var runs = FindRuns(data.X0.Values.Length, i =>
            data.X0.IsValid(i) && data.X1.IsValid(i) && data.Y0.IsValid(i) && data.Y1.IsValid(i));
        _x.Add(layer.Key!, data.X0, runs);
        _x.Add(layer.Key!, data.X1, runs);
        _y.Add(layer.Key!, data.Y0, runs);
        _y.Add(layer.Key!, data.Y1, runs);
        return new(layer.Key!, MarkKind.Rectangles, layer.Title,
            [
                new PreparedColumn<TX>("x0", data.X0), new PreparedColumn<TX>("x1", data.X1),
                new PreparedColumn<TY>("y0", data.Y0), new PreparedColumn<TY>("y1", data.Y1),
            ],
            runs, new RowSource(), null);
    }

    public PreparedLayer Counts<T>(Layer layer, CountData<T> data)
        where T : notnull
    {
        var omitted = Missing(layer, data.Values, data.Missing);
        var valid = FindRuns(data.Values.Values.Length, data.Values.IsValid);
        var (indices, keys) = _x.Categorize(layer.Key!, data.Values, valid, CategoryUse.Counts);
        var groups = Groups(keys.Length);
        foreach (var run in valid)
        {
            for (var i = run.Start; i < run.Start + run.Length; i++)
            {
                cancellation.Check();
                if ((uint)indices[i] < (uint)groups.Length)
                {
                    groups[indices[i]].Add(i);
                }
            }
        }

        var counts = Column.Share(ImmutableArray.CreateRange(groups, rows => rows.Count));
        ImmutableArray<RowRun> runs = valid.IsEmpty || keys.IsEmpty ? [] : [new(0, keys.Length)];
        var heights = _y.BindHeights(layer.Key!, counts, runs, static _ => null);

        var table = new PreparedTable([
            new PreparedColumn<T>("category", data.Values.WithValues(keys)) { IsCategory = true },
            new PreparedColumn<int>("count", counts),
        ])
        {
            SourceRows = Drain(groups),
            OmittedRows = omitted,
        };

        return new(layer.Key!, MarkKind.Bars, layer.Title,
            [new PreparedColumn<int>("x", Column.Share([.. Enumerable.Range(0, keys.Length)])), heights],
            runs, new GroupSource(), table);
    }

    public PreparedLayer Histogram<T>(Layer layer, HistogramData<T> data)
        where T : notnull
    {
        var omitted = Missing(layer, data.Values, data.Missing);
        var below = ImmutableArray.CreateBuilder<int>();
        var above = ImmutableArray.CreateBuilder<int>();
        var edges = data.Bins.Limits;
        var groups = Groups(edges.Length - 1);
        var included = 0;
        _x.RequireNumeric(layer.Key!, data.Values.Name);
        _y.RequireNumeric(layer.Key!);

        if (NumberReader.Find<T>() is not { } reader || data.Values.Categories is not null)
        {
            faults.Add(new(PlotDiagnosticCode.AxisTypeMismatch, "A histogram needs numeric observations.", key, layer.Key, "x"));
        }
        else
        {
            for (var i = 0; i < data.Values.Values.Length; i++)
            {
                cancellation.Check();
                if (!data.Values.IsValid(i))
                {
                    continue;
                }

                var value = data.Values.Values[i];
                if (!reader.IsFinite(value))
                {
                    faults.Add(new(PlotDiagnosticCode.InvalidData, "A histogram needs finite observations.", key, layer.Key, "x", i));
                    continue;
                }

                var index = data.Bins.Find(value, reader);
                if (index == -1)
                {
                    below.Add(i);
                }
                else if (index == ~edges.Length)
                {
                    above.Add(i);
                }
                else
                {
                    // At the last edge the observation belongs to the interval on its left.
                    var bin = index < 0 ? ~index - 1 : Math.Min(index, groups.Length - 1);
                    groups[bin].Add(i);
                    included++;
                }
            }
        }

        ImmutableArray<RowRun> runs = included == 0 ? [] : [new(0, groups.Length)];
        var counts = new PreparedColumn<int>("count", Column.Share(ImmutableArray.CreateRange(groups, rows => rows.Count)));
        var density = ImmutableArray.CreateBuilder<ExactNumber>(groups.Length);
        if (included > 0)
        {
            _x.CheckValue(edges[0], layer.Key!);
            _x.Include(edges[0], data.Bins.FromDouble);
            _x.Include(edges[^1], data.Bins.FromDouble);
            _y.IncludeZero(layer.Key!, isBaseline: true);
            for (var i = 0; i < groups.Length; i++)
            {
                cancellation.Check();
                var count = ExactNumber.FromInteger(groups[i].Count);
                var height = count / (ExactNumber.FromInteger(included) * (edges[i + 1] - edges[i]));
                density.Add(height);
                if (data.Scale == HistogramScale.Count)
                {
                    _y.Include(count);
                }
                else
                {
                    _y.Include(height, data.Bins.FromDouble);
                }
            }
        }

        var densities = new FractionColumn("density", density.DrainToImmutable());
        var lower = data.Bins.Lower;
        var upper = data.Bins.Upper;
        var table = new PreparedTable(included == 0 ? [] : [lower, upper, counts, densities])
        {
            SourceRows = included == 0 ? [] : Drain(groups),
            OmittedRows = omitted,
            UnderflowRows = below.DrainToImmutable(),
            OverflowRows = above.DrainToImmutable(),
        };

        return new(layer.Key!, MarkKind.Rectangles, layer.Title,
            [lower, upper, new PreparedColumn<int>("baseline", Column.Copy(new int[groups.Length])),
                data.Scale == HistogramScale.Count ? counts : densities],
            runs, new GroupSource(), table);
    }

    private ImmutableArray<int> Missing<T>(Layer layer, Column<T> values, MissingObservationHandling policy, string channel = "x")
        where T : notnull
    {
        var rows = ImmutableArray.CreateBuilder<int>();
        for (var i = 0; i < values.Values.Length; i++)
        {
            cancellation.Check();
            if (!values.IsValid(i))
            {
                if (policy == MissingObservationHandling.Reject)
                {
                    faults.Add(new(PlotDiagnosticCode.InvalidData, "A statistic needs a value or explicit omission.",
                        key, layer.Key, channel, i));
                }

                rows.Add(i);
            }
        }

        return rows.DrainToImmutable();
    }

    // There can be as many groups as rows.
    private ImmutableArray<ImmutableArray<int>.Builder> Groups(int count)
    {
        return [.. Enumerable.Range(0, count).Select(_ =>
        {
            cancellation.Check();
            return ImmutableArray.CreateBuilder<int>();
        })];
    }

    private ImmutableArray<ImmutableArray<int>> Drain(ImmutableArray<ImmutableArray<int>.Builder> groups)
    {
        return ImmutableArray.CreateRange(groups, rows =>
        {
            cancellation.Check();
            return rows.DrainToImmutable();
        });
    }
}
