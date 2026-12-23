// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

internal static class StringExtensions
{
    /// <summary>
    /// Gets the start of <paramref name="text"/>, up to <paramref name="maxLength"/> characters. It is one shorter
    /// if it would otherwise end in half of a surrogate pair.
    /// </summary>
    public static string Truncate(this string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        return char.IsSurrogatePair(text, maxLength - 1) ? text[..(maxLength - 1)] : text[..maxLength];
    }
}
