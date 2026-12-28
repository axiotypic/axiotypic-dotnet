// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.Modeling;

internal sealed class TreatmentFeature : Feature
{
    private readonly string _reference;
    private readonly string[]? _levels;
    private readonly string? _unknownLevel;

    internal TreatmentFeature(ColumnRef<string> source, string reference, string[]? levels, string? unknownLevel)
        : base(source)
    {
        _reference = reference;
        _levels = levels is null ? null : Array.ConvertAll(levels, key =>
            key?.Trim() ?? throw new ArgumentException("Levels cannot be null.", nameof(levels)));
        _unknownLevel = unknownLevel;
    }

    internal override FittedFeature Fit(FrameColumnIndex train, DesignMatrixBuilder builder, int[]? sourceRows)
    {
        var column = (ColumnRef<string>)Source;
        // Use the frame operation so unused categories and their order follow the same trim as the rows.
        var series = (ReadOnlySeries<string>)column.Trim().Evaluate(train);
        var values = series.AsReadOnlySpan();
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is null)
            {
                throw Missing(column.Name, sourceRows?[row] ?? row, nameof(train));
            }
        }

        var levels = series.IsCategorical
            ? DesignMatrixBuilder.Levels(column.Name, series, _levels)
            : Undeclared(series);
        // Comparer<string>.Default reads the current culture at each comparison. The index must keep the
        // comparison rules it was built with, even if a later caller runs under a different culture.
        if (levels.Comparers.Sort == Comparer<string>.Default)
        {
            levels = new CategoryLookup<string>([.. levels.Keys], StringComparer.CurrentCulture);
        }

        if (levels.IndexOf(_reference) < 0)
        {
            throw new ArgumentException($"Unknown reference level for '{column.Name}'.", nameof(train));
        }

        // Report the source position before adding the reserved key or encoding a subset of the frame.
        if (_levels is not null && (_unknownLevel is not null || sourceRows is not null))
        {
            for (var row = 0; row < values.Length; row++)
            {
                if (levels.IndexOf(values[row]) < 0)
                {
                    throw new ArgumentException($"Unknown training level of '{column.Name}' at row {sourceRows?[row] ?? row}.", nameof(train));
                }
            }
        }

        if (_unknownLevel is not null)
        {
            var extended = levels.Extend([_unknownLevel]);
            if (extended == levels)
            {
                throw new ArgumentException($"The unknown level of '{column.Name}' must be a new key.", nameof(train));
            }

            levels = extended;
        }

        builder.PreparedCategorical(column.Name, values, levels, Coding.Treatment(_reference));
        return new FittedTreatmentFeature(column, levels, _unknownLevel);
    }

    private CategoryLookup<string> Undeclared(ReadOnlySeries<string> series)
    {
        var lookup = new CategoryLookup<string>(series.Categories, []);
        if (_levels is null)
        {
            return lookup.Extend(series.AsReadOnlySpan());
        }

        var keys = lookup.Extend(_levels);
        if (keys.Keys.Count != _levels.Length)
        {
            throw new ArgumentException($"The levels of '{Source.Name}' must be distinct after trimming.");
        }

        return keys;
    }

    internal static ArgumentException Missing(string name, int row, string parameterName) =>
        new($"Missing text in '{name}' at row {row}.", parameterName);
}
