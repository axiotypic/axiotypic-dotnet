// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    // With the default options, two distinct values always give the same shape up to scale. In simulations with ten
    // observations, nine samples out of ten put less than 40% of the probability in the wrong place. With five observations
    // it was about 50%. See https://github.com/axiotypic/axiotypic-dotnet/pull/1655.
    private const int FewestValuesWithAShape = 10;

    public PreparedLayer Violin<TKey, T>(Layer layer, ViolinData<TKey, T> data)
        where TKey : notnull
        where T : notnull
    {
        var source = new ViolinSource([], data.Options);
        var isLinear = _y.RequireLinear(layer.Key!, "A violin plot needs a linear axis. On another scale, shapes with equal areas would not look equal.");
        if (!isLinear || GroupSamples(layer, data.Categories, data.Values, data.Missing, "violin plot") is not { } samples)
        {
            return Failed();
        }

        var before = faults.Count;
        var values = data.Values.Values;
        var (groups, keys, reader, omitted) = samples;
        var density = data.Options.Density;
        var violins = new List<ViolinSummary>();
        for (var i = 0; i < groups.Length; i++)
        {
            cancellation.Check();
            if (groups[i].IsEmpty)
            {
                continue;
            }

            var order = SortRows(groups[i], values);
            var differ = Comparer<T>.Default.Compare(values[order[0]], values[order[^1]]) != 0;
            var curve = CheckLimits(groups[i]) && differ && order.Length >= FewestValuesWithAShape
                ? Estimate(order, data.Categories.Label(keys[i]))
                : null;
            violins.Add(new(i, groups[i], curve, Quartile(order, 1, values, reader), Quartile(order, 2, values, reader),
                Quartile(order, 3, values, reader)));
        }

        if (faults.Count != before)
        {
            return Failed();
        }

        // The estimator returns a curve without points for a missing value. It stands for the categories drawn as points.
        var none = KernelDensity.Estimate<double>([double.NaN]);
        var peaks = violins.Select(violin => violin.Curve is { } curve ? TensorPrimitives.Max(curve.Heights.Span) : double.NaN).ToArray();
        var highest = peaks.Where(double.IsFinite).DefaultIfEmpty(double.NaN).Max();
        var outlines = ImmutableArray.CreateBuilder<ViolinOutline?>(violins.Count);
        var widths = new double[violins.Count];
        for (var i = 0; i < violins.Count; i++)
        {
            cancellation.Check();
            var full = data.Options.Scale == ViolinScale.EqualArea ? highest : peaks[i];
            widths[i] = 2 * ViolinOutline.MaxHalfWidth * (peaks[i] / full);
            outlines.Add(violins[i].Curve is { } curve ? new(curve, full) : null);
        }

        var table = new PreparedTable([
            new PreparedColumn<TKey>("category", data.Categories.WithValues([.. violins.Select(violin => keys[violin.Category])])) { IsCategory = true },
            new PreparedColumn<int>("count", Column.Share<int>([.. violins.Select(violin => violin.Rows.Length)])),
            new PreparedColumn<string>("shape", Column.Share<string>([.. violins.Select(violin => violin.Curve is null ? "points" : "density")])),
            new PreparedColumn<ViolinScale>("scale", Column.Share<ViolinScale>([.. Enumerable.Repeat(data.Options.Scale, violins.Count)])),
            new PreparedColumn<double>("bandwidth", Column.Share<double>([.. violins.Select(violin => violin.Curve?.Bandwidth ?? double.NaN)])),
            new PreparedColumn<double>("width", Column.Share<double>([.. widths])),
            new PreparedColumn<QuantileMethod>("method", Column.Share<QuantileMethod>([.. Enumerable.Repeat(QuantileMethod.Linear, violins.Count)])),
            new FractionColumn("lowerQuartile", [.. violins.Select(violin => violin.LowerQuartile)]),
            new FractionColumn("median", [.. violins.Select(violin => violin.Median)]),
            new FractionColumn("upperQuartile", [.. violins.Select(violin => violin.UpperQuartile)]),
            new PreparedColumn<DensityCurve>(ViolinSource.Density, Column.Share<DensityCurve>([.. violins.Select(violin => violin.Curve ?? none)])),
        ])
        {
            SourceRows = [.. violins.Select(violin => violin.Rows)],
            OmittedRows = omitted,
        };

        // A run has the quartiles of a shape, or the values of a category that is drawn as points. Keep the outlines apart. Their
        // widths near the tails are so small that layout would report positions that coincide.
        var runs = ImmutableArray.CreateBuilder<RowRun>(violins.Count);
        var x = ImmutableArray.CreateBuilder<int>();
        var y = ImmutableArray.CreateBuilder<ExactNumber>();
        foreach (var violin in violins)
        {
            cancellation.Check();
            var start = y.Count;
            if (violin.Curve is null)
            {
                y.AddRange(violin.Rows.Select(Read));
            }
            else
            {
                y.Add(violin.LowerQuartile);
                y.Add(violin.Median);
                y.Add(violin.UpperQuartile);
            }

            runs.Add(new(start, y.Count - start));
            x.AddRange(Enumerable.Repeat(violin.Category, y.Count - start));
        }

        return new(layer.Key!, MarkKind.Violin, layer.Title,
            [new PreparedColumn<int>("x", Column.Share(x.DrainToImmutable())), new FractionColumn("y", y.DrainToImmutable())],
            runs.MoveToImmutable(), source with { Outlines = outlines.MoveToImmutable() }, table);

        PreparedLayer Failed() => new(layer.Key!, MarkKind.Violin, layer.Title, [], [], source, null);

        ExactNumber Read(int row)
        {
            cancellation.Check();
            return reader.ToExact(values[row]);
        }

        // Compare exactly. A decimal just above a limit can round to the limit as a double.
        bool CheckLimits(ImmutableArray<int> rows)
        {
            ExactNumber? lower = double.IsFinite(density.Lower) ? ExactNumber.FromDouble(density.Lower) : null;
            ExactNumber? upper = double.IsFinite(density.Upper) ? ExactNumber.FromDouble(density.Upper) : null;
            if (lower is null && upper is null)
            {
                return true;
            }

            var found = faults.Count;
            foreach (var row in rows)
            {
                var value = Read(row);
                if ((lower is { } first && value.CompareTo(first) < 0) || (upper is { } last && value.CompareTo(last) > 0))
                {
                    faults.Add(new(PlotDiagnosticCode.InvalidData,
                        $"The value in row {row} lies outside the limits of the violin plot.", key, layer.Key, "y", row));
                }
            }

            return faults.Count == found;
        }

        DensityCurve? Estimate(int[] order, string category)
        {
            var sample = Array.ConvertAll(order, row => Read(row).ToDouble());
            DensityCurve? curve = null;

            // The estimator takes no token, so this is the last check until it has the whole curve.
            cancellation.Check();
            try
            {
                curve = KernelDensity.Estimate<double>(sample, density);
            }
            catch (NumericsArgumentException)
            {
                // Report it below, with the category.
            }

            // Rounding can leave a bandwidth rule with just one distinct value. An infinite sample also gives no curve.
            if (curve is null || curve.Points.IsEmpty)
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData,
                    $"A double cannot hold the density of category '{MessageText.Describe(category)}'. If its values are close together for "
                    + "their size, subtract a constant from them. If they are very large or very small, change their unit. A bandwidth "
                    + "that is very small beside the values has the same effect.",
                    key, layer.Key, "y"));
                return null;
            }

            _y.Include(ExactNumber.FromDouble(curve.Points.Span[0]), fromDouble: true);
            _y.Include(ExactNumber.FromDouble(curve.Points.Span[^1]), fromDouble: true);
            return curve;
        }
    }

    private sealed record ViolinSummary(
        int Category, ImmutableArray<int> Rows, DensityCurve? Curve, ExactNumber LowerQuartile, ExactNumber Median, ExactNumber UpperQuartile);
}

/// <summary>The shapes of a violin plot, one for each run.</summary>
/// <param name="Outlines">The shape of each category, or null for a category that is drawn as points.</param>
/// <param name="Options">How the shapes were made.</param>
internal sealed record ViolinSource(ImmutableArray<ViolinOutline?> Outlines, ViolinOptions Options) : SourceMap
{
    /// <summary>The name of the table column that holds the curves.</summary>
    public const string Density = "density";
}

/// <summary>A density curve and the density that gets the full width.</summary>
internal sealed record ViolinOutline(DensityCurve Curve, double FullDensity)
{
    /// <summary>The greatest distance from the center of a category to the edge of a shape, the same as for a bar.</summary>
    public const double MaxHalfWidth = 0.4;
}
