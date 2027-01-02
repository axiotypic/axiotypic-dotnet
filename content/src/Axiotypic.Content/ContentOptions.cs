// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>How to turn values into content: the culture, the limits, and formatters for some types.</summary>
public sealed record ContentOptions
{
    /// <summary>The invariant culture, no formatters, 20 rows, 100 columns and 6 digits.</summary>
    public static ContentOptions Default { get; } = new();

    /// <summary>
    /// The culture for numbers and dates. The default is the invariant culture. A provider that lacks one kind of format, such as
    /// a <see cref="NumberFormatInfo"/>, uses the invariant one for that kind and never the culture of the machine.
    /// </summary>
    /// <remarks>
    /// <para>
    /// If the provider gives an <see cref="ICustomFormatter"/>, it can replace the text of any value, as in
    /// <see cref="string.Format(IFormatProvider, string, object)"/>. A value with a format goes to it first. A value without one goes
    /// to it only if none of the <see cref="Formatters"/> fits and the value does not describe itself. If it gives
    /// <see langword="null"/>, the value has its usual text.
    /// </para>
    /// <para>
    /// It never gets a <see langword="null"/>, or text that the caller gives to <see cref="ContentWriter.Write(string)"/>. A writer
    /// escapes what it returns, as any other string. A table says nothing about digits that it leaves out.
    /// </para>
    /// </remarks>
    public IFormatProvider FormatProvider
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = CultureInfo.InvariantCulture;

    /// <summary>
    /// The formatters to ask before a value describes itself. They are not asked for an <see cref="IFormattable"/> value, such as a
    /// number or a date, that has a format of its own in an interpolated string or from <see cref="ContentColumn{TRow}.Format"/>, or
    /// for a value whose format an <see cref="ICustomFormatter"/> uses.
    /// </summary>
    public ContentFormatters Formatters
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = ContentFormatters.Empty;

    /// <summary>
    /// The most rows to show of a value that can have any number, such as a data frame. The default is 20, and
    /// <see langword="null"/> removes the limit. It does not apply to a table that a caller builds.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is less than 1.</exception>
    public int? MaxRows
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
        }
    } = 20;

    /// <summary>
    /// The most columns to show of a table that has <see cref="TableBlock.CanDropColumns"/>, such as that of a data frame. The
    /// writer leaves out the others from the middle and says how many. The default is 100, and <see langword="null"/> removes the
    /// limit. It does not apply to any other table.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is less than 1.</exception>
    public int? MaxColumns
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
        }
    } = 100;

    /// <summary>
    /// The target number of significant digits for a <see cref="double"/>, <see cref="float"/> or <see cref="Half"/> in a table
    /// if its column has no format. Below 1E+15 in magnitude, rounding stops at whole numbers. If rounding would give infinity,
    /// the number keeps its digits. The table has a note if rounding changed a number. The default is 6, and
    /// <see langword="null"/> removes the limit. A number inside a sentence keeps its digits, because a sentence has no place for
    /// the note.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is less than 1.</exception>
    public int? MaxDigits
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
        }
    } = 6;

    /// <summary>
    /// Copies these options without a limit on rows, columns or digits, for a complete report in place of a preview. The copy has
    /// the same <see cref="FormatProvider"/> and <see cref="Formatters"/>, and these options do not change.
    /// </summary>
    /// <returns>
    /// Options whose <see cref="MaxRows"/>, <see cref="MaxColumns"/> and <see cref="MaxDigits"/> are <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// Give the options to the writer together with the original value, such as a data frame. They cannot bring back rows or digits
    /// that a <see cref="RichContent"/> already lacks. The format of a column still decides its digits, and
    /// <see cref="ConsoleContentWriter"/> still fits a table to the width of a terminal.
    /// </remarks>
    public ContentOptions WithoutLimits() => this with { MaxRows = null, MaxColumns = null, MaxDigits = null };

#pragma warning disable CA1822 // A caller reads the culture of these options, so the calls belong to an instance.
    /// <summary>Makes plain text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text.</returns>
    public RichText Text(string text) => text;

    /// <summary>Makes text from an interpolated string, with its values in the culture of these options.</summary>
    /// <param name="text">The interpolated string. A <see cref="RichText"/> in it keeps its style.</param>
    /// <returns>The text.</returns>
    /// <remarks>
    /// <para>
    /// Use this where a method takes any value, such as <see cref="HtmlContentWriter.Render"/>, and pass the result as it is.
    /// Where a method needs a string, such as the heading of a <see cref="ContentColumn{TRow}"/>, add <c>.ToString()</c>. That
    /// keeps the culture of the numbers but drops styles and links.
    /// </para>
    /// <para>
    /// C# makes <c>$"..." + "..."</c> and <c>known ? $"..." : "..."</c> into a plain string first, and this method then cannot
    /// bring back the styles or the culture. So call it for each interpolated string. <see cref="Format"/> refuses such a string
    /// when you build the program.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    public RichText Text([InterpolatedStringHandlerArgument("")] OptionsTextHandler text) => text.ToText();
#pragma warning restore CA1822

    /// <summary>Does the same as <see cref="Text(OptionsTextHandler)"/> for F#, which has no interpolated string handlers.</summary>
    /// <param name="text">The interpolated string. A <see cref="RichText"/> in it keeps its style.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    /// <remarks>
    /// <para>
    /// Use this where a method takes any value, such as <see cref="HtmlContentWriter.Render"/>, and pass the result as it is.
    /// Where a method needs a string, such as the heading of a <see cref="ContentColumn{TRow}"/>, add <c>.ToString()</c>. That
    /// keeps the culture of the numbers but drops styles and links.
    /// </para>
    /// <para>
    /// A writer has <see cref="ContentWriter.WriteFormat"/>, <see cref="ContentWriter.WriteLineFormat"/> and
    /// <see cref="ContentWriter.WriteHeadingFormat"/>, which do the same with its own options.
    /// </para>
    /// </remarks>
    /// <exception cref="FormatException">The format of the string is not valid. A compiler never makes such a string.</exception>
    public RichText Format(FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ToText(text, nameof(text));
    }

    /// <summary>
    /// Finds the content of a value. It asks the <see cref="Formatters"/> first, the last one added before the others. Then it
    /// takes content, a block or an <see cref="IContentSource"/>, then the text from an <see cref="ICustomFormatter"/> in the
    /// <see cref="FormatProvider"/>, then text, a number or a date, and then <see cref="object.ToString"/>. It never lists
    /// the properties of a type that it does not know.
    /// </summary>
    /// <param name="value">The value. A <see langword="null"/> has no content.</param>
    /// <returns>The content.</returns>
    /// <remarks>
    /// The text of a <see cref="FormattableString"/> keeps the styles and links in it, as in <see cref="Format"/>. A line break in
    /// its own part starts a line of the paragraph. One inside a value does not.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value is a <see cref="FormattableString"/>, and the content of a value in it does not fit on one line of a paragraph.
    /// </exception>
    /// <exception cref="FormatException">The value is a <see cref="FormattableString"/> with an invalid format.</exception>
    public RichContent GetContent(object? value) =>
        value is { } && TryDescribe(value, out var content) ? content : GetText(value);

    /// <summary>
    /// Finds the content of a value for its owner, which describes it in its own way if no formatter does. A formatter that asks
    /// for the usual content of the value gets the owner's description too. Another value of the type describes itself.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="usual">Describes the value in place of the value itself.</param>
    /// <returns>The content.</returns>
    internal RichContent GetContent<T>(T value, Func<ContentOptions, RichContent> usual)
        where T : class
    {
        var formatters = Formatters.WithLast<T>((other, inner) =>
            ReferenceEquals(other, value) ? usual(inner) : inner.GetContent(other));
        return (this with { Formatters = formatters }).GetContent(value);
    }

    /// <summary>The content of a value that is only text. A string has a line for each of its own, and none is lost.</summary>
    internal RichContent GetText(object? value)
    {
        if (value is null)
        {
            return RichContent.Empty;
        }

        if (value is RichText styled)
        {
            return RichContent.Create(new ParagraphBlock(styled));
        }

        var custom = ValueText.Custom(value, null, FormatProvider);
        if (custom is null && value is FormattableString composite)
        {
            return RichContent.Create(new ParagraphBlock(Lines(CompositeText.Parse(composite, this, nameof(value)))));
        }

        var line = custom ?? ValueText.Usual(value, null, FormatProvider);
        var text = line.ToString();
        if (value is string)
        {
            return RichContent.Create(new ParagraphBlock([.. LineBreaks.Split(text).Select(RichText.FromString)]));
        }

        // Several lines are probably columns or a list, so keep them in place.
        var trimmed = LineBreaks.TrimLast(text);
        return RichContent.Create(trimmed.Contains('\n', StringComparison.Ordinal) ? new CodeBlock(trimmed)
            : new ParagraphBlock(trimmed.Length == text.Length ? line : trimmed));
    }

    /// <summary>Finds the content of a value that is more than text: from a formatter, or because the value is content.</summary>
    internal bool TryDescribe(object value, out RichContent content)
    {
        if (Formatters.TryFormat(value, this, out var formatted))
        {
            content = formatted;
            return true;
        }

        content = value switch
        {
            RichContent own => own,
            Block block => RichContent.Create(block),
            IContentSource source => source.ToContent(this)
                ?? throw new InvalidOperationException($"{value.GetType()} gave no content."),
            _ => RichContent.Empty,
        };
        return value is RichContent or Block or IContentSource;
    }

    /// <summary>A value inside a line of text, with spaces if it is shorter than the width that the caller gave.</summary>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The width. A negative one puts the spaces after the value.</param>
    /// <param name="format">The format of a number or a date.</param>
    /// <param name="name">The public parameter that the value came in, for an error.</param>
    internal RichText InLine(object? value, int alignment, string? format, string name)
    {
        var text = InLine(value, format, name);
        if (alignment is 0)
        {
            return text;
        }

        // The width comes from the caller's own string, and .NET sets no limit on it either.
        var spaces = new string(' ', (int)Math.Max(0, Math.Abs((long)alignment) - text.Runs.Sum(run => run.Text.Length)));
        return alignment > 0 ? spaces + text : text + spaces;
    }

    /// <summary>A value in a cell. A floating-point number without a format follows <see cref="MaxDigits"/>.</summary>
    /// <param name="value">The value.</param>
    /// <param name="format">The format of a number or a date.</param>
    /// <param name="showsTime">Whether a date shows its time even at midnight.</param>
    /// <param name="name">The public parameter that the value came in, for an error.</param>
    /// <param name="lostDigits">Whether rounding changed the number.</param>
    internal RichText Cell(object? value, string? format, bool showsTime, string name, out bool lostDigits)
    {
        lostDigits = false;
        if (value is not (double or float or Half or DateTime) || !string.IsNullOrEmpty(format))
        {
            return InLine(value, format, name);
        }

        return TryDescribe(value, out var content) ? Line(value, content, name)
            // The table did not round a custom text, so it says nothing about it.
            : ValueText.Custom(value, null, FormatProvider)
                ?? ValueText.Mark(value, value is DateTime date
                    ? ValueText.Date(date, FormatProvider, showsTime)
                    : ValueText.Rounded(value, MaxDigits, FormatProvider, out lostDigits));
    }

    private RichText InLine(object? value, string? format, string name)
    {
        if (value is null)
        {
            return RichText.Empty;
        }

        // The format is the caller's choice for this one value, so what can use it comes before a formatter for the type. A custom
        // formatter can use one for any value, but content has no text for it to replace.
        var hasFormat = !string.IsNullOrEmpty(format);
        if (hasFormat && value is IFormattable or not (RichText or RichContent or Block or IContentSource))
        {
            var custom = ValueText.Custom(value, format, FormatProvider);
            if (custom is not null || value is IFormattable)
            {
                return custom ?? Usual(value, format, name);
            }
        }

        return TryDescribe(value, out var content) ? Line(value, content, name)
            : value as RichText
                // It is asked once for each value.
                ?? (hasFormat ? null : ValueText.Custom(value, null, FormatProvider))
                ?? Usual(value, format, name);
    }

    /// <summary>The text of a value in a line, which .NET would give without the styles of a <see cref="FormattableString"/>.</summary>
    private RichText Usual(object value, string? format, string name) =>
        value is FormattableString text ? ToText(text, name) : ValueText.Usual(value, format, FormatProvider);

    private RichText ToText(FormattableString text, string name) =>
        RichText.Join(CompositeText.Parse(text, this, name).SelectMany(part => part.Text.Runs));

    /// <summary>The lines of a text. Only a line break in the caller's own part starts one.</summary>
    private static ImmutableArray<RichText> Lines(List<LinePart> parts)
    {
        var lines = ImmutableArray.CreateBuilder<RichText>();
        var line = new List<TextRun>();
        foreach (var part in parts)
        {
            if (!part.IsLiteral)
            {
                line.AddRange(part.Text.Runs);
                continue;
            }

            var isFirst = true;
            foreach (var text in LineBreaks.Split(part.Text.ToString()))
            {
                if (!isFirst)
                {
                    lines.Add(RichText.Join(line));
                    line.Clear();
                }

                line.Add(new TextRun(text));
                isFirst = false;
            }
        }

        lines.Add(RichText.Join(line));
        return lines.ToImmutable();
    }

    private static RichText Line(object value, RichContent content, string name) => content.Blocks switch
    {
        [] => RichText.Empty,
        [ParagraphBlock { Lines: [var line] }] => line,
        _ => throw new ArgumentException(
            $"The content of {value.GetType()} does not fit in a line of text. Call Write with the value instead.", name),
    };
}
