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
/// It creates a record, and reads one only when the id already exists. An existing record is accepted
/// only if it describes the same source document, so the client's identity needs permission to create
/// and read items, but not to query, replace or delete them.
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
    /// <exception cref="CosmosException">Cosmos refused to create or read the record.</exception>
    /// <exception cref="InvalidOperationException">The id belongs to a record of a different document.</exception>
    public async ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        var partitionKey = new PartitionKey(item.Partition);
        var typeInfo = ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem;

        using var content = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(item, typeInfo), writable: false);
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
            throw new InvalidOperationException("The deterministic quarantine id is occupied by a different record.");
        }
    }

    private static bool Equivalent(QuarantinedChangeFeedItem existing, QuarantinedChangeFeedItem candidate)
    {
        // The times, attempts, reason, processor version and time to live describe a delivery or a
        // deployment, not the source document. They can differ between deliveries of the same document.
        return string.Equals(existing.Id, candidate.Id, StringComparison.Ordinal)
            && string.Equals(existing.Partition, candidate.Partition, StringComparison.Ordinal)
            && string.Equals(existing.Processor, candidate.Processor, StringComparison.Ordinal)
            && Equivalent(existing.Source, candidate.Source)
            && EquivalentDocument(existing, candidate);
    }

    private static bool Equivalent(ChangeFeedItemProvenance? existing, ChangeFeedItemProvenance? candidate)
    {
        if (existing is null || candidate is null)
        {
            return existing is null && candidate is null;
        }

        // Not the lease, which can change between deliveries.
        return string.Equals(existing.DatabaseName, candidate.DatabaseName, StringComparison.Ordinal)
            && string.Equals(existing.ContainerName, candidate.ContainerName, StringComparison.Ordinal)
            && string.Equals(existing.Partition, candidate.Partition, StringComparison.Ordinal)
            && string.Equals(existing.Id, candidate.Id, StringComparison.Ordinal)
            && string.Equals(existing.ETag, candidate.ETag, StringComparison.Ordinal)
            && existing.Timestamp == candidate.Timestamp
            && string.Equals(existing.DocumentType, candidate.DocumentType, StringComparison.Ordinal)
            && existing.DocumentVersion == candidate.DocumentVersion;
    }

    private static bool EquivalentDocument(
        QuarantinedChangeFeedItem existing,
        QuarantinedChangeFeedItem candidate)
    {
        if (!TryGetVerifiedDocumentHash(candidate, out var candidateHash))
        {
            return false;
        }

        if (TryGetVerifiedDocumentHash(existing, out var existingHash))
        {
            return string.Equals(existingHash, candidateHash, StringComparison.Ordinal);
        }

        // Storing a document can remove white space and change how its strings are escaped, so its hash no
        // longer matches the body beside it. Accept it if the original hashes match and both bodies are the
        // same once written by the same writer. The new record can leave its document out, for example after
        // the size limit was lowered, so compare the one that was delivered.
        return !existing.DocumentTruncated
            && existing.Document is { } stored
            && (candidate.Document ?? candidate.DeliveredDocument) is { } delivered
            && string.Equals(existing.DocumentHash, candidateHash, StringComparison.Ordinal)
            && SerializeDocument(stored).Span.SequenceEqual(SerializeDocument(delivered).Span);
    }

    private static ReadOnlyMemory<byte> SerializeDocument(JsonElement document)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        document.WriteTo(writer);
        writer.Flush();
        return buffer.WrittenMemory;
    }

    private static bool TryGetVerifiedDocumentHash(QuarantinedChangeFeedItem record, out string documentHash)
    {
        documentHash = string.Empty;

        // A record either has its document or says that it left it out.
        if (record.Document.HasValue == record.DocumentTruncated)
        {
            return false;
        }

        if (string.IsNullOrEmpty(record.DocumentHash))
        {
            // Accept a record without a hash if it has the document to compute one from.
            if (!record.Document.HasValue)
            {
                return false;
            }

            documentHash = QuarantinedChangeFeedItem.ComputeDocumentHash(record.Document.Value);
            return true;
        }

        if (record.DocumentHash.Length != 64
            || record.DocumentHash.Any(static character =>
                character is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))))
        {
            return false;
        }

        if (record.Document.HasValue
            && !string.Equals(
                record.DocumentHash,
                QuarantinedChangeFeedItem.ComputeDocumentHash(record.Document.Value),
                StringComparison.Ordinal))
        {
            return false;
        }

        documentHash = record.DocumentHash;
        return true;
    }
}
