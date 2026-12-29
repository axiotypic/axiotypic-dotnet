// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>An immutable sequence of observations with one compatible representation.</summary>
/// <remarks>The batch retains the observation references. Keep any stored reference values immutable.</remarks>
public sealed class ObservationBatch<T> : IReadOnlyList<Observation<T>>, IObservationBatch, IMeasuredValues<T>
    where T : notnull
{
    private readonly List<Observation<T>> items;

    private ObservationBatch(VariableDefinition<T> definition, List<Observation<T>> decoded)
    {
        Definition = definition;
        items = decoded;
    }

    // The JSON reader transfers ownership of a list it validated against this exact definition.
    internal static ObservationBatch<T> FromDecodedRows(VariableDefinition<T> definition, List<Observation<T>> rows) =>
        new(definition, rows);

    internal ObservationBatch(VariableDefinition<T> definition, IEnumerable<Observation<T>> rows)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rows);
        Definition = definition;
        // Reserve space only for materialized rows. A lazy sequence can report a huge count and fail on its first row.
        items = new List<Observation<T>>(rows switch
        {
            Observation<T>[] array => array.Length,
            List<Observation<T>> list => list.Count,
            ObservationBatch<T> batch => batch.Count,
            _ => 0,
        });
        var copies = new DefinitionCopies();
        var iterator = rows.GetEnumerator();
        bool complete = false;
        try
        {
            while (iterator.MoveNext()) Add(iterator.Current);
            complete = true;
        }
        finally
        {
            try
            {
                iterator.Dispose();
            }
#pragma warning disable CA1031 // A caller's enumerator can throw any exception from Dispose.
            catch when (!complete)
#pragma warning restore CA1031
            {
                // Keep the original enumeration or validation error, including the failing row index.
            }
        }

        void Add(Observation<T> row)
        {
            if (row is null)
            {
                throw new ObservationBatchException(items.Count, "A row is null.");
            }

            if (copies.NeedsComparison(definition, row.Definition))
            {
                if (row.Definition.Id != definition.Id)
                {
                    throw new ObservationBatchException(items.Count, "The definition key or revision differs.");
                }

                var report = DefinitionCompatibility.Compare(definition, row.Definition);
                if (!report.HasSameRepresentation)
                {
                    throw new ObservationBatchException(items.Count, "The definition representation differs.", report);
                }
            }

            items.Add(row);
        }
    }

    /// <summary>The batch definition, retained even when the batch is empty.</summary>
    public VariableDefinition<T> Definition { get; }

    IVariableDefinition IObservationBatch.Definition => Definition;

    /// <summary>The number of rows, including missing responses.</summary>
    public int Count => items.Count;

    /// <summary>The observation at the specified zero-based position.</summary>
    public Observation<T> this[int index] => items[index];

    bool IMeasuredValues<T>.TryGetValue(int index, [MaybeNullWhen(false)] out T value) =>
        items[index].TryGetValue(out value);

    /// <summary>Lists the observations in order.</summary>
    public List<Observation<T>>.Enumerator GetEnumerator() => items.GetEnumerator();

    IEnumerator<Observation<T>> IEnumerable<Observation<T>>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
