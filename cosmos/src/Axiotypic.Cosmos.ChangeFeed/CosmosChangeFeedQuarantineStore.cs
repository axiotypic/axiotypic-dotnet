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
/// <para>
/// To store the same record again must succeed, so a new record has to say which document it is about. Set
/// <see cref="QuarantinedChangeFeedItem.Document"/>, or leave it out, set
/// <see cref="QuarantinedChangeFeedItem.DocumentTruncated"/> and give the hash of the document from
/// <see cref="QuarantinedChangeFeedItem.ComputeDocumentHash"/>. If a record has a document and no hash, the store
/// computes the hash and saves it. If you change the document, for example to remove personal data, set
/// <see cref="QuarantinedChangeFeedItem.DocumentHash"/> to <see langword="null"/>.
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
    /// <exception cref="ArgumentException">The store could not recognize <paramref name="item"/> if it arrived again:
    /// it has neither a document nor <see cref="QuarantinedChangeFeedItem.DocumentTruncated"/>, or has both, it leaves
    /// out the document and has no hash, its hash is malformed or belongs to another document, or its text cannot be
    /// stored as it is. Nothing was written.</exception>
    /// <exception cref="CosmosException">Cosmos refused to create or read the record.</exception>
    /// <exception cref="InvalidOperationException">The id belongs to a record of a different document.</exception>
    public async ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        var partitionKey = new PartitionKey(item.Partition);
        var typeInfo = ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem;

        using var content = new MemoryStream(Prepare(ref item), writable: false);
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

    /// <summary>
    /// Adds a missing hash to a new record, and writes it as JSON. Throws if the store could not recognize the record
    /// when it arrives again.
    /// </summary>
    private static byte[] Prepare(ref QuarantinedChangeFeedItem item)
    {
        var typeInfo = ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem;

        // Only this library sets this, and it creates records that pass the checks.
        if (item.DeliveredDocument.HasValue)
        {
            return JsonSerializer.SerializeToUtf8Bytes(item, typeInfo);
        }

        if (item.Document is { ValueKind: JsonValueKind.Undefined or JsonValueKind.Null })
        {
            throw Invalid("Its document is null. Leave the document out and set DocumentTruncated.");
        }

        if (item.Document.HasValue == item.DocumentTruncated)
        {
            throw Invalid("Set either Document or DocumentTruncated.");
        }

        if (string.IsNullOrEmpty(item.DocumentHash))
        {
            item = item.Document is { } document
                ? item.WithDocumentHash(QuarantinedChangeFeedItem.ComputeDocumentHash(document))
                : throw Invalid("It leaves out the document, so set DocumentHash with ComputeDocumentHash.");
        }
        else if (!TryGetVerifiedDocumentHash(item, out _))
        {
            throw Invalid(
                "DocumentHash is not the hash of the document. Use ComputeDocumentHash, or set it to null if the record has the document.");
        }

        byte[] json;
        QuarantinedChangeFeedItem? stored;

        try
        {
            json = JsonSerializer.SerializeToUtf8Bytes(item, typeInfo);
            stored = JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            throw Invalid("It cannot be written as JSON and read again.", exception);
        }

        // Writing can replace text that is not valid Unicode.
        return stored is not null && Equivalent(stored, item)
            ? json
            : throw Invalid("Its text or source changes when it is written as JSON.");

        static ArgumentException Invalid(string reason, Exception? innerException = null)
        {
            return new ArgumentException(
                $"The store could not recognize this record if it arrived again. {reason}", nameof(item), innerException);
        }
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

    private static bool EquivalentDocument(
        QuarantinedChangeFeedItem existing,
        QuarantinedChangeFeedItem candidate)
    {
        if (!TryGetVerifiedDocumentHash(candidate, out var candidateHash))
        {
            return false;
        }

        if (TryGetVerifiedDocumentHash(existing, out var existingHash)
            && string.Equals(existingHash, candidateHash, StringComparison.Ordinal))
        {
            return true;
        }

        // Storing a document can remove white space and change how its strings are escaped, so its hash no
        // longer matches the body beside it. Accept it if the original hashes match and both bodies are the
        // same once written by the same writer. Up to version 0.27.0, a record could be stored without a hash. Its
        // body is then all there is to compare. The new record can leave its document out, for example after
        // the size limit was lowered, so compare the one that was delivered.
        return !existing.DocumentTruncated
            && existing.Document is { } stored
            && (candidate.Document ?? candidate.DeliveredDocument) is { } delivered
            && (string.IsNullOrEmpty(existing.DocumentHash)
                || string.Equals(existing.DocumentHash, candidateHash, StringComparison.Ordinal))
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
