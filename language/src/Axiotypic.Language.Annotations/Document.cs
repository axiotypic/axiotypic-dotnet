// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Globalization;
using Axiotypic.Hashing;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A sequence of annotated sentences with an optional identifier and language.
/// </summary>
public record Document : IRepeatableHash64, IJsonOnSerializing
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
    /// The sentences in document order. The document keeps the supplied collection.
    /// </summary>
    /// <remarks>JSON serialization and repeatable hashing throw a <see cref="FormatException"/> if an edit
    /// through <see cref="ICollection{T}"/> adds a null sentence.</remarks>
    [JsonPropertyName("sentences")]
    public required ReadOnlyValueCollection<Sentence> Sentences { get; init => field = NonNullItems.OrEmpty(value); } = [];

    // Edits through ICollection bypass the initializer. Do not write a document that cannot be read back.
#pragma warning disable CA1033 // Only the serializer calls this, so a derived type does not need it.
    void IJsonOnSerializing.OnSerializing()
    {
        foreach (var sentence in Sentences)
        {
            CheckSentence(sentence);
        }
    }
#pragma warning restore CA1033

    private static void CheckSentence(Sentence? sentence)
    {
        if (sentence is null)
        {
            throw new FormatException("A document cannot contain a null sentence.");
        }
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = RepeatableHash64Provider.Default.CombineHashCodes(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Id.AsSpan()),
            Language?.GetRepeatableHashCode() ?? 0u);

        foreach (var sentence in Sentences)
        {
            CheckSentence(sentence);
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, sentence.GetRepeatableHashCode());
        }

        return hash;
    }
}
