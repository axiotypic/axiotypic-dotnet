// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The record of a change feed item that could not be processed. It is stored <b>before</b> the batch
/// that delivered the item is checkpointed.
/// </summary>
/// <remarks>
/// <para>
/// The id depends only on the processor name, the source id and the source ETag, so an item that is
/// delivered again maps to the record it already has.
/// </para>
/// <para>
/// A record normally holds the whole source document, and it holds the messages of the exceptions that the
/// item processor threw. Protect the quarantine container as you would the source container. A record is
/// kept until something deletes it, unless
/// <see cref="ChangeFeedHostOptions.QuarantineTimeToLive"/> is set.
/// </para>
/// </remarks>
public sealed class QuarantinedChangeFeedItem
{
    /// <summary>
    /// The type discriminator written on every quarantine record.
    /// </summary>
    public const string DocumentType = "change_feed.quarantined";

    /// <summary>
    /// The longest readable prefix kept in front of the hash in an id.
    /// </summary>
    private const int MaxPrefixLength = 64;

    /// <summary>
    /// The <see cref="TimeToLive"/> of a record that is kept whatever the container's default is.
    /// </summary>
    internal const int NeverExpires = -1;

    private static readonly char[] s_forbiddenIdCharacters = ['/', '\\', '?', '#', '"'];

    /// <summary>
    /// Gets the record's id, as <see cref="CreateId"/> builds it.
    /// </summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>
    /// Gets the record's partition key value, which is the source document's. The quarantine container's
    /// partition key path must be <c>/partition</c>.
    /// </summary>
    [JsonPropertyName("partition")]
    public required string Partition { get; init; }

    /// <summary>
    /// Gets the type discriminator, <see cref="DocumentType"/>.
    /// </summary>
    [JsonPropertyName("_t")]
    public string Type { get; } = DocumentType;

    /// <summary>
    /// Gets the name of the processor that quarantined the item.
    /// </summary>
    [JsonPropertyName("processor")]
    public required string Processor { get; init; }

    /// <summary>
    /// Gets the version of the processor that quarantined the item, from
    /// <see cref="ChangeFeedHostOptions.ProcessorVersion"/>.
    /// </summary>
    [JsonPropertyName("processor_version")]
    public required string ProcessorVersion { get; init; }

    /// <summary>
    /// Gets where the source document came from. It keeps up to 1,024 characters of the document's type.
    /// </summary>
    [JsonPropertyName("source")]
    public required ChangeFeedItemProvenance Source { get; init; }

    /// <summary>
    /// Gets why the item was quarantined. After a failed attempt, it is the message of the last exception, up
    /// to 1,024 characters.
    /// </summary>
    [JsonPropertyName("reason")]
    public required string Reason { get; init; }

    /// <summary>
    /// Gets when the first attempt failed, or when the item was quarantined if there was no attempt.
    /// </summary>
    [JsonPropertyName("first_failure")]
    public required DateTimeOffset FirstFailure { get; init; }

    /// <summary>
    /// Gets when the last attempt failed, or when the item was quarantined if there was no attempt.
    /// </summary>
    [JsonPropertyName("last_failure")]
    public required DateTimeOffset LastFailure { get; init; }

    /// <summary>
    /// Gets when the item was quarantined.
    /// </summary>
    [JsonPropertyName("quarantined")]
    public required DateTimeOffset Quarantined { get; init; }

    /// <summary>
    /// Gets every attempt to process the item in the delivery that quarantined it. It is empty for an item
    /// with no usable id, which is quarantined without an attempt.
    /// </summary>
    [JsonPropertyName("attempts")]
    public required IReadOnlyList<ChangeFeedProcessingAttempt> Attempts { get; init; }

    /// <summary>
    /// Gets the source document as the feed delivered it, or <see langword="null"/> when
    /// <see cref="DocumentTruncated"/> is <see langword="true"/>.
    /// </summary>
    [JsonPropertyName("document")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Document { get; init; }

    /// <summary>
    /// Gets whether the record leaves out the source document, because it was larger than
    /// <see cref="ChangeFeedHostOptions.MaxQuarantinedDocumentBytes"/>, would have made the record larger or
    /// more deeply nested than Cosmos accepts, was missing or could not be written as JSON.
    /// </summary>
    [JsonPropertyName("document_truncated")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DocumentTruncated { get; init; }

    /// <summary>
    /// Gets the hash of the source document as <see cref="ComputeDocumentHash"/> computes it, even when
    /// <see cref="Document"/> leaves the document out.
    /// </summary>
    /// <remarks>
    /// It shows whether a record with the same id holds the same source document. The host always sets it. If you
    /// create a record with a <see cref="Document"/>, you can leave it <see langword="null"/>, and
    /// <see cref="CosmosChangeFeedQuarantineStore"/> computes it and stores it. A record without a document needs it.
    /// </remarks>
    [JsonPropertyName("document_sha256")]
    public string? DocumentHash { get; init; }

    /// <summary>
    /// Gets the source document as the feed delivered it, even when <see cref="Document"/> leaves it out.
    /// It is not stored. <see cref="CosmosChangeFeedQuarantineStore"/> compares it with an earlier record.
    /// </summary>
    [JsonIgnore]
    internal JsonElement? DeliveredDocument { get; init; }

    /// <summary>
    /// Gets how many seconds Cosmos keeps the record after it was written, from
    /// <see cref="ChangeFeedHostOptions.QuarantineTimeToLive"/>, or <c>-1</c> to keep it until something
    /// deletes it. If it is <see langword="null"/>, the container's <c>DefaultTimeToLive</c> applies.
    /// </summary>
    [JsonPropertyName("ttl")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TimeToLive { get; init; }

    /// <summary>
    /// Builds the id of the record for a source document that a processor quarantines.
    /// </summary>
    /// <remarks>
    /// The id is a readable prefix from the processor name, a hyphen and a SHA-256 hash of the processor
    /// name, source id and ETag. The hash alone identifies the record. A new version of a source
    /// document has a new ETag, and so a record of its own.
    /// </remarks>
    /// <param name="processorName">The processor name. If it has a percent sign before two hexadecimal digits, which a
    /// host does not allow, <see cref="CosmosChangeFeedQuarantineStore"/> refuses the id.</param>
    /// <param name="provenance">The source document's provenance.</param>
    /// <returns>An id that Cosmos accepts.</returns>
    public static string CreateId(string processorName, ChangeFeedItemProvenance provenance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processorName);
        ArgumentNullException.ThrowIfNull(provenance);

        // Hashed rather than joined. An id cannot contain some of the characters in an ETag and has a
        // maximum length, so a joined id would lose characters and two documents could share one.
        var hash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(
                LengthPrefixed(processorName, provenance.Id, provenance.ETag ?? string.Empty))));

        var prefix = Sanitize(processorName).Truncate(MaxPrefixLength);

        return string.Create(CultureInfo.InvariantCulture, $"{prefix}-{hash}");
    }

    /// <summary>
    /// Copies the record without its <see cref="Document"/>, for example because the document is too large to store.
    /// </summary>
    /// <remarks>
    /// The copy has the document's <see cref="DocumentHash"/>, and <see cref="DocumentTruncated"/> is
    /// <see langword="true"/>. It also keeps a reference to the document, which is not stored.
    /// <see cref="CosmosChangeFeedQuarantineStore"/> needs it to compare the copy with an earlier record that has the
    /// document. Do not dispose the <see cref="JsonDocument"/> that holds it until the copy has been stored.
    /// </remarks>
    /// <returns>The copy, or this record if it already leaves out its document.</returns>
    /// <exception cref="InvalidOperationException">The record has no document and does not say that it leaves it out,
    /// or its <see cref="DocumentHash"/> is not that of its document.</exception>
    public QuarantinedChangeFeedItem WithoutDocument()
    {
        if (Document is not { } document)
        {
            return DocumentTruncated
                ? this
                : throw new InvalidOperationException("The record has no document to leave out.");
        }

        var documentHash = ComputeDocumentHash(document);

        if (!string.IsNullOrEmpty(DocumentHash) && !string.Equals(DocumentHash, documentHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The record's DocumentHash is not the hash of its Document.");
        }

        return Copy(document: null, documentTruncated: true, documentHash, deliveredDocument: document);
    }

    /// <summary>
    /// Computes the <see cref="DocumentHash"/> of a source document.
    /// </summary>
    /// <remarks>
    /// It is the SHA-256 hash of the document's JSON text as UTF-8, without the <c>_lsn</c> property that the change
    /// feed adds to the document. White space and escapes change it, so compute it from the document as it was
    /// delivered and not from one that was written again. An undefined <see cref="JsonElement"/> has the hash of empty
    /// text.
    /// </remarks>
    /// <param name="document">The source document as it was delivered.</param>
    /// <returns>The hash, as 64 lowercase hexadecimal digits.</returns>
    /// <exception cref="ObjectDisposedException">The <see cref="JsonDocument"/> that holds the document was
    /// disposed.</exception>
    public static string ComputeDocumentHash(JsonElement document)
    {
        var json = document.ValueKind == JsonValueKind.Undefined ? [] : JsonMarshal.GetRawUtf8Value(document);

        if (document.ValueKind != JsonValueKind.Object)
        {
            return Convert.ToHexStringLower(SHA256.HashData(json));
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // The text before this has been hashed or left out.
        var next = 0;
        var previousEnd = 0;
        var afterAnother = false;

        foreach (var property in document.EnumerateObject())
        {
            var value = JsonMarshal.GetRawUtf8Value(property.Value);
            _ = json.Overlaps(value, out var valueStart);
            var end = valueStart + value.Length;

            if (IsSequenceNumber(property))
            {
                // Leaves out the comma before the property as well, if another property is before it.
                if (afterAnother)
                {
                    hash.AppendData(json[next..previousEnd]);
                }
                else if (next == 0)
                {
                    hash.AppendData(json[..json.IndexOf((byte)'"')]);
                }

                next = end;
            }
            else
            {
                // Otherwise leaves out the comma after it, up to the quote that starts this property's name.
                if (!afterAnother && next > 0)
                {
                    next += json[next..].IndexOf((byte)'"');
                }

                afterAnother = true;
            }

            previousEnd = end;
        }

        hash.AppendData(json[next..]);

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// Copies the record with a <see cref="DocumentHash"/>.
    /// </summary>
    internal QuarantinedChangeFeedItem WithDocumentHash(string documentHash)
    {
        return Copy(Document, DocumentTruncated, documentHash, DeliveredDocument);
    }

    private QuarantinedChangeFeedItem Copy(
        JsonElement? document,
        bool documentTruncated,
        string documentHash,
        JsonElement? deliveredDocument)
    {
        return new QuarantinedChangeFeedItem
        {
            Id = Id,
            Partition = Partition,
            Processor = Processor,
            ProcessorVersion = ProcessorVersion,
            Source = Source,
            Reason = Reason,
            FirstFailure = FirstFailure,
            LastFailure = LastFailure,
            Quarantined = Quarantined,
            Attempts = Attempts,
            Document = document,
            DocumentTruncated = documentTruncated,
            DocumentHash = documentHash,
            DeliveredDocument = deliveredDocument,
            TimeToLive = TimeToLive,
        };
    }

    /// <summary>
    /// Gets whether <paramref name="property"/> of a delivered document is <c>_lsn</c>, the sequence number that the
    /// change feed adds. It is not part of the source document, whose version the ETag identifies.
    /// </summary>
    internal static bool IsSequenceNumber(JsonProperty property)
    {
        // Decoding a name that is not text throws.
        return JsonElementExtensions.IsText(JsonMarshal.GetRawUtf8PropertyName(property))
            && property.NameEquals("_lsn"u8);
    }

    // The lengths keep the hashed text unambiguous. Without them ("ab", "c") and ("a", "bc") would be equal.
    private static string LengthPrefixed(params string[] parts)
    {
        var builder = new StringBuilder(128);

        foreach (var part in parts)
        {
            _ = builder
                .Append(part.Length.ToString(CultureInfo.InvariantCulture))
                .Append(':')
                .Append(part)
                .Append('|');
        }

        return builder.ToString();
    }

    private static string Sanitize(string value)
    {
        return value.AsSpan().IndexOfAny(s_forbiddenIdCharacters) < 0
            ? value
            : string.Concat(value.Split(s_forbiddenIdCharacters, StringSplitOptions.RemoveEmptyEntries));
    }
}
