// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Text<TX, TY>(Layer layer, TextData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        // Choose the rows first, so that a position without a label does not change the limits.
        var length = data.X.Values.Length;
        var runs = FindRuns(length, row => data.X.IsValid(row) && data.Y.IsValid(row)
            && data.Labels.IsValid(row) && !string.IsNullOrWhiteSpace(data.Labels.Values[row]));
        var x = _x.Bind(layer.Key!, data.X, runs);
        var y = _y.Bind(layer.Key!, data.Y, runs);
        var rows = new CompleteRows(runs, length);
        var table = new PreparedTable([
            rows.Keep("x", data.X, cancellation) with { IsCategory = _x.IsCategorical },
            rows.Keep("y", data.Y, cancellation) with { IsCategory = _y.IsCategorical },
            rows.Keep(TextSource.Channel, data.Labels, cancellation),
        ], rows, cancellation);
        return new(layer.Key!, MarkKind.Text, layer.Title, [x, y], runs, new TextSource(data.Labels), table);
    }
}

/// <summary>Each row of the channels is the row at the same place in the caller's data, and so is its label.</summary>
internal sealed record TextSource(Column<string> Labels) : SourceMap
{
    /// <summary>The name of the column with the labels, and the channel of a problem with one.</summary>
    public const string Channel = "label";
}
