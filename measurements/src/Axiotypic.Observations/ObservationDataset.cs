// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>A portable catalog and ordered batches that refer to its exact definitions.</summary>
public sealed class ObservationDataset
{
    internal ObservationDataset(VariableCatalogue catalogue, IObservationBatch[] batches)
    {
        Catalogue = catalogue;
        Batches = Array.AsReadOnly(batches);
    }

    /// <summary>The catalog, including any definitions with no recorded rows.</summary>
    public VariableCatalogue Catalogue { get; }

    /// <summary>The ordered batches. Match each entry against ObservationBatch of the required type.</summary>
    public IReadOnlyList<IObservationBatch> Batches { get; }

    /// <summary>Validates portable definitions and snapshots the supplied batches without merging or reordering them.</summary>
    /// <exception cref="ArgumentException">A batch is null or does not match a definition in the catalog.</exception>
    /// <exception cref="NotSupportedException">A domain or stored type has no portable codec.</exception>
    /// <exception cref="System.Text.Json.JsonException">A text field contains an unpaired surrogate.</exception>
    public static ObservationDataset Create(VariableCatalogue catalogue, params IObservationBatch[] batches)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(batches);
        CatalogueJson.CheckPortable(catalogue);
        var snapshot = (IObservationBatch[])batches.Clone();
        for (int i = 0; i < snapshot.Length; i++)
        {
            var batch = snapshot[i];
            if (batch is null || !ObservationJson.IsPortableBatch(batch) ||
                !catalogue.TryGetDefinition(batch.Definition.Id, out var definition) ||
                !DefinitionCompatibility.Compare(definition, batch.Definition).HasSameRepresentation)
            {
                throw new ArgumentException(FormattableString.Invariant($"Invalid or unresolved batch at index {i}."), nameof(batches));
            }
        }

        return new ObservationDataset(catalogue, snapshot);
    }
}
