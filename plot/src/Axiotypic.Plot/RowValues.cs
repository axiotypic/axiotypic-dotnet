// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>A number for each row of a layer beside its position, such as the one that gives a point its color.</summary>
/// <remarks>
/// Row 7 here is row 7 of the positions. The values keep their original length until a table leaves out rows, and
/// <see cref="CompleteRows"/> then leaves out the same rows of every column. A value therefore never moves to another point.
/// </remarks>
internal abstract record RowValues
{
    public abstract int Length { get; }

    public static RowValues Create<T>(Column<T> column)
        where T : notnull => new RowValues<T>(column);

    /// <summary>Takes the values into the limits of a scale, and returns them at their original rows.</summary>
    /// <param name="layer">The key of the layer.</param>
    /// <param name="runs">The rows with a position. The limits use those that also have a value here.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="cancellation">Stops the search for missing values.</param>
    /// <param name="any">Whether any of the rows has a value.</param>
    public abstract PreparedColumn Bind(
        string layer, ImmutableArray<RowRun> runs, ScalePreparation scale, PreparationCancellation cancellation, out bool any);

    /// <summary>Makes the column of a table, with a missing value for each kept row that has none.</summary>
    public abstract PreparedColumn Keep(string name, CompleteRows rows, PreparationCancellation cancellation);
}

/// <inheritdoc cref="RowValues"/>
internal sealed record RowValues<T>(Column<T> Column) : RowValues
    where T : notnull
{
    public override int Length => Column.Values.Length;

    public override PreparedColumn Bind(
        string layer, ImmutableArray<RowRun> runs, ScalePreparation scale, PreparationCancellation cancellation, out bool any)
    {
        var present = ImmutableArray.CreateBuilder<RowRun>();
        foreach (var run in runs)
        {
            var end = run.Start + run.Length;
            var start = run.Start;
            for (var row = run.Start; row <= end; row++)
            {
                cancellation.Check();
                if (row < end && Column.IsValid(row))
                {
                    continue;
                }

                if (row > start)
                {
                    present.Add(new(start, row - start));
                }

                start = row + 1;
            }
        }

        any = present.Count > 0;
        return scale.BindContinuous(layer, Column, present.DrainToImmutable());
    }

    public override PreparedColumn Keep(string name, CompleteRows rows, PreparationCancellation cancellation) =>
        rows.Keep(name, Column, cancellation);
}
