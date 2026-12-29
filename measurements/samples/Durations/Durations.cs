#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Measurements.Numerics/Axiotypic.Measurements.Numerics.csproj
#:project ../../src/Axiotypic.Observations/Axiotypic.Observations.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Observations;
using Axiotypic.Statistics;
using Axiotypic.Values.Units;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var duration = Variable.Quantity(
    new DefinitionId("practice", 1),
    MeasurementScale.Ratio,
    KnownUnits.Minute,
    new NumericDomain<decimal>(0m, 240m));
var batch = ObservationBatch.Create(
    duration,
    Observation.Missing(duration, new ObservationContext("case-1"), MissingReason.Declined),
    Observation.RecordQuantity(duration, new ObservationContext("case-2"), new DecimalQuantity(90m, KnownUnits.Second)));

// Leave out the missing row. The indices still lead back to the batch.
var result = MeasuredColumn.Project(batch, "duration", MissingPolicy.Omit);
decimal minutes = result.Values.Mean();
var context = batch[result.SourceIndices[0]].Context;
var reason = batch[result.Exclusions[0].SourceIndex].Reason;
Console.WriteLine($"Mean: {minutes} minutes, from {context.CaseKey}");
Console.WriteLine($"Left out: row {result.Exclusions[0].SourceIndex} ({reason})");

// Convert each stored amount from the unit in the definition before computing a mean in seconds.
var unit = result.SourceDefinition.StorageUnit!;
decimal seconds = result.Values
    .Average(amount => UnitConverter.ConvertExact(new DecimalQuantity(amount, unit), KnownUnits.Second).Amount);
Console.WriteLine($"Mean: {seconds:0.##} seconds");
