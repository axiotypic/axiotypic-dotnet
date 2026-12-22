// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// One document delivered by the change feed, as raw JSON with its provenance.
/// </summary>
/// <remarks>
/// The host never deserializes the feed as a typed document. The Cosmos SDK deserializes a whole batch
/// before it calls its handler, so a single document that does not fit the type would fail the batch
/// and stall the feed. An <see cref="IChangeFeedItemProcessor"/> deserializes what it recognizes and
/// throws <see cref="ChangeFeedItemException"/> for what it cannot process.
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
    public JsonElement Document { get; }

    /// <summary>
    /// Gets where the document came from.
    /// </summary>
    public ChangeFeedItemProvenance Provenance { get; }
}
