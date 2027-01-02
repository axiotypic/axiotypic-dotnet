// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

/// <summary>Compiles the calls that a C# project can make to the parsing and formatting overloads.</summary>
public sealed class TextOverloadConsumerTests
{
    [Fact]
    [Trait("Tier", "Slow")]
    public void EveryCallBindsToOneOverloadWithoutWarnings()
    {
        Assert.Empty(Compile("""
            using System;
            using System.Globalization;
            using Axiotypic.Values;
            using Axiotypic.Values.Units;
            static class Consumer
            {
                static void Call(string text, char[] characters, IFormatProvider provider)
                {
                    _ = Length.Parse(text);
                    _ = Length.Parse(s: text, provider: provider);
                    _ = Length.Parse("5 mm", null);
                    _ = Length.Parse("5 mm", default);
                    _ = Length.Parse(text.AsSpan());
                    _ = Length.Parse(text.AsSpan(), provider: null);
                    _ = Length.Parse(characters);
                    _ = Length.Parse(stackalloc char[4], provider);
                    _ = Length.TryParse(null, out _);
                    _ = Length.TryParse(s: null, provider: null, result: out _);
                    _ = Length.TryParse(s: text.AsSpan(), result: out var length);
                    _ = Length.TryParse(text.AsSpan(), provider, out length);
                    _ = Mass.TryParse(null, NumberStyles.Float, null, out _);
                    _ = Mass.TryParse(text.AsSpan(), NumberStyles.Float, provider, out _);
                    _ = Volume.TryParse(null, out _);
                    _ = UnitCode.TryParse(null, out _);
                    _ = UnitCode.TryParse(null, null, out _);
                    _ = Tag.TryParse(null, out _);
                    _ = Tag.Parse(text.AsSpan());
                    _ = Code.TryParse(null, out _);
                    _ = YearDate.TryParse(null, out _);
                    _ = DateMonthOnly.TryParse(null, out _);
                    _ = AgeInMonths.TryParse(null, out _);

                    _ = length.ToString();
                    _ = length.ToString("F2");
                    _ = length.ToString(provider);
                    _ = length.ToString(CultureInfo.InvariantCulture);
                    _ = length.ToString(format: null, provider);
                    _ = length.ToString(UnitOfLength.Meter);
                    _ = length.ToString("F2", provider, UnitOfLength.Meter);
                    Span<char> destination = stackalloc char[32];
                    _ = length.TryFormat(destination, out _);
                    _ = length.TryFormat(destination: destination, charsWritten: out _, format: "F2", provider: provider);
                    _ = destination.TryWrite($"{length:F2}", out _);
                }
                static Func<string, Length> Parser() => Length.Parse;
                static Func<string, IFormatProvider?, Tag> ParserWithProvider() => Tag.Parse;
                static T Parse<T>(string text) where T : IParsable<T> => T.Parse(text, null);
                static T ParseSpan<T>(ReadOnlySpan<char> text) where T : ISpanParsable<T> => T.Parse(text, null);
                static string Format<T>(T value) where T : ISpanFormattable => value.ToString(null, null);
                static void Generic()
                {
                    _ = Parse<Length>("") == ParseSpan<Length>("") && Parse<Mass>("") == ParseSpan<Mass>("");
                    _ = Parse<Volume>("") == ParseSpan<Volume>("") && Parse<UnitCode>("") == ParseSpan<UnitCode>("");
                    _ = Format(default(Length)) + Format(default(Mass)) + Format(default(Volume)) + Format(default(UnitCode));
                }
                static int NotNull(string? text, object? other, Tag tag)
                {
                    if (Length.TryParse(text, out _)) return text.Length;
                    if (Tag.TryParse(text, null, out _)) return text.Length;
                    if (Label.TryParse(text, out _)) return text.Length;
                    if (Label.TryParseInvariant(text, out _)) return text.Length;
                    if (UnitCode.TryParse(text, out _)) return text.Length;
                    return tag.Equals(other) ? other.GetHashCode() : 0;
                }
            }
            """));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void NullnessAndReplacedNamesAreReported()
    {
        // CS8604 is a warning for a null argument, and CS1739 an error for an unknown parameter name.
        Assert.Equal([(4, "CS8604"), (5, "CS8604"), (6, "CS8602"), (7, "CS1739"), (8, "CS1739")], Compile("""
            using Axiotypic.Values.Units;
            static class Consumer
            {
                static Mass Parse(string? text) => Mass.Parse(text);
                static Volume ParseVolume(string? text) => Volume.Parse(text, null);
                static int Length(string? text) => Axiotypic.Values.Units.Length.TryParse(text, out _) ? 0 : text.Length;
                static bool Renamed(string? text) => Volume.TryParse(value: text, out _);
                static bool RenamedCode(string? text) => UnitCode.TryParse(text: text, out _);
            }
            """));
    }

    private static IEnumerable<(int Line, string Id)> Compile(string source)
    {
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Consumer",
            [CSharpSyntaxTree.ParseText(source, cancellationToken: token)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        return [.. compilation.GetDiagnostics(token)
            .Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
            .Select(static diagnostic => (diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1, diagnostic.Id))
            .Order()];
    }
}
