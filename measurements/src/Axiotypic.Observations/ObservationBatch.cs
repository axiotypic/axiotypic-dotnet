// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>Creates ordered snapshots of observations for one variable and revision.</summary>
public static class ObservationBatch
{
    /// <summary>Snapshots an array of observations in order, retaining repeated attempts.</summary>
    /// <exception cref="ObservationBatchException">A row is null or does not match the definition.</exception>
    public static ObservationBatch<T> Create<T>(VariableDefinition<T> definition,
        params Observation<T>[] rows) where T : notnull => new(definition, rows);

    /// <summary>Consumes the source once, stopping at the first incompatible row.</summary>
    /// <remarks>If reading a row and disposing the enumerator both fail, the first exception reaches the caller.</remarks>
    /// <exception cref="ObservationBatchException">A row is null or does not match the definition.</exception>
    public static ObservationBatch<T> Create<T>(VariableDefinition<T> definition,
        IEnumerable<Observation<T>> rows) where T : notnull => new(definition, rows);
}

/// <summary>A batch that can be inspected before selecting its typed representation.</summary>
public interface IObservationBatch
{
    /// <summary>The exact variable represented by this batch.</summary>
    IVariableDefinition Definition { get; }

    /// <summary>The number of observations, including missing results.</summary>
    int Count { get; }
}

/// <summary>An immutable sequence of observations with one compatible representation.</summary>
public sealed class ObservationBatch<T> : IReadOnlyList<Observation<T>>, IObservationBatch, IMeasuredValues<T>
    where T : notnull
{
    private readonly List<Observation<T>> items;

    internal ObservationBatch(VariableDefinition<T> definition, IEnumerable<Observation<T>> rows, int? capacity = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rows);
        Definition = definition;
        // An iterator can report a huge count even when its first row is invalid. Reserve space only for
        // materialized rows or the count checked by the JSON reader.
        items = new List<Observation<T>>(capacity ?? rows switch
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
