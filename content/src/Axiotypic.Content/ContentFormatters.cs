// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Content;

/// <summary>
/// Functions that describe values of types that you do not own, or whose content you want to change. This cannot be changed, so
/// each writer can have its own.
/// </summary>
public sealed class ContentFormatters
{
    private readonly ImmutableArray<Formatter> _formatters;

    private ContentFormatters(ImmutableArray<Formatter> formatters) => _formatters = formatters;

    private delegate bool Formatter(object value, ContentOptions options, [NotNullWhen(true)] out RichContent? content);

    /// <summary>No formatters.</summary>
    public static ContentFormatters Empty { get; } = new([]);

    /// <summary>Makes a set with one more formatter. It comes before the others.</summary>
    /// <typeparam name="T">The type to describe. The formatter also gets each value of a type that derives from it.</typeparam>
    /// <param name="format">
    /// Describes a value. Its options do not hold this formatter, so it can call <see cref="ContentOptions.GetContent"/> with the
    /// same value to get the usual content. The formatter then does not apply to another <typeparamref name="T"/> inside that
    /// value.
    /// </param>
    /// <returns>The larger set. This one does not change.</returns>
    public ContentFormatters With<T>(Func<T, ContentOptions, RichContent> format)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(format);
        return new(_formatters.Add(TryFormat));

        bool TryFormat(object value, ContentOptions options, [NotNullWhen(true)] out RichContent? content)
        {
            content = value is not T typed ? null
                : format(typed, options) ?? throw new InvalidOperationException($"The formatter for {typeof(T)} gave no content.");
            return content is not null;
        }
    }

    /// <summary>Asks the formatters for the content, the last one first.</summary>
    internal bool TryFormat(object value, ContentOptions options, [NotNullWhen(true)] out RichContent? content)
    {
        for (var index = _formatters.Length - 1; index >= 0; index--)
        {
            // Without this, a formatter that asks for the usual content of its value would never end.
            var others = options with { Formatters = new ContentFormatters(_formatters.RemoveAt(index)) };
            if (_formatters[index](value, others, out content))
            {
                return true;
            }
        }

        content = null;
        return false;
    }
}
