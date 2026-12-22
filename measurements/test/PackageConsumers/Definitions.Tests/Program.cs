// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using Axiotypic.Measurements;
using Axiotypic.Values.Units;

var limits = new CatalogueJsonLimits(16384, 12, 2, 3);
using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "catalogue-v1.json"));
var catalogue = CatalogueJson.Read(source, limits);
using var output = new MemoryStream();
CatalogueJson.Write(output, catalogue);
output.Position = 0;
var copy = CatalogueJson.Read(output, limits);

var practice = Variable.Quantity(new DefinitionId("training.practice", 1), MeasurementScale.Ratio,
    KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
var duration = copy.Resolve<decimal>(practice.Id);
if (!DefinitionCompatibility.Compare(practice, duration).HasSameRepresentation ||
    !duration.TryValidate(240m, out _) || duration.TryValidate(241m, out _))
{
    throw new InvalidOperationException("The duration unit, scale or inclusive bounds changed.");
}

var frequency = Variable.Categorical<byte>(new DefinitionId("survey.frequency", 1), MeasurementScale.Ordinal,
    [new("never", 40, "Never"), new("sometimes", 10, "Sometimes"), new("often", 70, "Often")],
    new VariableMetadata("frequency", "survey"));
var restored = copy.Resolve<byte>(frequency.Id);
if (copy.Definitions[0].Id != practice.Id ||
    !DefinitionCompatibility.Compare(frequency, restored).HasSameRepresentation ||
    restored.Metadata.Label != "How often?" || restored.Domain is not CategoryDomain<byte> domain ||
    domain.Categories[1].Label != "Sometimes" || !domain.TryGetRank(10, out var rank) || rank != 1 ||
    restored.TryValidate(1, out _))
{
    throw new InvalidOperationException("The survey codebook, ordinal ranks or label changed.");
}
