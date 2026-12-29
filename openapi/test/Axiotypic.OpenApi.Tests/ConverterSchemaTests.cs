// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Axiotypic.Notifications;
using Axiotypic.Values;
using Axiotypic.Values.OpenApi;
using Axiotypic.Values.Text.Json.Serialization;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class ConverterSchemaTests
{
    [Fact]
    public async Task Explicit_converter_mapping_overrides_type_defaults_but_keeps_explicit_type_mappings()
    {
        var document = await OpenApiDocuments.CreateAsync<Tags>(options => options
            .AddValuesSchemas(schemas => schemas
                .MapConverter(typeof(JsonUtf8SpanSerializableValueConverter<,>),
                    () => new() { Type = JsonSchemaType.String, Format = "custom" })
                .MapType<Identifier>(() => new() { Type = JsonSchemaType.String, Format = "id" }))
            .AddValueTypeSchemas()).ConfigureAwait(true);

        Assert.Equal("custom", document.Resolve(document.GetProperty<Tags>("tag"))["format"]?.GetValue<string>());
        Assert.Equal("custom", document.GetProperty<Tags>("items")["items"]?["format"]?.GetValue<string>());
        Assert.Equal("id", document.Resolve(document.GetProperty<Tags>("id"))["format"]?.GetValue<string>());
    }

    [Fact]
    public async Task Property_converter_can_change_enum_text_without_changing_the_json_type()
    {
        var document = await OpenApiDocuments.CreateAsync<Levels>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        var model = new Levels(NotificationLevel.Information, NotificationLevel.Information);
        var written = JsonSerializer.SerializeToNode(model, JsonSerializerOptions.Web);

        foreach (var property in new[] { "normal", "original" })
        {
            var schema = document.Resolve(document.GetProperty<Levels>(property));
            Assert.Contains(Assert.IsType<JsonArray>(schema["enum"]), item => JsonNode.DeepEquals(item, written?[property]));
        }
    }

    [Fact]
    public async Task An_unknown_replacement_converter_does_not_inherit_the_text_format()
    {
        var document = await OpenApiDocuments.CreateAsync<Tags>(
            options => options.AddValueTypeSchemas(),
            configureJson: options => options.Converters.Add(new TagLengthConverter())).ConfigureAwait(true);

        Assert.Null(document.Resolve(document.GetProperty<Tags>("tag"))["format"]);
        Assert.Null(document.GetProperty<Tags>("items")["items"]?["format"]);
    }

    [Fact]
    public async Task An_unknown_property_converter_does_not_reuse_the_default_text_schema()
    {
        var document = await OpenApiDocuments.CreateAsync<CustomProperty>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        var ordinary = document.Resolve(document.GetProperty<CustomProperty>("tag"));
        var custom = document.GetProperty<CustomProperty>("length");

        Assert.Equal("tag", ordinary["format"]?.GetValue<string>());
        Assert.Null(custom["$ref"]);
        Assert.Null(custom["format"]);
    }

    [Fact]
    public async Task A_converter_for_the_nullable_type_applies_only_to_nullable_uses()
    {
        var document = await OpenApiDocuments.CreateAsync<OptionalValues>(
            options => options.AddValueTypeSchemas(schemas => schemas.MapConverter(typeof(OptionalConverter), Integer)),
            configureJson: options => options.Converters.Add(new OptionalConverter())).ConfigureAwait(true);

        Assert.Equal("string", document.Resolve(document.GetProperty<OptionalValues>("tag"))["type"]?.GetValue<string>());
        AssertOptionalInteger(document.GetProperty<OptionalValues>("optional"));
        var restored = document.GetProperty<OptionalValues>("restored");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""["null","string"]"""), restored["type"]), restored.ToJsonString());
        AssertOptionalInteger(document.GetProperty<OptionalValues>("items")["items"]);
        AssertOptionalInteger(document.GetProperty<OptionalValues>("map")["additionalProperties"]);
    }

    [Fact]
    public async Task An_unmapped_nullable_converter_does_not_inherit_the_underlying_schema()
    {
        var document = await OpenApiDocuments.CreateAsync<OptionalValues>(
            options => options.AddValueTypeSchemas(),
            configureJson: options => options.Converters.Add(new OptionalConverter())).ConfigureAwait(true);

        var optional = document.GetProperty<OptionalValues>("optional");
        Assert.Null(optional["oneOf"]);
        Assert.Null(optional["format"]);
        Assert.Null(document.GetProperty<OptionalValues>("items")["items"]?["format"]);
        Assert.Equal("tag", document.Resolve(document.GetProperty<OptionalValues>("tag"))["format"]?.GetValue<string>());
    }

    [Fact]
    public async Task Property_factory_receives_the_nullable_type_it_supports()
    {
        var document = await OpenApiDocuments.CreateAsync<PropertyFactory>(
            options => options.AddValueTypeSchemas(schemas => schemas.MapConverter(typeof(OptionalConverter), Integer)))
            .ConfigureAwait(true);

        AssertOptionalInteger(document.GetProperty<PropertyFactory>("optional"));
    }

    private static OpenApiSchema Integer() => new() { Type = JsonSchemaType.Integer };

    private static void AssertOptionalInteger(JsonNode? schema)
    {
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""["null","integer"]"""), schema?["type"]), schema?.ToJsonString());
    }

    private sealed record Tags(Tag Tag, Tag[] Items, Identifier Id);

    private sealed record CustomProperty(Tag Tag, [property: JsonConverter(typeof(TagLengthConverter))] Tag Length);

    private sealed record Levels(
        NotificationLevel Normal,
        [property: JsonConverter(typeof(JsonStringEnumConverter<NotificationLevel>))] NotificationLevel Original);

    private sealed record OptionalValues(
        Tag Tag,
        Tag? Optional,
        [property: JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<Tag, AsciiString>))] Tag? Restored,
        Tag?[] Items,
        Dictionary<string, Tag?> Map);

    private sealed record PropertyFactory([property: JsonConverter(typeof(OptionalFactory))] Tag? Optional);

    private sealed class OptionalFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(Tag?);

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            return CanConvert(typeToConvert) ? new OptionalConverter() : throw new NotSupportedException();
        }
    }

    private sealed class TagLengthConverter : JsonConverter<Tag>
    {
        public override Tag Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }

        public override void Write(Utf8JsonWriter writer, Tag value, JsonSerializerOptions options)
        {
            writer.WriteNumberValue(value.AsBytes().Length);
        }
    }

    private sealed class OptionalConverter : JsonConverter<Tag?>
    {
        public override Tag? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }

        public override void Write(Utf8JsonWriter writer, Tag? value, JsonSerializerOptions options)
        {
            writer.WriteNumberValue(value.GetValueOrDefault().AsBytes().Length);
        }
    }
}
