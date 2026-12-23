// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Globalization;
using Axiotypic.Hashing;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A linguistically-annotated text, composed of one or more
/// <see cref="Sentence"/>s and optionally tagged with an identifier and a
/// language.
/// </summary>
public record Document : IRepeatableHash64
{
    /// <summary>
    /// The optional identifier of the document.
    /// </summary>
    /// <exception cref="ArgumentException">The identifier contains half of a surrogate pair.</exception>
    [JsonPropertyName("doc_id")]
    public string? Id { get; init => field = SurrogatePairs.ThrowIfIncomplete(value); }

    /// <summary>
    /// The optional language of the document.
    /// </summary>
    [JsonPropertyName("language")]
    public LanguageTag? Language { get; init; }

    /// <summary>
    /// The sentences that make up the document.
    /// </summary>
    [JsonPropertyName("sentences")]
    public required ReadOnlyValueCollection<Sentence> Sentences { get; init => field = NonNullItems.OrEmpty(value); } = [];

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = RepeatableHash64Provider.Default.CombineHashCodes(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Id.AsSpan()),
            Language?.GetRepeatableHashCode() ?? 0u);

        foreach (var sentence in Sentences)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, sentence.GetRepeatableHashCode());
        }

        return hash;
    }
}
