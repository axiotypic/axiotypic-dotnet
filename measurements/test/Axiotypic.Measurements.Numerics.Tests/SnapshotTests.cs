// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Observations;

namespace Axiotypic.Measurements.Numerics.Tests;

public class SnapshotTests
{
    [Fact]
    public void CollectionInterfacesCannotChangeValidatedSnapshots()
    {
        var id = new DefinitionId("rating", 1);
        var definition = Variable.Categorical(id, MeasurementScale.Ordinal, new Category<int>("low", 1, "Low"));
        var domain = Assert.IsType<CategoryDomain<int>>(definition.Domain);
        var other = Variable.Categorical(id, MeasurementScale.Ordinal, new Category<int>("low", 2, "Low"));
        var report = DefinitionCompatibility.Compare(definition, other);
        var catalog = VariableCatalog.Create(definition);
        var batch = ObservationBatch.Create(definition,
            Observation.RecordStored(definition, new ObservationContext("a"), 1),
            Observation.Missing(definition, new ObservationContext("b"), MissingReason.Unknown));
        var dataset = ObservationDataset.Create(catalog, batch);
        var column = MeasuredColumn.Project(batch, "rating", MissingRowHandling.Omit);
        var frame = MeasuredFrame.Create(column);

        Assert.Multiple(
            () => Check(domain.Categories),
            () => Check(definition.DescribeDomain().Categories),
            () => Check(report.Differences),
            () => Check(catalog.Definitions),
            () => Check(dataset.Batches),
            () => Check(column.SourceIndices),
            () => Check(column.Exclusions),
            () => Check(frame.Columns));
    }

    private static void Check<T>(IReadOnlyList<T> view)
    {
        Assert.NotEmpty(view);
        if (view is IList<T> list)
        {
            Assert.Throws<NotSupportedException>(() => list[0] = default!);
        }

        if (view is ICollection collection)
        {
            // A read-only wrapper can still return its writable array or list here.
            object root;
            try
            {
                root = collection.SyncRoot;
            }
            catch (NotSupportedException)
            {
                return;
            }

            if (root is IList storage) Assert.Throws<NotSupportedException>(() => storage[0] = view[0]);
        }
    }
}
