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
    /// Deserializes <see cref="Document"/>. A document that does not fit <typeparamref name="T"/> is a permanent
    /// failure, so the item is quarantined.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A document does not fit if the serializer throws a <see cref="JsonException"/>, if it is <c>null</c>, or if
    /// <typeparamref name="T"/> is an abstract type that needs a type discriminator and the document has none.
    /// </para>
    /// <para>
    /// Any other exception is thrown as it is, for the <see cref="IChangeFeedFailureClassifier"/> to classify. It can
    /// be temporary, or a mistake in the type that would quarantine every item. To refuse a value in a constructor or
    /// converter, throw a <see cref="JsonException"/> or <see cref="ChangeFeedItemException.CreatePermanent"/>.
    /// </para>
    /// <para>
    /// The serializer looks for a type discriminator only at the start of a document, unless
    /// <see cref="JsonSerializerOptions.AllowOutOfOrderMetadataProperties"/> is set.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="jsonTypeInfo">The metadata of the type.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document does not fit the type.</exception>
    public T Deserialize<T>(JsonTypeInfo<T> jsonTypeInfo)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        T? value;

        try
        {
            value = Document.Deserialize(jsonTypeInfo);
        }
        catch (JsonException exception)
        {
            throw CreateUnreadable<T>(exception);
        }
        catch (NotSupportedException exception) when (LacksTypeDiscriminator(jsonTypeInfo))
        {
            throw CreateUnreadable<T>(exception);
        }

        return value ?? throw CreateUnreadable<T>(null);
    }

    /// <summary>
    /// Deserializes <see cref="Document"/>. A document that does not fit <typeparamref name="T"/> is a permanent
    /// failure, so the item is quarantined.
    /// </summary>
    /// <remarks>
    /// It treats exceptions as <see cref="Deserialize{T}(JsonTypeInfo{T})"/> does.
    /// </remarks>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <param name="options">The serializer options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document does not fit the type.</exception>
    [RequiresUnreferencedCode("Deserializing without JsonTypeInfo can need types that trimming removes.")]
    [RequiresDynamicCode("Deserializing without JsonTypeInfo can need code that is generated at run time.")]
    public T Deserialize<T>(JsonSerializerOptions? options)
        where T : notnull
    {
        options ??= JsonSerializerOptions.Default;
        options.MakeReadOnly(populateMissingResolver: true);

        return Deserialize(options.GetTypeInfo<T>());
    }

    /// <summary>
    /// Deserializes <see cref="Document"/> with the serializer's default options. A document that does not fit
    /// <typeparamref name="T"/> is a permanent failure, so the item is quarantined.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is the same as <see cref="Deserialize{T}(JsonSerializerOptions?)"/> with <see langword="null"/>, and treats
    /// exceptions as <see cref="Deserialize{T}(JsonTypeInfo{T})"/> does.
    /// </para>
    /// <para>
    /// The defaults match the name of a property exactly, including its case, and ignore one that does not match. So
    /// <c>id</c> in a document does not set a property <c>Id</c>, and that is not a failure unless the type requires
    /// the property. For names in camel case, use <see cref="JsonSerializerOptions.Web"/>.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type to deserialize the document as.</typeparam>
    /// <returns>The deserialized document.</returns>
    /// <exception cref="ChangeFeedItemException">The document does not fit the type.</exception>
    [RequiresUnreferencedCode("Deserializing without JsonTypeInfo can need types that trimming removes.")]
    [RequiresDynamicCode("Deserializing without JsonTypeInfo can need code that is generated at run time.")]
    public T Deserialize<T>()
        where T : notnull
    {
        return Deserialize<T>(options: null);
    }

    // The serializer throws the same exception for a discriminator that is there but not first, and for a type that it
    // does not support. Those are not the document's failure, so this looks for the discriminator.
    private bool LacksTypeDiscriminator<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        return typeof(T).IsAbstract
            && jsonTypeInfo.PolymorphismOptions is { } polymorphism
            && polymorphism.DerivedTypes.Any(static derived => derived.TypeDiscriminator is not null)
            && Document.ValueKind == JsonValueKind.Object
            && !Document.TryFindProperty(polymorphism.TypeDiscriminatorPropertyName, out _);
    }

    private static ChangeFeedItemException CreateUnreadable<T>(Exception? exception)
    {
        return ChangeFeedItemException.CreatePermanent(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The document cannot be read as {typeof(T).Name}: {exception?.Message ?? "it is null."}"),
            exception);
    }
}
