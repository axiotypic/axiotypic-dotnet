// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Serialization;

/// <summary>The fixed words that start the messages of errors about saved files, and the exceptions that carry them.</summary>
/// <remarks>A message gives a place in the file. It never quotes a key or a value, which can be personal data.</remarks>
internal static class SavedFileError
{
    public const string Damaged = nameof(Damaged);
    public const string DimensionMismatch = nameof(DimensionMismatch);
    public const string InvalidJson = nameof(InvalidJson);
    public const string InvalidLayout = nameof(InvalidLayout);
    public const string InvalidReference = nameof(InvalidReference);
    public const string InvalidText = nameof(InvalidText);
    public const string InvalidValue = nameof(InvalidValue);
    public const string LimitExceeded = nameof(LimitExceeded);
    public const string MissingField = nameof(MissingField);
    public const string RepeatedField = nameof(RepeatedField);
    public const string RepeatedKey = nameof(RepeatedKey);
    public const string TrailingData = nameof(TrailingData);
    public const string Truncated = nameof(Truncated);
    public const string UnknownField = nameof(UnknownField);
    public const string UnknownFormat = nameof(UnknownFormat);
    public const string UnknownStep = nameof(UnknownStep);
    public const string UnknownType = nameof(UnknownType);
    public const string UnknownVersion = nameof(UnknownVersion);
    public const string UnsupportedComparer = nameof(UnsupportedComparer);
    public const string UnsupportedContent = nameof(UnsupportedContent);

    /// <summary>Creates the exception for a bad file.</summary>
    public static FormatException Load(string word, string message) => new($"{word}. {message}");

    /// <summary>Creates the exception for an object that cannot be saved.</summary>
    public static NotSupportedException Save(string word, string message) => new($"{word}. {message}");
}
