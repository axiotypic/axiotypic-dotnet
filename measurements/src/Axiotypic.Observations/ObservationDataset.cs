// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>A portable catalog and ordered batches that refer to its exact definitions.</summary>
public sealed class ObservationDataset
{
    internal ObservationDataset(VariableCatalog catalog, IObservationBatch[] batches)
    {
        Catalog = catalog;
        Batches = ImmutableCollectionsMarshal.AsImmutableArray(batches);
    }

    /// <summary>The catalog, including any definitions with no recorded rows.</summary>
    public VariableCatalog Catalog { get; }

    /// <summary>The ordered batches. Match each entry against ObservationBatch of the required type.</summary>
    public IReadOnlyList<IObservationBatch> Batches { get; }

    /// <summary>Validates portable definitions and snapshots the supplied batches without merging or reordering them.</summary>
    /// <exception cref="ArgumentException">A batch is null, is not a supported <see cref="ObservationBatch{T}"/>,
    /// or does not match a catalog definition.</exception>
    /// <exception cref="NotSupportedException">A catalog domain or stored type has no portable codec.</exception>
    /// <exception cref="System.Text.Json.JsonException">A catalog text field contains an unpaired surrogate.</exception>
    /// <remarks>
    /// The dataset copies the array and retains the catalog and batch references. It exports the catalog's display
    /// metadata. <see cref="ObservationJson.WriteDataset"/> checks the observation contexts before writing.
    /// </remarks>
    public static ObservationDataset Create(VariableCatalog catalog, params IObservationBatch[] batches)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(batches);
        CatalogJson.CheckPortable(catalog);
        var snapshot = (IObservationBatch[])batches.Clone();
        var copies = new DefinitionCopies();
        for (int i = 0; i < snapshot.Length; i++)
        {
            var batch = snapshot[i];
            if (batch is null || !ObservationJson.IsPortableBatch(batch) ||
                !catalog.TryGetDefinition(batch.Definition.Id, out var definition) ||
                (copies.NeedsComparison(definition, batch.Definition) &&
                    !DefinitionCompatibility.Compare(definition, batch.Definition).HasSameRepresentation))
            {
                throw new ArgumentException(FormattableString.Invariant($"Invalid or unresolved batch at index {i}."), nameof(batches));
            }
        }

        return new ObservationDataset(catalog, snapshot);
    }
}
