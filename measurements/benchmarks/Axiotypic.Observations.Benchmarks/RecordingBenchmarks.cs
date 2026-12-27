// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;
using Axiotypic.Values.Units;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Observations.Benchmarks;

/// <summary>Measures recording and iteration costs with a shared immutable definition and context.</summary>
[MemoryDiagnoser]
public class RecordingBenchmarks
{
    private const int Size = 1024;
    private readonly ObservationContext context = new("sample");
    private readonly VariableDefinition<decimal> duration = Variable.Quantity(new DefinitionId("practice", 1),
        MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 240));
    private readonly VariableDefinition<byte> rating = Variable.Categorical(new DefinitionId("rating", 1),
        MeasurementScale.Ordinal, new Category<byte>("low", 40, "Low"), new Category<byte>("high", 10, "High"));
    private readonly DecimalQuantity elapsed = new(90m, KnownUnits.Second);
    private readonly DecimalQuantity minutes = new(1.5m, KnownUnits.Minute);
    private readonly decimal?[] values = new decimal?[Size];
    private Observation<decimal>[] records = null!;
    private ObservationBatch<decimal> batch = null!;

    private readonly VariableDefinition<decimal> equivalent = Variable.Quantity(new DefinitionId("practice", 1),
        MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 240));
    private readonly ObservationJsonLimits limits = new(131072, 12, Size);
    private VariableCatalog catalog = null!;
    private byte[] json = null!;

    [GlobalSetup]
    public void Setup()
    {
        records = new Observation<decimal>[Size];
        for (int i = 0; i < Size; i++)
        {
            values[i] = i % 32 == 0 ? null : (i % 240);
            records[i] = values[i] is { } value
                ? Observation.RecordStored(duration, context, value)
                : Observation.Missing(duration, context, MissingReason.NotCollected);
        }

        batch = ObservationBatch.Create(duration, records);
        catalog = VariableCatalog.Create(duration);
        using var output = new MemoryStream();
        ObservationJson.WriteBatch(output, batch);
        json = output.ToArray();
        if (ReadBatch().Count != Size || SumValues() != SumRecords() || SumValues() != SumBatch() ||
            Stored().Value != SameUnit().Value || Stored().Value != Converted().Value)
        {
            throw new InvalidOperationException("Benchmark inputs disagree.");
        }
    }

    [Benchmark]
    public Observation<decimal> Stored() => Observation.RecordStored(duration, context, 1.5m);

    [Benchmark]
    public Observation<byte> Category() => Observation.RecordStored(rating, context, (byte)40);

    [Benchmark]
    public Observation<decimal> SameUnit() => Observation.RecordQuantity(duration, context, minutes);

    [Benchmark]
    public Observation<decimal> Converted() => Observation.RecordQuantity(duration, context, elapsed);

    [Benchmark]
    public Observation<decimal> Missing() => Observation.Missing(duration, context, MissingReason.NotCollected);

    [Benchmark]
    public ObservationBatch<decimal> Snapshot() => ObservationBatch.Create(duration, records);

    [Benchmark]
    public ObservationBatch<decimal> EquivalentSnapshot() => ObservationBatch.Create(equivalent, records);

    [Benchmark]
    public ObservationBatch<decimal> ReadBatch()
    {
        using var input = new MemoryStream(json);
        return ObservationJson.ReadBatch<decimal>(input, catalog, limits);
    }

    [Benchmark]
    public void WriteBatch() => ObservationJson.WriteBatch(Stream.Null, batch);

    [Benchmark]
    public decimal SumValues()
    {
        decimal sum = 0;
        foreach (var value in values)
        {
            if (value.HasValue) sum += value.Value;
        }

        return sum;
    }

    [Benchmark]
    public decimal SumRecords()
    {
        decimal sum = 0;
        foreach (var record in records)
        {
            if (record.TryGetValue(out var value)) sum += value;
        }

        return sum;
    }

    [Benchmark]
    public decimal SumBatch()
    {
        decimal sum = 0;
        foreach (var record in batch)
        {
            if (record.TryGetValue(out var value)) sum += value;
        }

        return sum;
    }
}
