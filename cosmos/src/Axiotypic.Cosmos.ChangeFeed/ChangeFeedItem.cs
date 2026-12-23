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
    /// the default classifier retries that. <see cref="Deserialize{T}(JsonTypeInfo{T})"/> throws a permanent
    /// failure instead.
    /// </remarks>
    public JsonElement Document { get; }

    /// <summary>
    /// Gets where the document came from.
    /// </summary>
    public ChangeFeedItemProvenance Provenance { get; }

    /// <summary>
    /// Deserializes <see cref="Document"/>. A document that cannot be read as a <typeparamref name="T"/> is a
    /// permanent failure, so the item is quarantined.
    /// </summary>
    /// <remarks>
    /// Whatever a constructor or converter of the type throws is also a permanent failure, except a
    /// <see cref="ChangeFeedItemException"/>, which keeps its own classification. A mistake in the type can
    /// therefore quarantine every item, so test it with a real document.
    /// </remarks>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="jsonTypeInfo">The metadata of the type.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document cannot be read as the type.</exception>
    public T Deserialize<T>(JsonTypeInfo<T> jsonTypeInfo)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        // Finds some of the mistakes in the type itself, outside the try block. They are not the document's failure.
        jsonTypeInfo.MakeReadOnly();

        T? value;

        try
        {
            value = Document.Deserialize(jsonTypeInfo);
        }
        catch (Exception exception) when (exception is not (ChangeFeedItemException or OutOfMemoryException))
        {
            // Not only a JsonException. A missing type discriminator is a NotSupportedException, and a constructor
            // can throw anything. The document would fail in the same way each time it was delivered.
            throw CreateUnreadable<T>(exception);
        }

        return value ?? throw CreateUnreadable<T>(null);
    }

    /// <summary>
    /// Deserializes <see cref="Document"/>. A document that cannot be read as a <typeparamref name="T"/> is a
    /// permanent failure, so the item is quarantined.
    /// </summary>
    /// <remarks>
    /// It treats exceptions as <see cref="Deserialize{T}(JsonTypeInfo{T})"/> does.
    /// </remarks>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="options">The serializer options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document cannot be read as the type.</exception>
    [RequiresUnreferencedCode("Deserializing without JsonTypeInfo can need types that trimming removes.")]
    [RequiresDynamicCode("Deserializing without JsonTypeInfo can need code that is generated at run time.")]
    public T Deserialize<T>(JsonSerializerOptions? options)
        where T : notnull
    {
        options ??= JsonSerializerOptions.Default;
        options.MakeReadOnly(populateMissingResolver: true);

        return Deserialize(options.GetTypeInfo<T>());
    }

    private static ChangeFeedItemException CreateUnreadable<T>(Exception? exception)
    {
        return ChangeFeedItemException.Permanent(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The document cannot be read as {typeof(T).Name}: {exception?.Message ?? "it is null."}"),
            exception);
    }
}
