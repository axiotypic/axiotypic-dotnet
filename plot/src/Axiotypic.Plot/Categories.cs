// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Match keys before formatting labels. A series can have a comparer of its own.</summary>
internal sealed class Categories<T>
    where T : notnull
{
    // Anyone who supplies the data chooses the keys, and it is easy to choose numbers with the same default hash.
    private readonly Dictionary<T, int> _seen = new(SeededEqualityComparer<T>.Instance);
    private readonly Column<T> _column;

    public Categories(Column<T> column, PreparationCancellation cancellation)
    {
        _column = column;
        if (column.Categories is { } categories)
        {
            foreach (var value in ((IEnumerable)categories).Cast<T>())
            {
                cancellation.Check();
                if (!CategorySet.IsMissing(value))
                {
                    Keys.Add(value);
                }
            }
        }
    }

    public List<T> Keys { get; } = [];

    public int Index(T value)
    {
        if (_column.Categories is not null)
        {
            return _column.CategoryIndex(value);
        }

        if (!_seen.TryGetValue(value, out var index))
        {
            index = Keys.Count;
            _seen.Add(value, index);
            Keys.Add(value);
        }

        return index;
    }

    /// <summary>Gives the text of each key.</summary>
    /// <param name="cancellation">Stops the work before each key, because the caller's own code can write the text.</param>
    public CategoryLabels Label(PreparationCancellation cancellation)
    {
        return new([.. Keys.Select(key =>
        {
            cancellation.Check();
            return _column.DescribeLabel(key);
        })]);
    }
}

internal sealed partial class ScalePreparation
{
    private bool _numeric;
    private ScaleKind _kind = axis?.Scale ?? ScaleKind.Linear;
    private object? _keys;
    private Func<object?, bool>? _matchesKeys;
    private CategoryLabels? _labels;
    private bool _reportedLabels;
    private PreparedColumn? _categoryKeys;

    public bool IsCategorical => _kind is ScaleKind.Category or ScaleKind.Ordinal;

    public PreparedColumn Bind<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, bool bars = false)
        where T : notnull
    {
        if (!bars && axis?.Categorical != true && !(axis is null && column.Categories is not null))
        {
            return BindContinuous(layer, column, runs);
        }

        var (indices, _) = Categorize(layer, column, runs, bars ? CategoryUse.Bars : CategoryUse.Positions);
        return new PreparedColumn<int>(name, Column.Copy(indices));
    }

    public PreparedColumn BindContinuous<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, Func<int, int?>? sourceRow = null)
        where T : notnull
    {
        Add(layer, column, runs, sourceRow);
        return new PreparedColumn<T>(name, column);
    }

    public (int[] Indices, ImmutableArray<T> Keys) Categorize<T>(
        string layer, Column<T> column, ImmutableArray<RowRun> runs, CategoryUse use)
        where T : notnull
    {
        AddName(column.Name);
        if (_numeric || axis?.Categorical == false)
        {
            ReportType(layer, typeof(T), true);
        }

        var levels = new Categories<T>(column, cancellation);
        var indices = new int[column.Values.Length];
        var seen = new HashSet<int>();
        var reportedInfinity = false;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellation.Check();
                var value = column.Values[row];
                if (Column<T>.IsInfinite(value))
                {
                    reportedInfinity = true;
                    Report(PlotDiagnosticCode.InvalidData,
                        $"Layer '{MessageText.Describe(layer)}' has an infinite value in row {row} of its {name} channel.", layer, row);
                    continue;
                }

                var index = levels.Index(value);
                if (index < 0)
                {
                    Report(PlotDiagnosticCode.InvalidData, "The value is outside the declared categories.", layer, row);
                }
                else if (use == CategoryUse.Bars && !seen.Add(index))
                {
                    Report(PlotDiagnosticCode.InvalidData, "Give one height per category.", layer, row);
                }
                else if (use == CategoryUse.Labels && !seen.Add(index))
                {
                    Report(
                        PlotDiagnosticCode.InvalidData,
                        $"Give each {(name == "x" ? "column" : "row")} of a matrix its own label. '{MessageText.Describe(column.DescribeLabel(value).Text)}' comes twice.",
                        layer, row);
                }

                indices[row] = index;
            }
        }

        cancellation.Check();
        var keys = levels.Keys.ToImmutableArray();
        // The table of counts or of cells exposes even unused levels as exact keys. Prefer a row diagnostic when one is available.
        if (use is CategoryUse.Counts or CategoryUse.Cells or CategoryUse.Labels
            && column.Categories is not null && !reportedInfinity && keys.Any(Column<T>.IsInfinite))
        {
            Report(
                PlotDiagnosticCode.InvalidData,
                $"A {(use == CategoryUse.Counts ? "count table" : "heat map")} needs finite category keys.", layer);
        }

        // A layer with no observations and no declared levels supplies no order for the other layers.
        if (keys.IsEmpty && column.Categories is null)
        {
            if (_keys is null)
            {
                _kind = ScaleKind.Category;
            }

            return (indices, keys);
        }

        var labels = levels.Label(cancellation);
        // Check every layer. When a layer declares its categories, the axis shows that layer's own labels.
        if (!_reportedLabels && !labels.AreDistinct)
        {
            _reportedLabels = true;
            Report(PlotDiagnosticCode.InvalidData, "Category labels must be distinct and nonblank.", layer);
        }

        var kind = column.Categories?.IsOrdered == true ? ScaleKind.Ordinal : ScaleKind.Category;
        if (_keys is null)
        {
            _keys = keys;
            _matchesKeys = other => other is ImmutableArray<T> levels && keys.SequenceEqual(levels);
            _kind = kind;
            _labels = labels;
            _categoryKeys = new PreparedColumn<T>(name, Column.Share(keys));
        }
        else if (_matchesKeys!(keys) && _kind == kind && _labels!.Merge(labels, cancellation) is { } merged)
        {
            _labels = merged;
        }
        else
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch, "Give layers on a shared axis the same categories in the same order.", layer);
        }

        return (indices, keys);
    }

    public void RequireNumeric(string layer, string? columnName = null)
    {
        AddName(columnName);
        _numeric = true;
        if (IsCategorical || _kind == ScaleKind.Utc)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch, "A numeric layer needs a numeric axis.", layer);
        }
    }

    /// <summary>Takes a value into the limits.</summary>
    /// <param name="value">The value.</param>
    /// <param name="fromDouble">Whether the value is a double, or was calculated from one.</param>
    /// <param name="isBaseline">Whether a mark grows from this value, so that a margin beyond it would detach the mark.</param>
    public void Include(ExactNumber value, bool fromDouble = false, bool isBaseline = false)
    {
        // For equal values, one from a double or one baseline is enough. The order of the layers then makes no difference.
        var below = _smallest is { } first ? value.CompareTo(first) : -1;
        if (below <= 0)
        {
            _smallest = value;
            _smallestFromDouble = fromDouble || (below == 0 && _smallestFromDouble);
            _smallestIsBaseline = isBaseline || (below == 0 && _smallestIsBaseline);
        }

        var above = _largest is { } last ? value.CompareTo(last) : 1;
        if (above >= 0)
        {
            _largest = value;
            _largestFromDouble = fromDouble || (above == 0 && _largestFromDouble);
            _largestIsBaseline = isBaseline || (above == 0 && _largestIsBaseline);
        }
    }
}

internal enum CategoryUse
{
    Positions,
    Bars,
    Counts,

    /// <summary>Each value names the row or column of one cell.</summary>
    Cells,

    /// <summary>Each value names a whole row or column of a matrix.</summary>
    Labels,
}
