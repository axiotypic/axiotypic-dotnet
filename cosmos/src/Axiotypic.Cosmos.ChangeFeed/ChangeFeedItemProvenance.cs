// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Where a change feed item came from. It holds enough to find the source document again.
/// </summary>
public sealed record ChangeFeedItemProvenance
{
    /// <summary>
    /// The partition value recorded when the source document's partition key could not be read.
    /// </summary>
    public const string UnknownPartition = "_unknown";

    /// <summary>
    /// Gets the source database.
    /// </summary>
    [JsonPropertyName("database")]
    public required string DatabaseName { get; init; }

    /// <summary>
    /// Gets the source container.
    /// </summary>
    [JsonPropertyName("container")]
    public required string ContainerName { get; init; }

    /// <summary>
    /// Gets the source document's partition key value, or <see cref="UnknownPartition"/> when the
    /// configured partition key path is missing, empty or not a string.
    /// </summary>
    [JsonPropertyName("partition")]
    public required string Partition { get; init; }

    /// <summary>
    /// Gets the source document's id.
    /// </summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>
    /// Gets the source document's ETag at the version that the feed delivered.
    /// </summary>
    [JsonPropertyName("etag")]
    public string? ETag { get; init; }

    /// <summary>
    /// Gets when the server last wrote the document, from its <c>_ts</c> property, or <see langword="null"/>
    /// if that is missing or is not a time.
    /// </summary>
    [JsonPropertyName("ts")]
    public DateTimeOffset? Timestamp { get; init; }

    /// <summary>
    /// Gets the document's type discriminator, read from its <c>_t</c> property, if it has one.
    /// </summary>
    [JsonPropertyName("document_type")]
    public string? DocumentType { get; init; }

    /// <summary>
    /// Gets the version of the document's schema, read from its integer <c>v</c> property, if it has one.
    /// </summary>
    [JsonPropertyName("document_version")]
    public int? DocumentVersion { get; init; }

    /// <summary>
    /// Gets the lease that the item was delivered under.
    /// </summary>
    [JsonPropertyName("lease_token")]
    public string? LeaseToken { get; init; }

    /// <summary>
    /// Reads the provenance of <paramref name="document"/> without throwing for a malformed document.
    /// </summary>
    /// <param name="document">The raw source document as the feed delivered it.</param>
    /// <param name="databaseName">The source database name.</param>
    /// <param name="containerName">The source container name.</param>
    /// <param name="partitionKeyPath">The source container's partition key path, such as <c>/partition</c>.</param>
    /// <param name="leaseToken">The lease that the item was delivered under.</param>
    /// <returns>
    /// The provenance, or <see langword="null"/> when the document has no usable <c>id</c>. A partition
    /// that cannot be read becomes <see cref="UnknownPartition"/>, and an optional property that cannot
    /// be read becomes <see langword="null"/>.
    /// </returns>
    public static ChangeFeedItemProvenance? TryRead(
        JsonElement document,
        string databaseName,
        string containerName,
        string partitionKeyPath,
        string? leaseToken)
    {
        ArgumentNullException.ThrowIfNull(databaseName);
        ArgumentNullException.ThrowIfNull(containerName);
        ArgumentNullException.ThrowIfNull(partitionKeyPath);

        if (document.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!TryGetString(document, "id", out var id))
        {
            return null;
        }

        return new ChangeFeedItemProvenance
        {
            DatabaseName = databaseName,
            ContainerName = containerName,
            Partition = ReadPartition(document, partitionKeyPath),
            Id = id,
            ETag = TryGetString(document, "_etag", out var etag) ? etag : null,
            Timestamp = ReadTimestamp(document),
            DocumentType = TryGetString(document, "_t", out var documentType) ? documentType : null,
            DocumentVersion = TryGetProperty(document, "v", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var versionValue)
                    ? versionValue
                    : null,
            LeaseToken = leaseToken,
        };
    }

    private static string ReadPartition(JsonElement document, string partitionKeyPath)
    {
        var current = document;

        foreach (var range in partitionKeyPath.AsSpan().Split('/'))
        {
            var segment = partitionKeyPath.AsSpan(range);

            // The path starts with a separator, so the first segment is empty.
            if (segment.IsEmpty)
            {
                continue;
            }

            // A path can have quotes around a name, such as one with a hyphen. They are not part of the name.
            if (segment is ['"', .., '"'] or ['\'', .., '\''])
            {
                segment = segment[1..^1];
            }

            if (current.ValueKind != JsonValueKind.Object || !TryGetProperty(current, segment, out current))
            {
                return UnknownPartition;
            }
        }

        if (current.ValueKind != JsonValueKind.String)
        {
            return UnknownPartition;
        }

        return TryReadString(current, out var partition) && !string.IsNullOrEmpty(partition)
            ? partition
            : UnknownPartition;
    }

    private static DateTimeOffset? ReadTimestamp(JsonElement document)
    {
        // Cosmos writes _ts as whole Unix seconds. Any other number is unusable, but it must not throw:
        // the exception would fail the batch every time the feed delivered it.
        if (!TryGetProperty(document, "_ts", out var timestamp)
            || timestamp.ValueKind != JsonValueKind.Number
            || !timestamp.TryGetInt64(out var seconds))
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static bool TryGetString(JsonElement document, string propertyName, out string value)
    {
        if (TryGetProperty(document, propertyName, out var property)
            && property.ValueKind == JsonValueKind.String
            && TryReadString(property, out var text)
            && !string.IsNullOrEmpty(text))
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryGetProperty(JsonElement element, ReadOnlySpan<char> propertyName, out JsonElement value)
    {
        try
        {
            return element.TryGetProperty(propertyName, out value);
        }
        catch (InvalidOperationException)
        {
            // It decodes the names that it compares, and one of them has an escaped surrogate without its pair.
            return TryFindProperty(element, propertyName, out value);
        }
    }

    // Compares the names as they are written, without decoding them, so it does not find a name with an escape in it.
    // Catching an exception for each one instead would make a document with many such names slow to read. Like
    // TryGetProperty, it gives the last property with the name.
    private static bool TryFindProperty(JsonElement element, ReadOnlySpan<char> propertyName, out JsonElement value)
    {
        ReadOnlySpan<byte> utf8Name = Encoding.UTF8.GetBytes(propertyName.ToString());
        var found = false;
        value = default;

        foreach (var property in element.EnumerateObject())
        {
            if (JsonMarshal.GetRawUtf8PropertyName(property).SequenceEqual(utf8Name))
            {
                value = property.Value;
                found = true;
            }
        }

        return found;
    }

    private static bool TryReadString(JsonElement property, out string? value)
    {
        try
        {
            value = property.GetString();
            return true;
        }
        catch (InvalidOperationException)
        {
            // Parsing accepts an escaped surrogate without its pair, but it cannot be decoded.
            value = null;
            return false;
        }
    }
}
