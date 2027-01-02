// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Values.Units;

var frequency = Variable.Categorical(new DefinitionId("frequency", 1), MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));
var ratings = MeasuredColumn.Bind<byte>(frequency, [40, 70], "frequency");
if (!ratings.CategoryCounts().SequenceEqual([1, 0, 1]) || ratings.Series.CategoryMedian() != 40)
{
    throw new InvalidOperationException("Category counts or ordinal order changed.");
}

var color = Variable.Categorical(new DefinitionId("color", 1), MeasurementScale.Nominal,
    new Category<string>("red", "R", "Red"), new Category<string>("blue", "B", "Blue"));
var colors = MeasuredColumn.Bind<string>(color, ["B", "B"], "color");
if (!colors.Series.IsCategorical || colors.Series.IsOrdinal || !colors.CategoryCounts().SequenceEqual([0, 2]))
{
    throw new InvalidOperationException("Nominal categories gained an order or lost an unused level.");
}

var duration = Variable.Quantity(new DefinitionId("duration", 1), MeasurementScale.Ratio,
    KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
decimal[] values = [0m, 0m, 1.234567890123456789m];
bool[] present = [true, false, true];
var dense = MeasuredColumn.Project(duration, values, present, "elapsed", MissingRowHandling.Omit);
var masked = MeasuredColumn.Project(duration, values, present, "elapsed", MissingRowHandling.Preserve);
var frame = MeasuredFrame.Create(masked);
if (dense.Precision != ProjectionPrecision.Exact || dense.SourceDefinition.StorageUnit != KnownUnits.Minute ||
    !dense.SourceIndices.SequenceEqual([0, 2]) || dense.Values[0] != 0m || dense.Values[1] != values[2] ||
    masked.Present is null || !masked.Present[0] || masked.Present[1] || frame.Data.Count != 2 ||
    !ReferenceEquals(frame.Data[1], masked.Present))
{
    throw new InvalidOperationException("Decimal precision, source positions or the presence mask changed.");
}
