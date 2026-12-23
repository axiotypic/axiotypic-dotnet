// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Unicode;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Refuses text that contains half of a surrogate pair. UTF-8 cannot hold it, so JSON would replace it with U+FFFD.
/// </summary>
internal static class SurrogatePairs
{
    public const string ErrorMessage = "The text contains half of a surrogate pair.";

    /// <summary>
    /// Returns <paramref name="text"/> if each surrogate in it belongs to a pair.
    /// </summary>
    /// <exception cref="ArgumentException">The text contains half of a surrogate pair.</exception>
    public static CharSequence ThrowIfIncomplete(
        CharSequence text, [CallerArgumentExpression(nameof(text))] string? paramName = null)
    {
        return Utf16.IsValid(text.Span) ? text : throw new ArgumentException(ErrorMessage, paramName);
    }

    /// <inheritdoc cref="ThrowIfIncomplete(CharSequence, string?)"/>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? ThrowIfIncomplete(
        string? text, [CallerArgumentExpression(nameof(text))] string? paramName = null)
    {
        return Utf16.IsValid(text) ? text : throw new ArgumentException(ErrorMessage, paramName);
    }
}
