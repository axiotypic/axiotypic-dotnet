// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Axiotypic.Numerics;

/// <summary>
/// Checks the elements of a categorical series. An element must be a category or missing: a missing
/// value says that no category was observed, so a series can hold one whether or not the set lists it.
/// </summary>
internal static class CategoryValidation
{
    public static void ThrowIfNotCategory<T>(ReadOnlySpan<T> values, IReadOnlySet<T> categories)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(categories);

        // With several values for each category, a copy that uses the default hash soon saves more time than it takes.
        var comparers = CategorySet.GetComparers(categories);
        if (values.Length / 4 > categories.Count && comparers.GetTableEquality(categories.Count) != comparers.Equality)
        {
            categories = new HashSet<T>(categories);
        }

        foreach (var value in values)
        {
            ThrowIfNotCategory(value, categories);
        }
    }

    public static void ThrowIfNotCategory<T>(T value, IReadOnlySet<T> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        // A comparer for observed categories need not handle missing values.
        if (!MissingValue<T>.Is(value) && !categories.Contains(value))
        {
            ThrowNotCategory(value);
        }
    }

    [DoesNotReturn]
    public static void ThrowNotCategory<T>(T value)
    {
        NumericsArgumentException.Throw($"Value {(value is null ? "null" : Describe($"{value}"))} is not in the set.");
    }

    // The value may come from a document. Do not let it add lines or long text to a log.
    private static string Describe(string value)
    {
        const int MaxLength = 64;
        var text = new StringBuilder();

        foreach (var c in value.AsSpan(0, Math.Min(value.Length, MaxLength)))
        {
            _ = char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                ? text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}")
                : text.Append(c);
        }

        return value.Length > MaxLength ? $"{text}..." : text.ToString();
    }
}
