// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Reads feed pages and reads and writes quarantine records without the serializer that the caller's
/// <see cref="Microsoft.Azure.Cosmos.CosmosClient"/> uses.
/// </summary>
/// <remarks>
/// The SDK's default serializer is Newtonsoft.Json. It cannot read a <see cref="JsonElement"/> and
/// ignores the attributes that name the properties of a quarantine record. With a serializer of its own,
/// the library works with any client and always stores records in the same form.
/// </remarks>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ChangeFeedPage))]
[JsonSerializable(typeof(QuarantinedChangeFeedItem))]
internal sealed partial class ChangeFeedJsonContext : JsonSerializerContext
{
    public static ChangeFeedJsonContext Shared { get; } = new(new JsonSerializerOptions
    {
        // Leaves text readable in the stored JSON. It is not for embedding in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

        // Cosmos accepts 128 levels of nesting. The default limit of 64 would fail every delivery of a page
        // that contains a deeper document. This leaves room for the page or record around a document.
        MaxDepth = 256,
    });
}

/// <summary>
/// The response envelope that the change feed delivers a batch in.
/// </summary>
internal sealed class ChangeFeedPage
{
    // Required, so that an unexpected envelope fails the batch rather than read as an empty one.
    [JsonPropertyName("Documents")]
    public required IReadOnlyList<JsonElement> Documents { get; init; }
}
