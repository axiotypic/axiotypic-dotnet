// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>A bar for each row, from zero to the height that the caller gives.</summary>
internal sealed record BarData<TX, TY>(Column<TX> Categories, Column<TY> Heights) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override bool NeedsCategories => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        var key = layer.Key!;
        var hasCategory = panel.X.FindPresent(Categories);
        var runs = PanelPreparation.FindRuns(Categories.Values.Length, row => hasCategory(row) && Heights.IsValid(row));
        var x = panel.X.AddCategories(key, Categories, needsBand: true);
        var y = panel.Y.AddNumbers(key, Heights, runs);
        if (!runs.IsEmpty)
        {
            panel.Y.IncludeZero();
        }

        ReportRepeats(key, x.Positions, runs, panel);
        return new(key, MarkKind.Bars, layer.Title, [x, y], runs, new RowSource(), null);
    }

    // Two bars at one place would hide each other. Grouping or stacking them is a choice for the caller.
    private static void ReportRepeats(
        string layer, ImmutableArray<int> positions, ImmutableArray<RowRun> runs, PanelPreparation panel)
    {
        var firstRows = new Dictionary<int, int>();
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                if (positions[row] >= 0 && !firstRows.TryAdd(positions[row], row))
                {
                    panel.X.Report(
                        PlotDiagnosticCode.InvalidData,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Layer '{Preparation.Shorten(layer)}' has the same category in rows {firstRows[positions[row]]} and {row}. Give each category one bar."),
                        layer,
                        row);
                }
            }
        }
    }
}

/// <summary>A bar for each category, as high as the number of rows that have it.</summary>
internal sealed record CountData<T>(Column<T> Values) : MarkData
    where T : notnull
{
    public override bool NeedsCategories => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        var key = layer.Key!;
        var categories = PreparedCategories<T>.Create(Values);
        var places = panel.X.PlaceCategories(key, categories, needsBand: true);
        ReportSharedPlaces(key, categories.Texts, places, panel.X);
        var (counts, source) = Count(categories, key, panel);
        var heights = Column.Share(counts);
        ImmutableArray<RowRun> runs = counts.IsEmpty ? [] : [new(0, counts.Length)];
        var y = panel.Y.AddNumbers(key, heights, runs);
        if (!runs.IsEmpty)
        {
            panel.Y.IncludeZero();
        }

        var keys = Column.Share(categories.Values);
        return new(
            key,
            MarkKind.Bars,
            layer.Title,
            [new PreparedCategoryColumn<T>("x", keys, places), y],
            runs,
            source,
            new([
                categories.Keys,
                new PreparedColumn<int>("position", Column.Share(places)),
                new PreparedColumn<string>("text", Column.Share(categories.Texts)),
                new PreparedColumn<int>("count", heights),
            ]))
        {
            // Numerics skips a missing value too, unless the categories list it.
            Excluded = [.. Enumerable.Range(0, Values.Values.Length).Where(row => !Values.IsValid(row) && categories.IndexOf(Values.Values[row]) < 0)],
        };
    }

    // The axis can have a looser rule for equal categories than this layer. One bar would then hide another.
    private static void ReportSharedPlaces(
        string layer, ImmutableArray<string> texts, ImmutableArray<int> places, ScalePreparation scale)
    {
        var first = new Dictionary<int, int>();
        for (var i = 0; i < places.Length; i++)
        {
            if (places[i] >= 0 && !first.TryAdd(places[i], i))
            {
                scale.Report(
                    PlotDiagnosticCode.InvalidData,
                    $"Layer '{Preparation.Shorten(layer)}' has the categories '{Preparation.Shorten(texts[first[places[i]]])}' and " +
                    $"'{Preparation.Shorten(texts[i])}', which have one place on the {scale.Name} axis of panel '{scale.Panel}'. Count them as one.",
                    layer);
            }
        }
    }

    private (ImmutableArray<int> Counts, RowSetSource Source) Count(
        PreparedCategories<T> categories, string layer, PanelPreparation panel)
    {
        var values = Values.Values;
        var counts = new int[categories.Values.Length];
        var places = new int[values.Length];
        for (var row = 0; row < places.Length; row++)
        {
            places[row] = categories.IndexOf(values[row]);
            if (places[row] >= 0)
            {
                counts[places[row]]++;
            }
            else if (Values.IsValid(row))
            {
                panel.X.ReportUndeclared(layer, row);
            }
        }

        // Each set starts where the one before it ends. Filling the sets in row order keeps the rows of each in order.
        var offsets = new int[counts.Length + 1];
        for (var i = 0; i < counts.Length; i++)
        {
            offsets[i + 1] = offsets[i] + counts[i];
        }

        var next = offsets.AsSpan(..^1).ToArray();
        var rows = new int[offsets[^1]];
        for (var row = 0; row < places.Length; row++)
        {
            if (places[row] >= 0)
            {
                rows[next[places[row]]++] = row;
            }
        }

        return ([.. counts], new([.. offsets], [.. rows]));
    }
}

/// <summary>A bar for each bin, as wide as the bin.</summary>
internal sealed record HistogramData<T>(Column<T> Values, Bins Bins, HistogramScale Scale, MissingValues Missing) : MarkData
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        var key = layer.Key!;
        var edges = Bins.Exact;
        panel.X.AddLimits(key, edges[0], edges[^1]);
        var rows = Enumerable.Range(0, Values.Values.Length);
        var excluded = ImmutableArray.CreateRange(rows.Where(row => !Values.IsValid(row)));
        var reader = FindReader(key, excluded, panel);
        var counts = reader is null
            ? HistogramCounts.Empty(Bins.Count)
            : HistogramCounts.Create(Values.Values, rows.Where(Values.IsValid), reader, edges);
        var densities = counts.FindDensities(edges);

        // With no value in any bin, a count is zero but a density has no value.
        var hasBars = Scale == HistogramScale.Count || counts.Source.Rows.Length > 0;
        ImmutableArray<RowRun> runs = hasBars ? [new(0, Bins.Count)] : [];
        PreparedColumn top;
        if (Scale == HistogramScale.Count)
        {
            top = panel.Y.AddNumbers(key, Column.Share(counts.Counts), runs, "top");
        }
        else if (densities.Any(double.IsInfinity))
        {
            top = new PreparedColumn<double>("top", Column.Share(densities));
            panel.Y.Report(
                PlotDiagnosticCode.InvalidData,
                $"Layer '{Preparation.Shorten(key)}' has a bin that is so narrow that its density is too large for a Double.",
                key);
        }
        else
        {
            top = panel.Y.AddNumbers(key, Column.Share(densities), runs, "top");
        }

        if (hasBars)
        {
            panel.Y.IncludeZero();
        }

        return new(
            key,
            MarkKind.Rectangles,
            layer.Title,
            [
                Bins.Lower("left"),
                Bins.Upper("right"),
                new PreparedColumn<int>("bottom", Column.Share<int>([.. new int[Bins.Count]])),
                top,
            ],
            runs,
            counts.Source,
            new(
                [
                    Bins.Lower("lower"),
                    Bins.Upper("upper"),
                    new PreparedColumn<int>("count", Column.Share(counts.Counts)),
                    new PreparedColumn<double>("density", Column.Share(densities)),
                ],
                counts.Below,
                counts.Above))
        {
            Excluded = excluded,
        };
    }

    /// <summary>Returns the reader of the values, or null after it reports what stops the calculation.</summary>
    private NumberReader<T>? FindReader(string layer, ImmutableArray<int> missing, PanelPreparation panel)
    {
        var reader = panel.X.FindReader(layer, Values);
        var isComplete = reader is not null && Values.Categories is null;
        if (Missing == MissingValues.Reject && !missing.IsEmpty)
        {
            isComplete = false;
            panel.X.Report(
                PlotDiagnosticCode.MissingValue,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Layer '{Preparation.Shorten(layer)}' has {missing.Length} missing {(missing.Length == 1 ? "value" : "values")} in its x channel. The first is in row {missing[0]}. Use {nameof(MissingValues)}.{nameof(MissingValues.Omit)} to leave them out of the statistic."),
                layer,
                missing[0]);
        }

        for (var row = 0; row < Values.Values.Length && reader is not null; row++)
        {
            if (Values.IsValid(row) && !reader.IsFinite(Values.Values[row]))
            {
                isComplete = false;
                panel.X.Report(
                    PlotDiagnosticCode.InvalidData,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Layer '{Preparation.Shorten(layer)}' has an infinite value in row {row} of its x channel. A histogram needs finite values."),
                    layer,
                    row);
            }
        }

        return isComplete ? reader : null;
    }
}

/// <summary>A filled rectangle for each row.</summary>
internal sealed record RectangleData<TX, TY>(Column<TX> Left, Column<TX> Right, Column<TY> Bottom, Column<TY> Top) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        var key = layer.Key!;
        var runs = PanelPreparation.FindRuns(
            Left.Values.Length, row => Left.IsValid(row) && Right.IsValid(row) && Bottom.IsValid(row) && Top.IsValid(row));
        PreparedColumn[] channels =
        [
            panel.X.AddNumbers(key, Left, runs, "left"),
            panel.X.AddNumbers(key, Right, runs, "right"),
            panel.Y.AddNumbers(key, Bottom, runs, "bottom"),
            panel.Y.AddNumbers(key, Top, runs, "top"),
        ];
        ReportReversed(panel.X, Left, Right, "left", "right");
        ReportReversed(panel.Y, Bottom, Top, "bottom", "top");
        return new(key, MarkKind.Rectangles, layer.Title, [.. channels], runs, new RowSource(), null);

        void ReportReversed<T>(ScalePreparation scale, Column<T> low, Column<T> high, string lowName, string highName)
            where T : notnull
        {
            // Without a reader, the type is already a fault.
            if (NumberReader.Find<T>() is null)
            {
                return;
            }

            foreach (var run in runs)
            {
                for (var row = run.Start; row < run.Start + run.Length; row++)
                {
                    if (Comparer<T>.Default.Compare(low.Values[row], high.Values[row]) > 0)
                    {
                        scale.Report(
                            PlotDiagnosticCode.InvalidData,
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Layer '{Preparation.Shorten(key)}' has a {lowName} above its {highName} in row {row}. Swap the two."),
                            key,
                            row);
                    }
                }
            }
        }
    }
}

/// <summary>A line across the whole panel at one value.</summary>
internal sealed record RuleData<T>(T Value, bool IsVertical) : MarkData
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        ImmutableArray<RowRun> runs = [new(0, 1)];
        var place = (IsVertical ? panel.X : panel.Y).AddNumbers(layer.Key!, Column.Share([Value]), runs);
        return new(layer.Key!, MarkKind.Rule, layer.Title, [place], runs, new RowSource(), null);
    }
}
