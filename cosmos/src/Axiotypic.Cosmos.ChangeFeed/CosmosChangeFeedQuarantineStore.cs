// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Stores quarantine records in a Cosmos container and never replaces one.
/// </summary>
/// <remarks>
/// <para>
/// It creates a record, and reads one only when the id already exists. An existing record is accepted
/// only if it describes the same source document, so the client's identity needs permission to create
/// and read items, but not to query, replace or delete them.
/// </para>
/// <para>
/// It refuses to write a record that it could not accept again. To create a valid one, set
/// <see cref="QuarantinedChangeFeedItem.Document"/> and leave out
/// <see cref="QuarantinedChangeFeedItem.DocumentHash"/>, which the store then computes. To leave out the document,
/// store the result of <see cref="QuarantinedChangeFeedItem.WithoutDocument"/>.
/// </para>
/// </remarks>
public sealed class CosmosChangeFeedQuarantineStore : IChangeFeedQuarantineStore
{
    private readonly Container _container;

    /// <summary>
    /// Initializes a new instance over the quarantine container.
    /// </summary>
    /// <param name="container">The quarantine container, whose partition key path is <c>/partition</c>. It
    /// must already exist.</param>
    public CosmosChangeFeedQuarantineStore(Container container)
    {
        ArgumentNullException.ThrowIfNull(container);
        _container = container;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// The record could not be accepted if it were stored again, so it was not written. Either
    /// <list type="bullet">
    /// <item><description>its id is empty, or changes in the URL that the SDK reads it from, as a <c>/</c>, a space at
    /// the end or <c>%20</c> does,</description></item>
    /// <item><description>it has neither a document nor <see cref="QuarantinedChangeFeedItem.DocumentTruncated"/>, or
    /// it has both,</description></item>
    /// <item><description>it leaves out the document and has no valid hash,</description></item>
    /// <item><description>its hash is not that of its document,</description></item>
    /// <item><description>its document is JSON <c>null</c> or undefined, or</description></item>
    /// <item><description>its source is missing, or its id, partition, processor or source has text that JSON cannot
    /// hold.</description></item>
    /// </list>
    /// </exception>
    /// <exception cref="JsonException">The document cannot be written as JSON, for example because it has an escaped
    /// surrogate without its pair. Leave it out of the record.</exception>
    /// <exception cref="CosmosException">Cosmos refused to create or read the record.</exception>
    /// <exception cref="InvalidOperationException">The id belongs to a record of a different document,
    /// or to one that does not show which document it is of.</exception>
    public async ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!IsReadableId(item.Id))
        {
            throw new ArgumentException(
                "Cosmos could store the record's Id, but the SDK could not read it back. Set it to the result of "
                + "QuarantinedChangeFeedItem.CreateId, or use only ASCII letters, digits and hyphens.",
                nameof(item));
        }

        item = WithVerifiedDocumentHash(item);

        var partitionKey = new PartitionKey(item.Partition);
        var typeInfo = ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem;
        var json = JsonSerializer.SerializeToUtf8Bytes(item, typeInfo);

        // Compare the record with itself as it will be read, in the way that a retry does.
        if (JsonSerializer.Deserialize(json, typeInfo) is not { } written || !Equivalent(written, item))
        {
            throw new ArgumentException(
                "The record would not read back as it was written. Check that it has a Source, and that no text in its "
                + "Id, Partition, Processor or Source has half of a surrogate pair.",
                nameof(item));
        }

        using var content = new MemoryStream(json, writable: false);
        using var created = await _container
            .CreateItemStreamAsync(content, partitionKey, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (created.StatusCode != HttpStatusCode.Conflict)
        {
            _ = created.EnsureSuccessStatusCode();
            return;
        }

        // A repeated delivery conflicts with the record it created before, but a conflict alone does not
        // prove what that record holds. Compare them before the batch can be checkpointed.
        using var read = await _container
            .ReadItemStreamAsync(item.Id, partitionKey, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        _ = read.EnsureSuccessStatusCode();

        var existing = await JsonSerializer
            .DeserializeAsync(read.Content, typeInfo, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null || !Equivalent(existing, item))
        {
            throw new InvalidOperationException(
                $"The quarantine container already has a different record with the id '{item.Id}'.");
        }
    }

    // In gateway mode, the SDK puts the id in a URL without escaping it. A URL loses white space at the end, decodes
    // %20 and gives characters such as ? and # another meaning, so the SDK would then ask for a different record.
    private static bool IsReadableId(string? id)
    {
        const string Path = "/docs/";

        return !string.IsNullOrEmpty(id)
            && !id.Contains('/', StringComparison.Ordinal)
            && Uri.TryCreate("https://localhost" + Path + id, UriKind.Absolute, out var uri)
            && string.Equals(Uri.UnescapeDataString(uri.AbsolutePath), Path + id, StringComparison.Ordinal);
    }

    private static bool Equivalent(QuarantinedChangeFeedItem existing, QuarantinedChangeFeedItem candidate)
    {
        // The times, attempts, reason, processor version and time to live describe a delivery or a
        // deployment, not the source document. They can differ between deliveries of the same document.
        return string.Equals(existing.Id, candidate.Id, StringComparison.Ordinal)
            && string.Equals(existing.Partition, candidate.Partition, StringComparison.Ordinal)
            && string.Equals(existing.Processor, candidate.Processor, StringComparison.Ordinal)
            && EquivalentSource(existing.Source, candidate.Source)
            && EquivalentDocument(existing, candidate);
    }

    // A stored source can be null, whatever its type says. The lease can change between deliveries.
    private static bool EquivalentSource(ChangeFeedItemProvenance? existing, ChangeFeedItemProvenance candidate)
    {
        return existing is not null && existing with { LeaseToken = candidate.LeaseToken } == candidate;
    }

    // The candidate has been verified, so its hash is that of its document.
    private static bool EquivalentDocument(
        QuarantinedChangeFeedItem existing,
        QuarantinedChangeFeedItem candidate)
    {
        // A record either has its document or says that it left it out.
        if (existing.Document.HasValue == existing.DocumentTruncated)
        {
            return false;
        }

        // Up to version 0.27.0, a record could be stored without a hash. Its document then has to match.
        var hasHash = !string.IsNullOrEmpty(existing.DocumentHash);

        if (hasHash && !string.Equals(existing.DocumentHash, candidate.DocumentHash, StringComparison.Ordinal))
        {
            return false;
        }

        if (existing.Document is not { } stored)
        {
            return hasHash;
        }

        if (string.Equals(
            QuarantinedChangeFeedItem.ComputeDocumentHash(stored),
            candidate.DocumentHash,
            StringComparison.Ordinal))
        {
            return true;
        }

        // Storing a document can remove white space and change how its strings are escaped, so its hash no
        // longer matches the body beside it. Accept it if both bodies are the same once written by the same
        // writer. The new record can leave its document out, for example after the size limit was lowered, so
        // compare the one that was delivered.
        return (candidate.Document ?? candidate.DeliveredDocument) is { } delivered
            && SerializeDocument(stored).Span.SequenceEqual(SerializeDocument(delivered).Span);
    }

    // Leaves out the same property as the hash.
    private static ReadOnlyMemory<byte> SerializeDocument(JsonElement document)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);

        if (document.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();

            foreach (var property in document.EnumerateObject())
            {
                if (!QuarantinedChangeFeedItem.IsSequenceNumber(property))
                {
                    property.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }
        else
        {
            document.WriteTo(writer);
        }

        writer.Flush();
        return buffer.WrittenMemory;
    }

    /// <summary>
    /// Returns <paramref name="item"/> with a hash that matches its document, or throws if the record could not be
    /// told apart from a record of another document when it is stored again.
    /// </summary>
    private static QuarantinedChangeFeedItem WithVerifiedDocumentHash(QuarantinedChangeFeedItem item)
    {
        if (item.Document.HasValue == item.DocumentTruncated)
        {
            throw new ArgumentException(
                "A record must either have its Document or set DocumentTruncated to true, and not both.",
                nameof(item));
        }

        if (item.Document is not { } document)
        {
            return IsHash(item.DocumentHash)
                ? item
                : throw new ArgumentException(
                    "A record that leaves out its document must have the document's hash in lowercase hexadecimal. Use "
                    + "WithoutDocument, or set DocumentHash to the result of ComputeDocumentHash.",
                    nameof(item));
        }

        if (document.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            // A null document reads back as one that is missing, and an undefined one cannot be written.
            throw new ArgumentException(
                "A document that is null or undefined cannot be stored. Use WithoutDocument to leave it out.",
                nameof(item));
        }

        var documentHash = QuarantinedChangeFeedItem.ComputeDocumentHash(document);

        if (string.IsNullOrEmpty(item.DocumentHash))
        {
            return item.WithDocumentHash(documentHash);
        }

        return string.Equals(item.DocumentHash, documentHash, StringComparison.Ordinal)
            ? item
            : throw new ArgumentException(
                "The record's DocumentHash is not the hash of its Document. Leave it out, or set it to the result of "
                + "ComputeDocumentHash.",
                nameof(item));
    }

    private static bool IsHash(string? text)
    {
        return text is { Length: 64 }
            && text.All(static character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }
}
