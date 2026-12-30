// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    // Check the complete observations in their original type. A gap breaks the drawing but does not
    // let a later run fold back over an earlier one.
    private ImmutableArray<RowRun> CurveRows<TX, TY>(Layer layer, Column<TX> x, Column<TY> y, string mark)
        where TX : notnull
        where TY : notnull
    {
        var reader = NumberReader.Find<TX>();
        var previous = -1;
        return FindRuns(x.Values.Length, Complete);

        bool Complete(int row)
        {
            if (!x.IsValid(row) || !y.IsValid(row))
            {
                return false;
            }

            CheckPosition(layer, x, reader, row, ref previous, mark);
            return true;
        }
    }

    private void CheckPosition<T>(
        Layer layer, Column<T> positions, NumberReader<T>? reader, int row, ref int previous, string mark)
        where T : notnull
    {
        if (!UtcInstant.Supports<T>() && reader?.IsFinite(positions.Values[row]) != true)
        {
            return;
        }

        if (previous >= 0 && Comparer<T>.Default.Compare(positions.Values[previous], positions.Values[row]) >= 0)
        {
            faults.Add(new(
                PlotDiagnosticCode.InvalidData,
                string.Create(CultureInfo.InvariantCulture,
                    $"{mark} positions must increase. Check row {row} of layer '{MessageText.Describe(layer.Key!)}'."),
                key, layer.Key, "x", row));
        }

        previous = row;
    }
}
