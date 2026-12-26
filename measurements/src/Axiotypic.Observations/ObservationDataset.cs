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
    /// <exception cref="ArgumentException">A batch is null or does not match a definition in the catalog.</exception>
    /// <exception cref="NotSupportedException">A domain or stored type has no portable codec.</exception>
    /// <exception cref="System.Text.Json.JsonException">A catalog text field contains an unpaired surrogate.</exception>
    /// <remarks><see cref="ObservationJson.WriteDataset"/> checks the observation contexts before writing.</remarks>
    public static ObservationDataset Create(VariableCatalog catalog, params IObservationBatch[] batches)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(batches);
        CatalogJson.CheckPortable(catalog);
        var snapshot = (IObservationBatch[])batches.Clone();
        HashSet<IVariableDefinition>? compared = null;
        for (int i = 0; i < snapshot.Length; i++)
        {
            var batch = snapshot[i];
            if (batch is null || !ObservationJson.IsPortableBatch(batch) ||
                !catalog.TryGetDefinition(batch.Definition.Id, out var definition) ||
                !Matches(definition, batch.Definition))
            {
                throw new ArgumentException(FormattableString.Invariant($"Invalid or unresolved batch at index {i}."), nameof(batches));
            }
        }

        return new ObservationDataset(catalog, snapshot);

        bool Matches(IVariableDefinition registered, IVariableDefinition candidate)
        {
            if (ReferenceEquals(registered, candidate)) return true;

            // Each ID resolves to one catalog entry. Compare a separate copy of its codebook only once.
            compared ??= new HashSet<IVariableDefinition>(ReferenceEqualityComparer.Instance);
            return !compared.Add(candidate) || DefinitionCompatibility.Compare(registered, candidate).HasSameRepresentation;
        }
    }
}
