// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Lists names in a message without letting many names, or long ones, fill it.</summary>
internal static class NameList
{
    private const int MaxShown = 10;

    /// <summary>Quotes the first names and gives the number of the others.</summary>
    /// <param name="names">The names. No more are read than are shown.</param>
    /// <param name="count">The number of names.</param>
    public static string Describe(IEnumerable<string> names, int count)
    {
        var shown = string.Join(", ", names.Take(MaxShown).Select(name => $"'{MessageText.Describe(name)}'"));
        return count > MaxShown ? $"{shown} and {count - MaxShown} more" : shown;
    }
}
