// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    /// <summary>The complete rows of each category, in source order, and what is needed to read them.</summary>
    /// <param name="Groups">The rows at each category position. An unused declared category has none.</param>
    /// <param name="Keys">The key of each category position.</param>
    /// <param name="Reader">Reads the observations.</param>
    /// <param name="Omitted">The rows without a category or a value.</param>
    private sealed record Samples<TKey, T>(
        ImmutableArray<ImmutableArray<int>> Groups, ImmutableArray<TKey> Keys, NumberReader<T> Reader, ImmutableArray<int> Omitted)
        where TKey : notnull
        where T : notnull;

    /// <summary>Splits numeric observations by category and puts both on the axes. Returns null after a fault.</summary>
    /// <remarks>The messages call the layer by the last argument, such as "box plot".</remarks>
    private Samples<TKey, T>? GroupSamples<TKey, T>(
        Layer layer, Column<TKey> categories, Column<T> values, MissingObservationHandling missing, string mark)
        where TKey : notnull
        where T : notnull
    {
        var before = faults.Count;
        var omitted = ImmutableArray.CreateBuilder<int>();
        var reader = NumberReader.Find<T>();
        var valid = FindRuns(values.Values.Length, Complete);
        var (indices, keys) = _x.Categorize(layer.Key!, categories, valid, CategoryUse.Positions);
        if (reader is null)
        {
            faults.Add(new(PlotDiagnosticCode.AxisTypeMismatch, $"A {mark} needs numeric observations.", key, layer.Key, "y"));
        }
        else
        {
            // Include outliers in the limits, and check all observations against any nonlinear scale.
            _y.Add(layer.Key!, values, valid);
        }

        if (reader is null || faults.Count != before)
        {
            return null;
        }

        var groups = Groups(keys.Length);
        foreach (var run in valid)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellation.Check();
                groups[indices[row]].Add(row);
            }
        }

        return new(Drain(groups), keys, reader, omitted.DrainToImmutable());

        bool Complete(int row)
        {
            var hasCategory = categories.IsValid(row);
            var hasValue = values.IsValid(row);
            if (hasCategory && hasValue)
            {
                return true;
            }

            if (missing == MissingObservationHandling.Reject)
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData, $"A {mark} needs a category and a value or explicit omission.",
                    key, layer.Key, hasCategory ? "y" : "x", row));
            }

            // Omission of a missing input cannot hide an infinity in the other column.
            if ((hasValue && reader?.IsFinite(values.Values[row]) == false)
                || (hasCategory && Column<TKey>.IsInfinite(categories.Values[row])))
            {
                faults.Add(new(PlotDiagnosticCode.InvalidData, $"A {mark} needs finite inputs.",
                    key, layer.Key, hasCategory ? "x" : "y", row));
            }

            omitted.Add(row);
            return false;
        }
    }

    /// <summary>Sorts the rows of a sample by value, in the original numeric type.</summary>
    private int[] SortRows<T>(ImmutableArray<int> rows, ImmutableArray<T> values)
    {
        var order = rows.ToArray();
        var check = cancellation;
        PreparationCancellation.Sort(order, (a, b) =>
        {
            check.Check();
            return Comparer<T>.Default.Compare(values[a], values[b]);
        });
        return order;
    }

    /// <summary>Gets a quartile of a sample from its sorted rows.</summary>
    /// <remarks>
    /// QuantileMethod.Linear at k/4 has zero-based rank (n - 1) * k/4. Stats.Quantiles returns floating-point results. Keep the
    /// interpolation exact here because a rounded fence could change which rows are outliers.
    /// </remarks>
    private static ExactNumber Quartile<T>(int[] order, int k, ImmutableArray<T> values, NumberReader<T> reader)
        where T : notnull
    {
        var rank = (order.Length - 1L) * k;
        var index = (int)(rank / 4);
        var remainder = rank % 4;
        var a = At(index);
        return remainder == 0 ? a : a + ((At(index + 1) - a) * ExactNumber.FromInteger(remainder) / ExactNumber.FromInteger(4));

        ExactNumber At(int position) => reader.ToExact(values[order[position]]);
    }
}
