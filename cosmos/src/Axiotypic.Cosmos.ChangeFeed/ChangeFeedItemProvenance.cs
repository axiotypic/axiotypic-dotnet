// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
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
    /// Reads the provenance of <paramref name="document"/> without throwing for a malformed document, and
    /// returns <see langword="null"/> if the document has no usable <c>id</c>.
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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="databaseName"/>, <paramref name="containerName"/> or <paramref name="partitionKeyPath"/>
    /// is <see langword="null"/>.
    /// </exception>
    public static ChangeFeedItemProvenance? ReadOrDefault(
        JsonElement document,
        string databaseName,
        string containerName,
        string partitionKeyPath,
        string? leaseToken)
    {
        return TryRead(document, databaseName, containerName, partitionKeyPath, leaseToken, out var provenance)
            ? provenance
            : null;
    }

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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="databaseName"/>, <paramref name="containerName"/> or <paramref name="partitionKeyPath"/>
    /// is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// This method calls <see cref="ReadOrDefault"/>, which takes the same arguments and returns the same result.
    /// </remarks>
    [Obsolete("Use ReadOrDefault with the same arguments, or add an out argument to get a Boolean result.")]
    public static ChangeFeedItemProvenance? TryRead(
        JsonElement document,
        string databaseName,
        string containerName,
        string partitionKeyPath,
        string? leaseToken)
    {
        return ReadOrDefault(document, databaseName, containerName, partitionKeyPath, leaseToken);
    }

    /// <summary>
    /// Reads the provenance of <paramref name="document"/> without throwing for a malformed document, and
    /// returns whether the document has a usable <c>id</c>.
    /// </summary>
    /// <param name="document">The raw source document as the feed delivered it.</param>
    /// <param name="databaseName">The source database name.</param>
    /// <param name="containerName">The source container name.</param>
    /// <param name="partitionKeyPath">The source container's partition key path, such as <c>/partition</c>.</param>
    /// <param name="leaseToken">The lease that the item was delivered under.</param>
    /// <param name="provenance">
    /// The provenance, or <see langword="null"/> when the method returns <see langword="false"/>. A partition
    /// that cannot be read becomes <see cref="UnknownPartition"/>, and an optional property that cannot
    /// be read becomes <see langword="null"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the document is an object with a usable <c>id</c>; otherwise,
    /// <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="databaseName"/>, <paramref name="containerName"/> or <paramref name="partitionKeyPath"/>
    /// is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// In F#, pass <paramref name="provenance"/> with <c>&amp;</c>. A call that leaves it out uses the obsolete
    /// overload. For the provenance or <see langword="null"/>, call <see cref="ReadOrDefault"/>.
    /// </remarks>
    public static bool TryRead(
        JsonElement document,
        string databaseName,
        string containerName,
        string partitionKeyPath,
        string? leaseToken,
        [NotNullWhen(true)] out ChangeFeedItemProvenance? provenance)
    {
        ArgumentNullException.ThrowIfNull(databaseName);
        ArgumentNullException.ThrowIfNull(containerName);
        ArgumentNullException.ThrowIfNull(partitionKeyPath);

        if (document.ValueKind != JsonValueKind.Object || !TryGetString(document, "id", out var id))
        {
            provenance = null;
            return false;
        }

        provenance = new ChangeFeedItemProvenance
        {
            DatabaseName = databaseName,
            ContainerName = containerName,
            Partition = ReadPartition(document, partitionKeyPath),
            Id = id,
            ETag = TryGetString(document, "_etag", out var etag) ? etag : null,
            Timestamp = ReadTimestamp(document),
            DocumentType = TryGetString(document, "_t", out var documentType) ? documentType : null,
            DocumentVersion = document.TryFindProperty("v", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var versionValue)
                    ? versionValue
                    : null,
            LeaseToken = leaseToken,
        };

        return true;
    }

    private static string ReadPartition(JsonElement document, string partitionKeyPath)
    {
        var current = document;

        for (var rest = partitionKeyPath.AsSpan().TrimStart('/'); !rest.IsEmpty; rest = rest.TrimStart('/'))
        {
            ReadOnlySpan<char> name;

            // A path can have quotes around a name, such as one with a hyphen or a slash. They are not part of the name.
            if (rest[0] is '"' or '\'' && rest[1..].IndexOf(rest[0]) is >= 0 and var length)
            {
                name = rest.Slice(1, length);
                rest = rest[(length + 2)..];
            }
            else
            {
                var end = rest.IndexOf('/');
                name = end < 0 ? rest : rest[..end];
                rest = rest[name.Length..];
            }

            if (current.ValueKind != JsonValueKind.Object || !current.TryFindProperty(name, out current))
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
        if (!document.TryFindProperty("_ts", out var timestamp)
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
        if (document.TryFindProperty(propertyName, out var property)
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
