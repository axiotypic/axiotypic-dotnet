// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Collections.Analyzers;

/// <summary>
/// The JSON types of a compilation that references Axiotypic.Collections.
/// </summary>
internal sealed class JsonTypes
{
    private const string Collections = "Axiotypic.Collections.Generic.";

    // The analyzer asks for no entry for an item of one of these types, or of its nullable form. CollectionJsonContext in
    // Axiotypic.Collections describes them all except object. System.Text.Json can write an object without an entry for
    // it, but not read one. Tests compare this list and the library with the types that System.Text.Json can convert.
    private static readonly string[] s_describedNames =
    [
        "System.Object", "System.String", "System.Boolean", "System.Char", "System.Byte", "System.SByte", "System.Int16",
        "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64", "System.Int128", "System.UInt128",
        "System.Half", "System.Single", "System.Double", "System.Decimal", "System.Numerics.BFloat16",
        "System.Numerics.Decimal32", "System.Numerics.Decimal64", "System.Numerics.Decimal128", "System.Guid",
        "System.DateTime", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.TimeSpan", "System.Uri",
        "System.Version", "System.Text.Json.JsonElement"
    ];

    private readonly INamedTypeSymbol _entry;
    private readonly INamedTypeSymbol _typeInfo;
    private readonly INamedTypeSymbol _converterAttribute;
    private readonly INamedTypeSymbol? _keyedConverter;
    private readonly ImmutableHashSet<ISymbol?> _converters;

    private JsonTypes(Compilation compilation, INamedTypeSymbol entry, INamedTypeSymbol typeInfo, INamedTypeSymbol converterAttribute)
    {
        _entry = entry;
        _typeInfo = typeInfo;
        _converterAttribute = converterAttribute;
        _keyedConverter = compilation.GetTypeByMetadataName(Collections + "JsonKeyedValueCollectionConverter`3");
        _converters = ImmutableHashSet.Create(SymbolEqualityComparer.Default, _keyedConverter,
            compilation.GetTypeByMetadataName(Collections + "JsonReadOnlyValueCollectionConverter`1"),
            compilation.GetTypeByMetadataName(Collections + "JsonReadOnlyValueSetConverter`1"),
            compilation.GetTypeByMetadataName(Collections + "JsonReadOnlyValueDictionaryConverter`2"),
            compilation.GetTypeByMetadataName(Collections + "JsonReadOnlySortedValueDictionaryConverter`2"));
        var described = s_describedNames.Select(compilation.GetTypeByMetadataName).OfType<ITypeSymbol>().ToArray();
        var nullable = compilation.GetSpecialType(SpecialType.System_Nullable_T);
        Described =
        [
            .. described,
            .. described.Where(static type => type.IsValueType).Select(type => nullable.Construct(type)),
            compilation.CreateArrayTypeSymbol(compilation.GetSpecialType(SpecialType.System_Byte))
        ];
    }

    /// <summary>
    /// Gets the types that need no entry.
    /// </summary>
    internal ImmutableArray<ITypeSymbol> Described { get; }

    /// <summary>
    /// Finds the types, or returns <see langword="null"/> if the compilation cannot use a value collection in a JSON context.
    /// </summary>
    internal static JsonTypes? From(Compilation compilation)
    {
        const string Serialization = "System.Text.Json.Serialization.";
        return compilation.GetTypeByMetadataName(Collections + "ReadOnlyValueCollection`1") is not null
            && compilation.GetTypeByMetadataName(Serialization + "JsonSerializableAttribute") is { } entry
            && compilation.GetTypeByMetadataName(Serialization + "Metadata.JsonTypeInfo`1") is { } typeInfo
            && compilation.GetTypeByMetadataName(Serialization + "JsonConverterAttribute") is { } converterAttribute
                ? new(compilation, entry, typeInfo, converterAttribute)
                : null;
    }

    /// <summary>
    /// Whether an attribute is an entry of a JSON context.
    /// </summary>
    internal bool IsEntry(AttributeData attribute)
    {
        return SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _entry);
    }

    /// <summary>
    /// Gets the types that the JSON source generator found for a context.
    /// </summary>
    internal IEnumerable<ITypeSymbol> GetIncluded(INamedTypeSymbol context)
    {
        return context.GetMembers().OfType<IPropertySymbol>()
            .Select(static property => property.Type).OfType<INamedTypeSymbol>()
            .Where(type => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _typeInfo))
            .Select(static type => type.TypeArguments[0]);
    }

    /// <summary>
    /// Gets the types that a value collection's converter reads and writes, or none for any other type.
    /// </summary>
    internal IEnumerable<ITypeSymbol> GetHeld(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol collection
            || collection.GetAttributes().FirstOrDefault(IsConverter) is not { } attribute
            || attribute.ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol converter
            || !_converters.Contains(converter.OriginalDefinition))
        {
            return [];
        }

        // An attribute on a generic collection names the open converter, which takes the collection's own type arguments.
        var arguments = converter.IsUnboundGenericType ? collection.TypeArguments : converter.TypeArguments;

        // A keyed collection is an array of items in JSON. Each item supplies its key.
        return SymbolEqualityComparer.Default.Equals(converter.OriginalDefinition, _keyedConverter)
            ? arguments.Skip(2)
            : arguments;
    }

    private bool IsConverter(AttributeData attribute)
    {
        return SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _converterAttribute);
    }
}
