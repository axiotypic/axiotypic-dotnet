// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Measurements.FSharp.Tests.MeasurementsTests

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units
open Xunit

[<Fact>]
let ``a survey author passes an array and resolves byte codes by revision`` () =
    let choices =
        [|
            Category<byte>("never", 40uy, "Never")
            Category<byte>("sometimes", 10uy, "Sometimes")
            Category<byte>("often", 70uy, "Often")
        |]
    let id = DefinitionId("survey.frequency", 1)
    let frequency = Variable.Categorical(id, MeasurementScale.Ordinal, choices)
    let catalogue = VariableCatalogue.Create(frequency)
    let stored = catalogue.Resolve<byte>(id)
    let domain = stored.Domain :?> CategoryDomain<byte>
    Assert.Equal((true, 1), domain.TryGetRank 10uy)
    let valid, issue = stored.TryValidate 30uy
    Assert.False(valid)
    Assert.Equal("OutOfDomain", (nonNull issue).Code)
    let found, _, failure = catalogue.TryResolve<int>(id)
    Assert.False(found)
    Assert.Equal("ValueTypeMismatch", (nonNull failure).Code)

[<Fact>]
let ``measured seconds convert before validating a decimal column`` () =
    let practice =
        Variable.Quantity(
            DefinitionId("training.practice", 1),
            MeasurementScale.Ratio,
            KnownUnits.Minute,
            NumericDomain<decimal>(0M, 240M)
        )
    let input = UnitBindings.ofDecimal UnitBindings.seconds 90M<s>
    let stored = UnitConverter.ConvertExact(input, nonNull practice.StorageUnit)
    practice.Validate stored.Amount
    Assert.Equal(1.5M, stored.Amount)
    let minutes: decimal<minute> = UnitBindings.inExact UnitBindings.minutes input
    Assert.Equal(decimal minutes, stored.Amount)

[<Fact>]
let ``an application domain needs only a membership test`` () =
    let domain =
        { new IValueDomain<string> with
            member _.Kind = DomainKind.Custom
            member _.Contains text = text.StartsWith("Q", System.StringComparison.Ordinal)
        }
    let definition = Variable.Custom(DefinitionId("question", 1), MeasurementScale.Nominal, domain)
    definition.Validate "Q1"
    Assert.False(definition.Domain.Contains "1")

[<Fact>]
let ``the shared version one fixture round trips with an F# authored definition`` () =
    let limits = CatalogueJsonLimits(16384, 12, 10, 20)
    let path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "catalogue-v1.json")
    use file = System.IO.File.OpenRead path
    let original = CatalogueJson.Read(file, limits)
    let id = DefinitionId("survey.frequency", 1)
    let item = original.Resolve<byte> id
    let metadata = VariableMetadata(PropertyKey = "frequency", Label = "Often?")
    let revised =
        Variable.Categorical(
            DefinitionId(id.Key, 2),
            MeasurementScale.Nominal,
            [| Category<bool>("yes", true, "Yes"); Category<bool>("no", false, "No") |],
            metadata
        )
    use stream = new System.IO.MemoryStream()
    CatalogueJson.Write(stream, original.WithDefinitions revised)
    stream.Position <- 0L
    let restored = CatalogueJson.Read(stream, limits)
    Assert.True(DefinitionCompatibility.Compare(item, restored.Resolve<byte> id).HasSameRepresentation)
    Assert.Equal(metadata, restored.Resolve<bool>(revised.Id).Metadata)
    let practice = restored.Resolve<decimal>(DefinitionId("training.practice", 1))
    Assert.Same(KnownUnits.Minute, practice.StorageUnit)

[<Fact>]
let ``JSON decimal precision failures identify the bound`` () =
    let text =
        """{"format":1,"definitions":[{"key":"x","revision":1,"scale":"ratio","valueType":"decimal","domain":{"kind":"numeric","minimum":0,"maximum":1e-29}}]}"""
    use stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes text)
    let error =
        Assert.Throws<System.Text.Json.JsonException>(fun () ->
            CatalogueJson.Read(stream, CatalogueJsonLimits(1024, 8, 1, 0)) |> ignore)
    Assert.Equal("$.definitions[0].domain.maximum", error.Path)
