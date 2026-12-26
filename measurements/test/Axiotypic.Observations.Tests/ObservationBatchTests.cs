// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;
using Axiotypic.Values.Units;

namespace Axiotypic.Observations.Tests;

public class ObservationBatchTests
{
    private static readonly DefinitionId Id = new("survey.frequency", 1);
    private static readonly ObservationContext Context = new("case-8", targetKey: "item-2", procedureKey: "survey-v1");
    private static readonly Category<byte> Never = new("never", 40, "Never");
    private static readonly Category<byte> Often = new("often", 10, "Often");
    private static readonly VariableDefinition<byte> Item = Variable.Categorical(Id, MeasurementScale.Ordinal, Never, Often);

    [Fact]
    public void EmptySingletonAndRepeatedRowsRetainTheirDeclarationAndIdentity()
    {
        var empty = ObservationBatch.Create(Item);
        Assert.Empty(empty);
        Assert.Same(Item, empty.Definition);
        var first = Observation.RecordStored(Item, Context, (byte)40);
        var repeated = Observation.RecordStored(Item, Context, (byte)40);
        Assert.Same(first, Assert.Single(ObservationBatch.Create(Item, first)));
        Observation<byte>[] source = [first, repeated, first];
        var batch = ObservationBatch.Create(Item, source);
        source[0] = repeated;
        Assert.Equal(3, batch.Count);
        Assert.Same(first, batch[0]);
        Assert.Same(repeated, batch[1]);
        Assert.Same(first, batch[2]);
        Assert.Equal(new[] { first, repeated, first }, batch);
    }

    [Fact]
    public void AnInvalidFirstRowFailsBeforeReservingSpaceForALazySequence()
    {
        var reversed = Variable.Categorical(Id, MeasurementScale.Ordinal, Often, Never);
        var row = Observation.Missing(reversed, Context, MissingReason.Unknown);
        var rows = Enumerable.Repeat(row, int.MaxValue);
        var error = Assert.Throws<ObservationBatchException>(() => ObservationBatch.Create(Item, rows));
        Assert.Equal(0, error.Index);
    }

    [Fact]
    public void AnEnumerableIsReadOnceAndStopsAtTheFirstIncompatibleMissingRow()
    {
        int visits = 0;
        var reversed = Variable.Categorical(Id, MeasurementScale.Ordinal, Often, Never);
        IEnumerable<Observation<byte>> Rows()
        {
            visits++;
            yield return Observation.RecordStored(Item, Context, (byte)10);
            yield return Observation.Missing(Item, Context, MissingReason.Declined);
            yield return Observation.Missing(reversed, Context, MissingReason.Unknown);
            throw new InvalidOperationException("Read past the first conflict.");
        }

        var failure = Assert.Throws<ObservationBatchException>(() => ObservationBatch.Create(Item, Rows()));
        Assert.Equal(1, visits);
        Assert.Equal(2, failure.Index);
        Assert.Contains(failure.Report!.Differences, d => d.Path == "domain.categories[0].key");
    }

    [Fact]
    public void EquivalentTranslationsAreAcceptedButOtherRevisionsAndNullsAreRejected()
    {
        var translated = Variable.Categorical(Id, MeasurementScale.Ordinal,
            new Category<byte>("never", 40, "Jamais"), new Category<byte>("often", 10, "Souvent"));
        var other = Variable.Categorical(new DefinitionId(Id.Key, 2), MeasurementScale.Ordinal, Never, Often);
        var row = Observation.RecordStored(translated, Context, (byte)40);
        var batch = ObservationBatch.Create(Item, row, row);
        Assert.All(batch, item => Assert.Same(row, item));
        var reversed = Variable.Categorical(Id, MeasurementScale.Ordinal, Often, Never);
        var incompatible = Observation.Missing(reversed, Context, MissingReason.Unknown);
        Assert.Equal(2, Assert.Throws<ObservationBatchException>(() =>
            ObservationBatch.Create(Item, row, row, incompatible)).Index);
        var conflict = Observation.Missing(other, Context, MissingReason.NotApplicable);
        Assert.Equal(1, Assert.Throws<ObservationBatchException>(() => ObservationBatch.Create(Item, row, conflict)).Index);
        Assert.Equal(1, Assert.Throws<ObservationBatchException>(() => ObservationBatch.Create(Item, row, null!)).Index);
    }

    [Fact]
    public void AlternatingEquivalentDefinitionsAreAcceptedAndALaterConflictIsRejected()
    {
        var rows = Enumerable.Range(0, 3).Select(copy => Observation.RecordStored(
            Variable.Categorical(Id, MeasurementScale.Ordinal, new Category<byte>("never", 40, "Never " + copy),
                new Category<byte>("often", 10, "Often " + copy)), Context, (byte)40)).ToArray();
        Observation<byte>[] alternating = [rows[0], rows[1], rows[2], rows[0], rows[1], rows[2], rows[1]];
        Assert.Equal(alternating, ObservationBatch.Create(Item, alternating));
        var reversed = Variable.Categorical(Id, MeasurementScale.Ordinal, Often, Never);
        var conflict = Observation.RecordStored(reversed, Context, (byte)40);
        var failure = Assert.Throws<ObservationBatchException>(() =>
            ObservationBatch.Create(Item, [.. alternating, conflict, rows[0]]));
        Assert.Equal(alternating.Length, failure.Index);
        Assert.False(failure.Report!.HasSameRepresentation);
    }

    [Fact]
    public void AConflictingStorageUnitOnTheFinalRowRejectsTheBatch()
    {
        var bounds = new NumericDomain<decimal>(0, 240);
        var minutes = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, bounds);
        var seconds = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Second, bounds);
        var failure = Assert.Throws<ObservationBatchException>(() => ObservationBatch.Create(minutes,
            Observation.RecordStored(minutes, Context, 1m), Observation.RecordStored(seconds, Context, 1m)));
        Assert.Equal(1, failure.Index);
        Assert.Equal("unit", Assert.Single(failure.Report!.Differences).Path);
    }
}
