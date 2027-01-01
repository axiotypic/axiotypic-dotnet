// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Collections.Analyzers;
using Axiotypic.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Collections.Tests;

public class HiddenJsonTypeAnalyzerTests
{
    private const string Types = """
        using System.Collections.Generic;
        using System.Text.Json.Serialization;
        using Axiotypic.Collections.Generic;

        namespace Example;

        public sealed record Line(int Id);
        public enum Color { Red, Green }
        public readonly record struct Code(string Text);
        public sealed record Page(ReadOnlyValueCollection<Line> Lines);

        [JsonConverter(typeof(JsonKeyedValueCollectionConverter<Lines, Code, Line>))]
        public sealed class Lines : ReadOnlyKeyedValueCollection<Code, Line>
        {
            protected override Code GetKeyForItem(Line item) => new(item.Id.ToString());
        }

        [JsonConverter(typeof(JsonKeyedValueCollectionConverter<Spans, int, (int Start, int End)>))]
        public sealed class Spans : ReadOnlyKeyedValueCollection<int, (int Start, int End)>
        {
            protected override int GetKeyForItem((int Start, int End) item) => item.Start;
        }

        [JsonConverter(typeof(JsonKeyedValueCollectionConverter<SpanLists, int, List<(int Start, int End)>>))]
        public sealed class SpanLists : ReadOnlyKeyedValueCollection<int, List<(int Start, int End)>>
        {
            protected override int GetKeyForItem(List<(int Start, int End)> item) => item.Count;
        }

        [JsonConverter(typeof(JsonKeyedValueCollectionConverter<OptionalLines, int, Line?>))]
        public sealed class OptionalLines : ReadOnlyKeyedValueCollection<int, Line?>
        {
            protected override int GetKeyForItem(Line? item) => item?.Id ?? 0;
        }

        [JsonConverter(typeof(JsonKeyedValueCollectionConverter<Anything, int, dynamic>))]
        public sealed class Anything : ReadOnlyKeyedValueCollection<int, dynamic>
        {
            protected override int GetKeyForItem(dynamic item) => 1;
        }

        """;

    // The runtime's own assemblies and this project's references, which include Axiotypic.Collections.
    private static readonly MetadataReference[] s_references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path))
    ];

    private static readonly CSharpParseOptions s_parseOptions = new(LanguageVersion.Preview);

    private static readonly ISourceGenerator s_jsonGenerator = ((IIncrementalGenerator)Activator.CreateInstance(
        Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "System.Text.Json.SourceGeneration.dll"))
            .GetType("System.Text.Json.SourceGeneration.JsonSourceGenerator", throwOnError: true)!)!).AsSourceGenerator();

    [Theory]
    [InlineData("ReadOnlyValueCollection<Line>", "Line")]
    [InlineData("ReadOnlyValueCollection<Line?>", "Line")]
    [InlineData("ReadOnlyValueSet<Color>", "Color")]
    [InlineData("ReadOnlyValueDictionary<string, Line>", "Line")]
    [InlineData("ReadOnlySortedValueDictionary<Color, Line>", "Color", "Line")]
    [InlineData("ReadOnlyValueCollection<Line[]>", "Line[]")]
    [InlineData("ReadOnlyValueCollection<List<string?>>", "List<string>")]
    [InlineData("ReadOnlyValueCollection<(int Page, Line Line)>", "(int, Line)")]
    public async Task WarnsAboutEachTypeThatACollectionHides(string collection, params string[] hidden)
    {
        Assert.Equal(hidden, await HiddenTypesAsync($$"""
            public sealed record Order({{collection}} Contents);

            [JsonSerializable(typeof(Order))]
            internal sealed partial class OrderContext : JsonSerializerContext;
            """));
    }

    [Fact]
    public async Task WarnsAboutACollectionInACollectionAndItsItemsTogether()
    {
        Assert.Equal(["Line", "ReadOnlyValueCollection<Line>"], await HiddenTypesAsync("""
            [JsonSerializable(typeof(ReadOnlyValueDictionary<string, ReadOnlyValueCollection<Line>>))]
            internal sealed partial class GroupContext : JsonSerializerContext;
            """));
    }

    [Fact]
    public async Task IgnoresTheKeyOfAKeyedCollection()
    {
        // The JSON is an array of items. The collection gets each key from its item.
        Assert.Equal(["Line"], await HiddenTypesAsync("""
            [JsonSerializable(typeof(Lines))]
            internal sealed partial class LinesContext : JsonSerializerContext;
            """));
    }

    [Theory]
    [InlineData("Spans", "(int Start, int End)")]
    [InlineData("SpanLists", "List<(int Start, int End)>")]
    [InlineData("OptionalLines", "Line")]
    [InlineData("ReadOnlyValueCollection<(int Start, int End)>", "(int, int)")]
    [InlineData("ReadOnlyValueSet<Color?>", "Color?")]
    public async Task TheEntryThatAWarningNamesClearsIt(string collection, string item)
    {
        // A converter in an attribute keeps the names of a tuple's elements. The generator removes them.
        const string Context = "internal sealed partial class ExampleContext : JsonSerializerContext;";
        var entry = $"[JsonSerializable(typeof({collection}))]\n";

        Assert.Equal([item], await HiddenTypesAsync(entry + Context));
        Assert.Empty(await HiddenTypesAsync($"{entry}[JsonSerializable(typeof({item}))]\n{Context}"));
    }

    [Theory]
    [InlineData("[JsonSerializable(typeof(Anything))]")]
    [InlineData("[JsonSerializable(typeof(Page))] [JsonSerializable(typeof(Line))]")]
    [InlineData("[JsonSerializable(typeof(Page))] [JsonSerializable(typeof(List<Line>))]")]
    [InlineData("[JsonSerializable(typeof(ReadOnlyValueDictionary<string, int>))]")]
    [InlineData("[JsonSerializable(typeof(ReadOnlyValueCollection<byte[]>))]")]
    [InlineData("[JsonSerializable(typeof(Ignored))]")]
    [InlineData("[JsonSerializable(typeof(ValueCollection<Line>))]")]
    public async Task AcceptsAContextThatNeedsNoOtherEntry(string entries)
    {
        Assert.Empty(await HiddenTypesAsync($$"""
            public sealed class Ignored
            {
                [JsonIgnore]
                public ReadOnlyValueCollection<Line> Lines { get; set; } = [];
            }

            {{entries}}
            internal sealed partial class ExampleContext : JsonSerializerContext;
            """));
    }

    [Fact]
    public async Task ChecksEachContextOnItsOwn()
    {
        // The generated writer of PageContext uses its own metadata, whatever else the options contain.
        var warning = Assert.Single(await AnalyzeAsync("""
            [JsonSerializable(typeof(Page))]
            internal sealed partial class PageContext : JsonSerializerContext;

            [JsonSerializable(typeof(Line))]
            internal sealed partial class LineContext : JsonSerializerContext;
            """));

        Assert.Equal("'PageContext' includes 'ReadOnlyValueCollection<Line>' but not 'Line', which the collection's " +
            "converter hides from the JSON source generator. Add [JsonSerializable(typeof(Line))].",
            warning.GetMessage(CultureInfo.InvariantCulture));
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        var text = await warning.Location.SourceTree!.GetTextAsync(TestContext.Current.CancellationToken);
        Assert.Equal("PageContext", text.ToString(warning.Location.SourceSpan));
    }

    [Fact]
    public async Task WarnsAgainWhenAnEntryLeadsToAnotherCollection()
    {
        const string Context = "internal sealed partial class BookContext : JsonSerializerContext;";
        const string Book = "[JsonSerializable(typeof(ReadOnlyValueCollection<Page>))]\n";

        Assert.Equal(["Page"], await HiddenTypesAsync(Book + Context));
        Assert.Equal(["Line"], await HiddenTypesAsync(Book + "[JsonSerializable(typeof(Page))]\n" + Context));
    }

    // System.Text.Json has a converter for each of these, but the library leaves them to the caller's context.
    private static readonly Type[] s_undescribed =
    [
        typeof(JsonNode), typeof(JsonArray), typeof(JsonObject), typeof(JsonValue), typeof(JsonDocument),
        typeof(Memory<byte>), typeof(ReadOnlyMemory<byte>)
    ];

    // The described types come from System.Text.Json, not from the library or the analyzer. A type that both leave out
    // then fails, and so does one that a later .NET adds. Another test covers object.
    public static TheoryData<Type, bool> ItemTypes()
    {
        var described = typeof(JsonMetadataServices).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(static property => property.Name.EndsWith("Converter", StringComparison.Ordinal))
            .Select(static property => property.PropertyType.GenericTypeArguments[0])
            .Except([.. s_undescribed, typeof(object)]).ToArray();
        var nullable = described.Where(static type => type.IsValueType)
            .Select(static type => typeof(Nullable<>).MakeGenericType(type));
        Type[] undescribed = [.. s_undescribed, typeof(nint), typeof(char[]), typeof(DayOfWeek), typeof(int[])];
        return [.. described.Concat(nullable).Select(static type => (type, true)), .. undescribed.Select(static type => (type, false))];
    }

    [Theory]
    [MemberData(nameof(ItemTypes))]
    public async Task OnlyATypeThatTheLibraryDoesNotDescribeNeedsAnEntry(Type item, bool described)
    {
        ArgumentNullException.ThrowIfNull(item);
        var warnings = await AnalyzeAsync($$"""
            [JsonSerializable(typeof(ReadOnlyValueCollection<{{Name(item)}}>))]
            internal sealed partial class ItemContext : JsonSerializerContext;
            """);
        var needsNoEntry = typeof(HiddenJsonTypeAnalyzerTests).GetMethod(nameof(NeedsNoEntry), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(item).CreateDelegate<Func<bool>>();

        Assert.Equal(described, needsNoEntry());
        Assert.Equal(described, warnings.Count == 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadingAnObjectNeedsAnEntryThatNoWarningNames(bool describe)
    {
        var missing = CreateOptions(ObjectItemJsonContext.Default);
        var listed = CreateOptions(ListedObjectItemJsonContext.Default);

        var error = Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<ReadOnlyValueCollection<object>>("[1]", missing));
        Assert.Contains("'System.Object'", error.Message, StringComparison.Ordinal);
        var item = Assert.Single(JsonSerializer.Deserialize<ReadOnlyValueCollection<object>>("[1]", listed)!);
        Assert.Equal(1, Assert.IsType<JsonElement>(item).GetInt32());
        Assert.Empty(await HiddenTypesAsync("""
            [JsonSerializable(typeof(ReadOnlyValueCollection<object>))]
            internal sealed partial class ObjectContext : JsonSerializerContext;
            """));

        JsonSerializerOptions CreateOptions(IJsonTypeInfoResolver resolver)
        {
            return new() { TypeInfoResolver = describe ? resolver.WithValueCollections() : resolver };
        }
    }

    // Writes and reads a collection with options that describe only the collection, as a context without an entry for its item does.
    private static bool NeedsNoEntry<T>()
    {
        try
        {
            var json = JsonSerializer.Serialize(new ReadOnlyValueCollection<T>([]), CollectionOnly<T>.Options);
            _ = JsonSerializer.Deserialize<ReadOnlyValueCollection<T>>(json, CollectionOnly<T>.Options);
            return true;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static string Name(Type type)
    {
        return type.IsArray ? $"{Name(type.GetElementType()!)}[]"
            : type.IsGenericType ? $"{type.FullName!.Split('`')[0]}<{Name(type.GetGenericArguments()[0])}>"
            : type.FullName!;
    }

    private static async Task<IEnumerable<string>> HiddenTypesAsync(string source)
    {
        return (await AnalyzeAsync(source).ConfigureAwait(false)).Select(static warning =>
            warning.GetMessage(CultureInfo.InvariantCulture).Split("typeof(")[1].Split("))].")[0]).Order(StringComparer.Ordinal);
    }

    private static async Task<IReadOnlyList<Diagnostic>> AnalyzeAsync(string source)
    {
        var token = TestContext.Current.CancellationToken;
        Compilation compilation = CSharpCompilation.Create("Example", [CSharpSyntaxTree.ParseText(Types + source, s_parseOptions)],
            s_references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        _ = CSharpGeneratorDriver.Create([s_jsonGenerator], parseOptions: s_parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out compilation, out var generated, token);

        Assert.DoesNotContain(generated.Concat(compilation.GetDiagnostics(token)), static d => d.Severity == DiagnosticSeverity.Error);
        return await compilation.WithAnalyzers([new HiddenJsonTypeAnalyzer()]).GetAnalyzerDiagnosticsAsync(token).ConfigureAwait(false);
    }

    private sealed class CollectionOnly<T> : IJsonTypeInfoResolver
    {
        internal static readonly JsonSerializerOptions Options = new() { TypeInfoResolver = new CollectionOnly<T>() };

        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            return type == typeof(ReadOnlyValueCollection<T>)
                ? JsonMetadataServices.CreateValueInfo<ReadOnlyValueCollection<T>>(options, new JsonReadOnlyValueCollectionConverter<T>())
                : null;
        }
    }
}

[JsonSerializable(typeof(ReadOnlyValueCollection<object>))]
internal sealed partial class ObjectItemJsonContext : JsonSerializerContext;

[JsonSerializable(typeof(ReadOnlyValueCollection<object>))]
[JsonSerializable(typeof(object))]
internal sealed partial class ListedObjectItemJsonContext : JsonSerializerContext;
