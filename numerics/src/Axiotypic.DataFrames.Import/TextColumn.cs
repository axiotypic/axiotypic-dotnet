// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.DataFrames.Import;

// Turns the text of one field into a value for its column. The CSV and fixed-width readers share these rules.
internal abstract class TextColumn(ColumnBuffer buffer)
{
    internal ColumnBuffer Buffer { get; } = buffer;

    internal static TextColumn Create(IReaderField field, int? ordinal, ImmutableArray<string> tokens, CultureInfo culture,
        int maxFieldLength) => field.Accept(new Binder(ordinal, tokens, culture, maxFieldLength));

    internal static bool IsMissing(ReadOnlySpan<char> text, ImmutableArray<string> tokens)
    {
        foreach (string token in tokens)
        {
            if (text.SequenceEqual(token))
            {
                return true;
            }
        }

        return false;
    }

    internal abstract FrameImportReason? Stage(ReadOnlySpan<char> text, CancellationToken cancellationToken);

    private sealed class Binder(int? ordinal, ImmutableArray<string> tokens, CultureInfo culture, int maxFieldLength)
        : IFieldVisitor<TextColumn>
    {
        public TextColumn Visit<TSource, T>(ImportField<TSource, T> field) where T : IEquatable<T>
        {
            var input = field.CreateInput(maxFieldLength, ordinal);
            // A custom converter sees the original input and decides what the frame keeps.
            return input switch
            {
                FieldInput<string, T> text when !field.HasConversion => Pooled(text, new TextPool().Parse),
                FieldInput<NaValue<string>, T> optional when !field.HasConversion =>
                    Pooled(optional, new TextPool().ParseOptional),
                _ => new Parsed<TSource, T>(input, TextCodecs.Get<TSource>().Parse, tokens, culture),
            };

            TextColumn Pooled<TText>(FieldInput<TText, T> text, Func<ReadOnlySpan<char>, CultureInfo, TText> parse)
            {
                text.Buffer.GrowInBlocks();
                return new Parsed<TText, T>(text, parse, tokens, culture);
            }
        }
    }

    private sealed class Parsed<TSource, T>(FieldInput<TSource, T> input, Func<ReadOnlySpan<char>, CultureInfo, TSource> parse,
        ImmutableArray<string> tokens, CultureInfo culture) : TextColumn(input.Buffer) where T : IEquatable<T>
    {
        internal override FrameImportReason? Stage(ReadOnlySpan<char> text, CancellationToken cancellationToken)
        {
            if (IsMissing(text, tokens))
            {
                return input.Buffer.Missing();
            }

            TSource value;
            try
            {
                value = parse(text, culture);
            }
            catch (FormatException)
            {
                return FrameImportReason.InvalidFormat;
            }
            catch (OverflowException)
            {
                return FrameImportReason.OutOfRange;
            }

            return input.Stage(value, cancellationToken);
        }
    }
}
