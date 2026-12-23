// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// One document delivered by the change feed, as raw JSON with its provenance.
/// </summary>
/// <remarks>
/// The host never deserializes the feed as a typed document. The Cosmos SDK deserializes a whole batch
/// before it calls its handler, so a single document that does not fit the type would fail the batch
/// and stall the feed. An <see cref="IChangeFeedItemProcessor"/> deserializes what it recognizes, with
/// <see cref="Deserialize{T}(JsonTypeInfo{T})"/>, and throws <see cref="ChangeFeedItemException"/> for what
/// it cannot process.
/// </remarks>
public sealed class ChangeFeedItem
{
    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="document">The raw source document.</param>
    /// <param name="provenance">Where the document came from.</param>
    public ChangeFeedItem(JsonElement document, ChangeFeedItemProvenance provenance)
    {
        ArgumentNullException.ThrowIfNull(provenance);

        Document = document;
        Provenance = provenance;
    }

    /// <summary>
    /// Gets the raw source document as the feed delivered it, including Cosmos system properties.
    /// </summary>
    /// <remarks>
    /// JSON can escape half of a surrogate pair, such as <c>\uD800</c>, which is not text. A
    /// <see cref="JsonElement"/> throws an <see cref="InvalidOperationException"/> when it has to decode one, and
    /// the default classifier retries that. If you deserialize the document as a type of your own instead, it is a
    /// permanent failure.
    /// </remarks>
    public JsonElement Document { get; }

    /// <summary>
    /// Gets where the document came from.
    /// </summary>
    public ChangeFeedItemProvenance Provenance { get; }

    /// <summary>
    /// Deserializes <see cref="Document"/>. A document that does not fit <typeparamref name="T"/> is a
    /// permanent failure, so the item is quarantined.
    /// </summary>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="jsonTypeInfo">The metadata of the type.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document does not fit the type.</exception>
    public T Deserialize<T>(JsonTypeInfo<T> jsonTypeInfo)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        try
        {
            return Document.Deserialize(jsonTypeInfo) ?? throw CreateUnreadable<T>(null);
        }
        catch (JsonException exception)
        {
            throw CreateUnreadable<T>(exception);
        }
    }

    /// <summary>
    /// Deserializes <see cref="Document"/>. A document that does not fit <typeparamref name="T"/> is a
    /// permanent failure, so the item is quarantined.
    /// </summary>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="options">The serializer options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document does not fit the type.</exception>
    [RequiresUnreferencedCode("Deserializing without JsonTypeInfo can need types that trimming removes.")]
    [RequiresDynamicCode("Deserializing without JsonTypeInfo can need code that is generated at run time.")]
    public T Deserialize<T>(JsonSerializerOptions? options)
        where T : notnull
    {
        try
        {
            return Document.Deserialize<T>(options) ?? throw CreateUnreadable<T>(null);
        }
        catch (JsonException exception)
        {
            throw CreateUnreadable<T>(exception);
        }
    }

    private static ChangeFeedItemException CreateUnreadable<T>(JsonException? exception)
    {
        return ChangeFeedItemException.Permanent(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The document cannot be read as {typeof(T).Name}: {exception?.Message ?? "it is null."}"),
            exception);
    }
}
