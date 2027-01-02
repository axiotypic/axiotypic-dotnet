// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;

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
        var runs = FindRuns(data.Positions.Values.Length, Complete);
        var positions = horizontal ? _y : _x;
        var position = band
            ? _x.BindContinuous(layer.Key!, data.Positions, runs)
            : positions.Bind(layer.Key!, data.Positions, runs);
        var scale = horizontal ? _x : _y;
        var lower = scale.BindContinuous(layer.Key!, data.Lower, runs);
        var upper = scale.BindContinuous(layer.Key!, data.Upper, runs);

        // The painter uses the original row numbers and category indices. The table keeps the caller's category keys.
        var rows = new CompleteRows(runs, data.Positions.Values.Length);
        var table = new PreparedTable([
            rows.Keep("position", data.Positions, cancellation) with { IsCategory = positions.IsCategorical },
            rows.Keep("lower", data.Lower, cancellation),
            rows.Keep("upper", data.Upper, cancellation),
        ], rows, cancellation)
        {
            Interval = data.Interval,
        };
        return new(layer.Key!, data.Kind, layer.Title, [position, lower, upper], runs, new RowSource(), table)
        {
            Caps = data.Caps,
        };

        bool Complete(int row)
        {
            if (!data.Positions.IsValid(row) || !data.Lower.IsValid(row) || !data.Upper.IsValid(row))
            {
                return false;
            }

            if (band)
            {
                CheckPosition(layer, data.Positions, positionReader, row, ref previousRow, "Band");
            }

            var low = data.Lower.Values[row];
            var high = data.Upper.Values[row];
            if ((UtcInstant.Supports<T>() || (reader is not null && reader.IsFinite(low) && reader.IsFinite(high)))
                && Comparer<T>.Default.Compare(low, high) > 0)
            {
                faults.Add(new(
                    PlotDiagnosticCode.InvalidData,
                    string.Create(CultureInfo.InvariantCulture,
                        $"The lower endpoint exceeds the upper endpoint in row {row} of layer '{MessageText.Describe(layer.Key!)}'."),
                    key, layer.Key, horizontal ? "x" : "y", row));
            }

            return true;
        }
    }
}
