// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Content;

/// <summary>
/// Functions that describe values of types that you do not own, or whose content you want to change. This cannot be changed, so
/// each writer can have its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>What goes to a formatter.</b> A formatter gets a value that you give to <see cref="ContentWriter.WriteValue"/>, to a
/// <c>Render</c> method or to <see cref="ContentOptions.GetContent"/>, and one inside an interpolated string or in the cell of a
/// table. It does not get text that you write as it is, with an overload of <c>Write</c> or <c>WriteLine</c> for a string, a
/// <see cref="RichText"/>, a character, an array of characters or a span. It does not get a block from
/// <see cref="ContentWriter.WriteBlock"/> either.
/// </para>
/// <para>
/// <b>Secrets.</b> Do not rely on a formatter to hide a secret, because the same value can also reach the writer as text, inside
/// other content or with a format of its own. Remove the secret before you give the value to a writer.
/// </para>
/// </remarks>
public sealed class ContentFormatters
{
    private readonly ImmutableArray<Formatter> _formatters;

    private ContentFormatters(ImmutableArray<Formatter> formatters) => _formatters = formatters;

    private delegate bool Formatter(object value, ContentOptions options, int index, [NotNullWhen(true)] out RichContent? content);

    /// <summary>No formatters.</summary>
    public static ContentFormatters Empty { get; } = new([]);

    /// <summary>
    /// Makes a set with one more formatter. It comes before the others, also before one for a more specific type.
    /// </summary>
    /// <typeparam name="T">The type to describe. The formatter also gets each value of a type that derives from it.</typeparam>
    /// <param name="format">
    /// Describes a value. Its options do not hold this formatter, so it can call <see cref="ContentOptions.GetContent"/> with the
    /// same value to get the usual content. The formatter then does not apply to another <typeparamref name="T"/> inside that
    /// value.
    /// </param>
    /// <returns>The larger set. This one does not change.</returns>
    /// <remarks>
    /// A format that the caller gives for one value, such as <c>F2</c>, comes before every formatter if the value is an
    /// <see cref="IFormattable"/>, or if an <see cref="ICustomFormatter"/> in the <see cref="ContentOptions.FormatProvider"/> gives
    /// a text for it. Any other value ignores the format, so its formatter still applies.
    /// </remarks>
    public ContentFormatters With<T>(Func<T, ContentOptions, RichContent> format)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(format);
        return new(_formatters.Add(For(format)));
    }

    /// <summary>Makes a set with one more formatter that comes after the others, just before a value describes itself.</summary>
    internal ContentFormatters WithLast<T>(Func<T, ContentOptions, RichContent> format)
        where T : notnull => new(_formatters.Insert(0, For(format)));

    private static Formatter For<T>(Func<T, ContentOptions, RichContent> format)
        where T : notnull
    {
        return TryFormat;

        bool TryFormat(object value, ContentOptions options, int index, [NotNullWhen(true)] out RichContent? content)
        {
            if (value is not T typed)
            {
                content = null;
                return false;
            }

            // Only the matching formatter needs a copy without itself to ask for the usual content.
            var others = options with { Formatters = options.Formatters.Without(index) };
            content = format(typed, others) ?? throw new InvalidOperationException($"The formatter for {typeof(T)} gave no content.");
            return true;
        }
    }

    private ContentFormatters Without(int index) => new(_formatters.RemoveAt(index));

    /// <summary>Asks the formatters for the content, the last one first.</summary>
    internal bool TryFormat(object value, ContentOptions options, [NotNullWhen(true)] out RichContent? content)
    {
        for (var index = _formatters.Length - 1; index >= 0; index--)
        {
            if (_formatters[index](value, options, index, out content))
            {
                return true;
            }
        }

        content = null;
        return false;
    }
}
