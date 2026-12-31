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

    private string? _documentHash;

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
    /// Gets the SHA-256 hash of the raw source JSON in lowercase hexadecimal, which is present even when
    /// <see cref="Document"/> is not.
    /// </summary>
    /// <remarks>
    /// It shows whether a record with the same id holds the same source document. It leaves out <c>_lsn</c>, which
    /// the change feed adds to the document. Use <see cref="ComputeDocumentHash"/> to set it. If it is
    /// <see langword="null"/> and the record has a document, <see cref="CosmosChangeFeedQuarantineStore"/> computes it.
    /// </remarks>
    [JsonPropertyName("document_sha256")]
    public string? DocumentHash
    {
        get => _documentHash;
        init => _documentHash = value;
    }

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
    /// <param name="processorName">The processor name.</param>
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
    /// Computes the <see cref="DocumentHash"/> of a source document.
    /// </summary>
    /// <remarks>
    /// It hashes the text of the document as it would be without its <c>_lsn</c> property. White space, escapes and
    /// the order of the properties change the hash, so use the document as the feed delivered it.
    /// </remarks>
    /// <param name="document">The source document as the feed delivered it. One with no value has the hash of an
    /// empty text.</param>
    /// <returns>The SHA-256 hash in lowercase hexadecimal.</returns>
    /// <exception cref="ObjectDisposedException">The <see cref="JsonDocument"/> of <paramref name="document"/> was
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
    /// Copies the record with another hash.
    /// </summary>
    internal QuarantinedChangeFeedItem WithDocumentHash(string documentHash)
    {
        var copy = (QuarantinedChangeFeedItem)MemberwiseClone();
        copy._documentHash = documentHash;
        return copy;
    }

    /// <summary>
    /// Gets whether <paramref name="property"/> of a delivered document is <c>_lsn</c>, the sequence number that the
    /// change feed adds. It is not part of the source document, whose version the ETag identifies.
    /// </summary>
    internal static bool IsSequenceNumber(JsonProperty property)
    {
        // Compared without decoding it, which can throw.
        return JsonMarshal.GetRawUtf8PropertyName(property).SequenceEqual("_lsn"u8);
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
