// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Creates a processor's quarantine records, within the limits that Cosmos sets for an item.
/// </summary>
internal sealed class QuarantineRecordFactory
{
    // Cosmos refuses an item with more levels of objects and arrays than this.
    private const int MaxLevels = 128;

    // Cosmos refuses an item of more than 2 MB. This leaves room for the properties that it adds.
    private const int MaxBytes = 2_000_000;

    // Limits the text that a record copies from an exception or from the document's type.
    private const int MaxTextLength = 1024;

    private readonly string _processorName;
    private readonly ChangeFeedHostOptions _options;
    private readonly TimeProvider _timeProvider;

    public QuarantineRecordFactory(string processorName, ChangeFeedHostOptions options, TimeProvider timeProvider)
    {
        _processorName = processorName;
        _options = options;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Describes an attempt that has just failed.
    /// </summary>
    public ChangeFeedProcessingAttempt CreateAttempt(int attempt, ChangeFeedItemFailureKind kind, Exception exception)
    {
        return new ChangeFeedProcessingAttempt
        {
            Attempt = attempt,
            At = _timeProvider.GetUtcNow(),
            Kind = kind,
            ErrorType = exception.GetType().FullName ?? exception.GetType().Name,
            Error = string.IsNullOrEmpty(exception.Message) ? "(no message)" : exception.Message.Truncate(MaxTextLength),
        };
    }

    /// <summary>
    /// Creates the record of an item whose last attempt failed permanently.
    /// </summary>
    public QuarantinedChangeFeedItem CreateForFailure(
        JsonElement document,
        ChangeFeedItemProvenance provenance,
        IReadOnlyList<ChangeFeedProcessingAttempt> attempts)
    {
        return Create(
            document,
            QuarantinedChangeFeedItem.ComputeDocumentHash(document),
            provenance,
            attempts,
            attempts[^1].Error);
    }

    /// <summary>
    /// Creates the record of a document with no usable id. It is identified by a hash of its content, so different
    /// documents have different records, and the same one maps to its own.
    /// </summary>
    public QuarantinedChangeFeedItem CreateForMalformedDocument(JsonElement document, string leaseToken)
    {
        var hash = QuarantinedChangeFeedItem.ComputeDocumentHash(document);

        var provenance = new ChangeFeedItemProvenance
        {
            DatabaseName = _options.DatabaseName,
            ContainerName = _options.SourceContainerName,
            Partition = ChangeFeedItemProvenance.UnknownPartition,
            Id = string.Create(CultureInfo.InvariantCulture, $"_malformed-{hash[..32]}"),
            LeaseToken = leaseToken,
        };

        return Create(
            document, hash, provenance, attempts: [], "The document has malformed provenance or no usable 'id' property.");
    }

    private QuarantinedChangeFeedItem Create(
        JsonElement document,
        string documentHash,
        ChangeFeedItemProvenance provenance,
        IReadOnlyList<ChangeFeedProcessingAttempt> attempts,
        string reason)
    {
        var now = _timeProvider.GetUtcNow();

        // Cosmos limits the length of an id and a partition key value, but the type can be any text.
        var source = provenance with { DocumentType = provenance.DocumentType?.Truncate(MaxTextLength) };

        if (IsWithinDocumentLimit(document))
        {
            var record = CreateRecord(keepDocument: true);

            if (CanStore(record))
            {
                return record;
            }
        }

        return CreateRecord(keepDocument: false);

        QuarantinedChangeFeedItem CreateRecord(bool keepDocument) => new()
        {
            Id = QuarantinedChangeFeedItem.CreateId(_processorName, provenance),
            Partition = provenance.Partition,
            Processor = _processorName,
            ProcessorVersion = _options.ProcessorVersion,
            Source = source,
            Reason = reason,
            FirstFailure = attempts.Count > 0 ? attempts[0].At : now,
            LastFailure = attempts.Count > 0 ? attempts[^1].At : now,
            Quarantined = now,
            Attempts = attempts,
            Document = keepDocument ? document : null,
            DocumentTruncated = !keepDocument,
            DocumentHash = documentHash,
            DeliveredDocument = document,

            // Without a ttl, the record would expire with the container's DefaultTimeToLive if it has one.
            TimeToLive = _options.QuarantineTimeToLive is { } timeToLive
                ? (int)Math.Ceiling(timeToLive.TotalSeconds)
                : QuarantinedChangeFeedItem.NeverExpires,
        };
    }

    private bool IsWithinDocumentLimit(JsonElement document)
    {
        return _options.MaxQuarantinedDocumentBytes > 0
            && document.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            && JsonMarshal.GetRawUtf8Value(document).Length <= _options.MaxQuarantinedDocumentBytes;
    }

    // Writes the record as the store does, because the document can be larger in it than it was in the feed, where
    // less of its text was escaped.
    private static bool CanStore(QuarantinedChangeFeedItem record)
    {
        using var writer = new Utf8JsonWriter(Stream.Null, new JsonWriterOptions
        {
            Encoder = ChangeFeedJsonContext.Shared.Options.Encoder,
            MaxDepth = MaxLevels,
        });

        try
        {
            JsonSerializer.Serialize(writer, record, ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem);
        }
        catch (JsonException)
        {
            // The document has too many levels, or it has an escaped surrogate without its pair. Parsing accepts one,
            // but it cannot be written.
            return false;
        }

        return writer.BytesCommitted + writer.BytesPending <= MaxBytes;
    }
}
