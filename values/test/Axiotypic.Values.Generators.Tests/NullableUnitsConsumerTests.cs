// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

public sealed class NullableUnitsConsumerTests
{
    [Fact]
    [Trait("Tier", "Slow")]
    public void ReadingTheUnitsOfAVolumeOrAGenericQuantityNeedsAGuard()
    {
        const string Source = """
            using System;
            using Axiotypic.Values.Units;
            static class Consumer
            {
                static void Guarded(Volume volume, Volume[] volumes, IQuantity<double, UnitOfVolume> quantity)
                {
                    if (volume.Units is { } unit) _ = unit.Abbreviation;
                    foreach (var item in volumes) if (item.Units is not null) _ = item.Units.Abbreviation;
                    if (quantity.Units is { } other) _ = other.Abbreviation;
                    _ = quantity.Units?.Name;
                }
                static string Guarded<TQuantity, TUnits>(TQuantity quantity)
                    where TQuantity : IQuantity<double, TUnits>
                    where TUnits : IUnitOfMeasure<double>
                    => quantity.Units is { } unit ? unit.Abbreviation : "";
                static string AlwaysSet(Length length, Mass mass) => length.Units.Abbreviation + mass.Units.Abbreviation;
                static string Structs(IQuantity<double, StructUnit> quantity) => quantity.Units.Abbreviation;
                static void Unsafe(Volume volume, IQuantity<double, UnitOfVolume> quantity)
                {
                    _ = volume.Units.Abbreviation;
                    _ = quantity.Units.Abbreviation;
                }
                static double Unsafe(Volume volume) => volume.ConvertValueTo(volume.Units);
                static string Unsafe<TQuantity, TUnits>(TQuantity quantity)
                    where TQuantity : IQuantity<double, TUnits>
                    where TUnits : IUnitOfMeasure<double>
                    => quantity.Units.Abbreviation;
            }
            readonly record struct StructUnit(double BaseUnits, string Name, string Abbreviation) : IUnitOfMeasure<double>
            {
                public IUnitOfMeasure<double> BaseUnitOfMeasure => this;
            }
            sealed record ClassUnit(double BaseUnits, string Name, string Abbreviation) : IUnitOfMeasure<double>
            {
                public IUnitOfMeasure<double> BaseUnitOfMeasure => this;
            }
            sealed record Structured(double Amount, StructUnit Units) : IQuantity<double, StructUnit>
            {
                public string ToString(string? format, IFormatProvider? provider) => "";
                public string ToString(string? format, IFormatProvider? provider, StructUnit units) => units.Name;
            }
            sealed record AlwaysSet(double Amount, ClassUnit Units) : IQuantity<double, ClassUnit>
            {
                public string ToString(string? format, IFormatProvider? provider) => Units.Name;
                public string ToString(string? format, IFormatProvider? provider, ClassUnit units) => units.Name;
            }
            readonly record struct Generic<TUnits>(double Amount, TUnits Units) : IQuantity<double, TUnits>
                where TUnits : IUnitOfMeasure<double>
            {
                public string ToString(string? format, IFormatProvider? provider) => Units.Name;
                public string ToString(string? format, IFormatProvider? provider, TUnits units) => units.Name;
            }
            static class Comparisons
            {
                static bool IsLiter(Volume volume) => volume.Units == UnitOfVolume.Liter;
                static bool IsNotLiter(Volume volume) => UnitOfVolume.Liter != volume.Units;
                static string Guarded(Volume volume) => volume.Units != null ? volume.Units.Abbreviation : "";
                static bool AreEqual(Volume left, Volume right) => left.Units == right.Units;
            }
            """;
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Consumer",
            [CSharpSyntaxTree.ParseText(Source, cancellationToken: token)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var diagnostics = compilation.GetDiagnostics(token)
            .Where(d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
            .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line + 1, d.Id));
        Assert.Equal([(20, "CS8602"), (21, "CS8602"), (23, "CS8604"), (27, "CS8602")], diagnostics);
    }
}
