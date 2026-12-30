#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Measurements/Axiotypic.Measurements.csproj
#:project ../../../content/src/Axiotypic.Content/Axiotypic.Content.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Measurements;
using Axiotypic.Values.Units;

// The answers of a survey question, from the least to the most frequent.
var frequency = Variable.Categorical(
    new DefinitionId("survey.frequency", 1),
    MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));

// Practice time, stored in minutes, from 0 to 240.
var practice = Variable.Quantity(
    new DefinitionId("training.practice", 1),
    MeasurementScale.Ratio,
    KnownUnits.Minute,
    new NumericDomain<decimal>(0m, 240m));

var catalog = VariableCatalog.Create(frequency, practice);
var item = catalog.Resolve<byte>(frequency.Id);
item.Validate(10);
var choices = (CategoryDomain<byte>)item.Domain;

using var page = new ConsoleContentWriter(Console.Out);
if (choices.TryGetRank(10, out var rank))
{
    page.WriteLine($"Code 10 has rank {rank}.");
}

if (!item.TryValidate(30, out var issue))
{
    page.WriteLine($"Code 30: {issue.Code} in {issue.DefinitionId?.Key}.");
}

// Convert to the storage unit before checking the bounds.
var elapsed = new DecimalQuantity(90m, KnownUnits.Second);
var stored = UnitConverter.ConvertExact(elapsed, practice.StorageUnit!);
practice.Validate(stored.Amount);
page.WriteLine($"90 seconds are {stored.Amount} minutes.");
