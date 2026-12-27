// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="Sentence"/> values to and from a JSON <see cref="string"/>.
/// </summary>
public sealed class SentenceToJsonStringConverter : ValueConverter<Sentence, string>
{
    // Preserve unescaped Unicode and punctuation in stored JSON. This text is not HTML.
    private static readonly SentenceJsonContext s_context = new(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });

    /// <summary>
    /// Gets the default <see cref="SentenceToJsonStringConverter"/> instance.
    /// </summary>
    public static readonly SentenceToJsonStringConverter Default = new();

    /// <summary>
    /// Pass this comparer with <see cref="Default"/> to <c>HasConversion</c> to track changes by value.
    /// </summary>
    public static ValueComparer<Sentence> Comparer { get; } = new(
        (left, right) => object.Equals(left, right),
        value => value.GetHashCode(),
        value => Snapshot(value));

    /// <summary>
    /// Initializes a new instance of the <see cref="SentenceToJsonStringConverter"/> class.
    /// </summary>
    public SentenceToJsonStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Serializes a <see cref="Sentence"/> to a JSON string.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static string ConvertTo(Sentence value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return JsonSerializer.Serialize(value, s_context.Sentence);
    }

    /// <summary>
    /// Deserializes a <see cref="Sentence"/> from a JSON string.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static Sentence ConvertFrom(string value)
    {
        return JsonSerializer.Deserialize(value, s_context.Sentence) ?? throw new JsonException("Expected a sentence.");
    }

    /// <summary>
    /// Copies the sentence and its nested collections for EF Core change tracking.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static Sentence Snapshot(Sentence value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value with
        {
            Comments = new(value.Comments),
            Tokens = new(value.Tokens.Select(SnapshotToken))
        };
    }

    private static Token SnapshotToken(Token token)
    {
        return token with
        {
            Attributes = ReadOnlyAttributeValueCollectionToStringConverter.Snapshot(token.Attributes),
            Words = new(token.Words.Select(SnapshotWord))
        };
    }

    private static Word SnapshotWord(Word word)
    {
        return word with
        {
            Attributes = ReadOnlyAttributeValueCollectionToStringConverter.Snapshot(word.Attributes),
            Features = ReadOnlyWordFeatureValueCollectionToStringConverter.Snapshot(word.Features)
        };
    }
}
