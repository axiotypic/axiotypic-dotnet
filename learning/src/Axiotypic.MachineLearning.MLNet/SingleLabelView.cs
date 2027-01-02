// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Appends a Single copy of a checked numeric label to each row of a view.</summary>
internal sealed class SingleLabelView(IDataView input, DataViewSchema.Column label, string output) : IDataView
{
    private readonly AppendedColumn _column = new(input.Schema, label, output, row => CreateGetter(row, label));

    public bool CanShuffle => input.CanShuffle;

    public DataViewSchema Schema => _column.Schema;

    public long? GetRowCount() => input.GetRowCount();

    public DataViewRowCursor GetRowCursor(IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand = null) =>
        _column.GetRowCursor(input, columnsNeeded, rand);

    // ML.NET allows fewer cursors than it asks for.
    public DataViewRowCursor[] GetRowCursorSet(IEnumerable<DataViewSchema.Column> columnsNeeded, int n, Random? rand = null)
    {
#pragma warning disable CA2000 // The caller disposes each cursor in the array.
        var cursor = GetRowCursor(columnsNeeded, rand);
#pragma warning restore CA2000
        return [cursor];
    }

    private static ValueGetter<float> CreateGetter(DataViewRow row, DataViewSchema.Column label)
    {
        if (label.Type.RawType == typeof(float))
        {
            return row.GetGetter<float>(label);
        }

        var getter = row.GetGetter<double>(label);
        return (ref float value) =>
        {
            var target = 0.0;
            getter(ref target);
            value = DataViews.ToSingle(target);
        };
    }
}
