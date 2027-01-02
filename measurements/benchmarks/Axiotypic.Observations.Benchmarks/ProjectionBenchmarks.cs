// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Values.Units;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Observations.Benchmarks;

/// <summary>Measures projection and complete-case selection with one missing result in sixteen.</summary>
[MemoryDiagnoser]
public class ProjectionBenchmarks
{
    private readonly VariableDefinition<decimal> duration = Variable.Quantity(new DefinitionId("practice", 1),
        MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 240));
    private readonly decimal[] values = new decimal[1024];
    private ObservationBatch<decimal> batch = null!;
    private ColumnProjection[] columns = null!;

    [GlobalSetup]
    public void Setup()
    {
        var context = new ObservationContext("case");
        var rows = new Observation<decimal>[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = i % 240;
            rows[i] = i % 16 == 0
                ? Observation.Missing(duration, context, MissingReason.NotCollected)
                : Observation.RecordStored(duration, context, values[i]);
        }

        batch = ObservationBatch.Create(duration, rows);
        columns = [Omit(), Approximate()];
    }

    [Benchmark]
    public MeasuredColumn<decimal> Bind() => MeasuredColumn.Bind(duration, values, "time");

    [Benchmark]
    public ColumnProjection<decimal> Omit() => MeasuredColumn.Project(batch, "time", MissingRowHandling.Omit);

    [Benchmark]
    public ColumnProjection<decimal> Preserve() => MeasuredColumn.Project(batch, "time", MissingRowHandling.Preserve);

    [Benchmark]
    public ColumnProjection<double> Approximate() => MeasuredColumn.ProjectDouble(batch, "estimate", MissingRowHandling.Omit);

    [Benchmark]
    public MeasuredFrame CompleteCases() => MeasuredFrame.CreateCompleteCases(columns);
}
