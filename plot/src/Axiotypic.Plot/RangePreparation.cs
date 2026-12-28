// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Ranges<TPosition, T>(Layer layer, RangeData<TPosition, T> data)
        where TPosition : notnull
        where T : notnull
    {
        var horizontal = data.Kind == MarkKind.RangeX;
        var band = data.Kind == MarkKind.Band;
        var positionReader = band ? NumberReader.Find<TPosition>() : null;
        var previousRow = -1;
        var reader = NumberReader.Find<T>();
        var sources = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        var omitted = ImmutableArray.CreateBuilder<int>();
        var runs = FindRuns(data.Positions.Values.Length, Complete);
        var positions = horizontal ? _y : _x;
        var position = band
            ? _x.BindContinuous(layer.Key!, data.Positions, runs)
            : positions.Bind(layer.Key!, data.Positions, runs);
        var scale = horizontal ? _x : _y;
        var lower = scale.BindContinuous(layer.Key!, data.Lower, runs);
        var upper = scale.BindContinuous(layer.Key!, data.Upper, runs);

        // The painter uses the original row numbers and category indices. The table keeps the caller's category keys.
        var table = new PreparedTable([Keep("position", data.Positions) with { IsCategory = positions.IsCategorical }, Keep("lower", data.Lower), Keep("upper", data.Upper)])
        {
            SourceRows = sources.DrainToImmutable(),
            OmittedRows = omitted.DrainToImmutable(),
        };
        return new(layer.Key!, data.Kind, layer.Title, [position, lower, upper], runs, new RowSource(), table)
        {
            Caps = data.Caps,
        };

        bool Complete(int row)
        {
            if (!data.Positions.IsValid(row) || !data.Lower.IsValid(row) || !data.Upper.IsValid(row))
            {
                omitted.Add(row);
                return false;
            }

            // Compare in the original type, even when two integers have the same nearest double.
            if (band && (UtcInstant.Supports<TPosition>() || positionReader?.IsFinite(data.Positions.Values[row]) == true))
            {
                // Keep the order across a gap as well. A later run must not fold back over an earlier one.
                if (previousRow >= 0 && Comparer<TPosition>.Default.Compare(data.Positions.Values[previousRow], data.Positions.Values[row]) >= 0)
                {
                    faults.Add(new(
                        PlotDiagnosticCode.InvalidData,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Band positions must increase. Check row {row} of layer '{Preparation.Shorten(layer.Key!)}'."),
                        key, layer.Key, "x", row));
                }

                previousRow = row;
            }

            var low = data.Lower.Values[row];
            var high = data.Upper.Values[row];
            if ((UtcInstant.Supports<T>() || (reader is not null && reader.IsFinite(low) && reader.IsFinite(high)))
                && Comparer<T>.Default.Compare(low, high) > 0)
            {
                faults.Add(new(
                    PlotDiagnosticCode.InvalidData,
                    string.Create(CultureInfo.InvariantCulture,
                        $"The lower endpoint exceeds the upper endpoint in row {row} of layer '{Preparation.Shorten(layer.Key!)}'."),
                    key, layer.Key, horizontal ? "x" : "y", row));
            }

            sources.Add([row]);
            return true;
        }

        PreparedColumn Keep<TValue>(string name, Column<TValue> column)
            where TValue : notnull
        {
            if (omitted.Count == 0)
            {
                return new PreparedColumn<TValue>(name, column);
            }

            var kept = ImmutableArray.CreateBuilder<TValue>(sources.Count);
            foreach (var run in runs)
            {
                kept.AddRange(column.Values.AsSpan(run.Start, run.Length));
            }

            return new PreparedColumn<TValue>(name, column.WithValues(kept.MoveToImmutable()));
        }
    }
}
