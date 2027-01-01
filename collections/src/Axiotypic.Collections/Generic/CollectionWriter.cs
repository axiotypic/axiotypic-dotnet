// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Formats items or key/value pairs for display. By default, it uses the current culture, nulls produce empty text, and
/// quotes and control characters pass through unchanged. <see cref="CollectionOutputOptions"/> can change each of these.
/// </summary>
/// <remarks>
/// Use a serializer to exchange data. Escape untrusted text before logging it, for example with
/// <see cref="CollectionOutputOptions.EscapeText"/>.
/// <para>
/// Formatting throws <see cref="InsufficientExecutionStackException"/> if nested calls exhaust the available
/// stack space. This can happen when a collection includes itself.
/// </para>
/// </remarks>
public static class CollectionWriter
{
    private const int StackBufferLength = 1024;

    // Collections that hold their items, so that reading the count evaluates nothing. Leave out a type that wraps a
    // collection from the caller, such as Set<T>, because the count of that collection can evaluate its items.
    private static readonly HashSet<Type> s_countedTypes =
    [
        typeof(List<>), typeof(LinkedList<>), typeof(Queue<>), typeof(Stack<>), typeof(HashSet<>), typeof(SortedSet<>),
        typeof(Dictionary<,>), typeof(OrderedDictionary<,>), typeof(SortedDictionary<,>), typeof(SortedList<,>),
        typeof(ListCollection<>), typeof(ReadOnlyListCollection<>), typeof(ValueCollection<>), typeof(ReadOnlyValueCollection<>),
        typeof(ValueSet<>), typeof(ReadOnlyValueSet<>), typeof(ValueDictionary<,>), typeof(ReadOnlyValueDictionary<,>),
        typeof(ReadOnlySortedValueDictionary<,>),
    ];

    /// <summary>
    /// Renders the elements of <paramref name="collection"/> as a bracketed comma-separated string using <see cref="CollectionOutputOptions.Default"/>.
    /// </summary>
    public static string WriteToString<T>(IEnumerable<T> collection)
    {
        return WriteToString(collection, CollectionOutputOptions.Default);
    }

    /// <summary>
    /// Renders the elements of <paramref name="collection"/> as a bracketed comma-separated string using the specified options.
    /// </summary>
    public static string WriteToString<T>(IEnumerable<T> collection, CollectionOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(options);
        return Write(collection, options, new ValueWriter<T>(options));
    }

    /// <summary>
    /// Renders the entries of <paramref name="collection"/> as a bracketed comma-separated key:value string using <see cref="CollectionOutputOptions.Default"/>.
    /// </summary>
    public static string WriteToString<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> collection)
    {
        return WriteToString(collection, CollectionOutputOptions.Default);
    }

    /// <summary>
    /// Renders the entries of <paramref name="collection"/> as a bracketed comma-separated key:value string using the specified options.
    /// </summary>
    public static string WriteToString<TKey, TValue>(
        IEnumerable<KeyValuePair<TKey, TValue>> collection,
        CollectionOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(options);
        return Write(collection, options, new EntryWriter<TKey, TValue>(options));
    }

    // The item writers are structs so that the JIT compiles a separate copy of this method for each and can inline them.
    private static string Write<T, TItemWriter>(IEnumerable<T> collection, CollectionOutputOptions options, TItemWriter itemWriter)
        where TItemWriter : struct, IItemWriter<T>
    {
        var maximumCount = options.MaximumCount;
        if (maximumCount == 0)
        {
            return options.ShowTruncation ? $"[{TruncationMarker(collection, 0)}]" : "[]";
        }

        // Each nested collection takes another buffer from the stack, and an overflow would end the process.
        RuntimeHelpers.EnsureSufficientExecutionStack();

        var initialCapacity = options.InitialOutputCapacity;
        var output = initialCapacity > StackBufferLength
            ? new DefaultInterpolatedStringHandler(initialCapacity, 0, options.FormatProvider)
            : new DefaultInterpolatedStringHandler(0, 0, options.FormatProvider, stackalloc char[StackBufferLength]);

        try
        {
            output.AppendLiteral("[");

            var count = 0;

            foreach (var item in collection)
            {
                if (count > 0)
                {
                    output.AppendLiteral(",");
                }

                itemWriter.Write(ref output, item);
                count++;

                if (count >= maximumCount)
                {
                    if (options.ShowTruncation && TruncationMarker(collection, count) is { Length: > 0 } marker)
                    {
                        output.AppendLiteral(",");
                        output.AppendLiteral(marker);
                    }

                    break;
                }
            }

            output.AppendLiteral("]");

            return output.ToStringAndClear();
        }
        finally
        {
            // Return a rented buffer if enumeration or formatting threw. ToStringAndClear already did so on success.
            output.Clear();
        }
    }

    private static string TruncationMarker<T>(IEnumerable<T> collection, int written)
    {
        return StoredCount(collection) is not { } count ? "... (limit reached)"
            : count > written ? string.Create(CultureInfo.InvariantCulture, $"... ({count - written} more)")
            : "";
    }

    // The count, if reading it cannot evaluate an item, which could block, throw or have an effect. The Count of a lazy
    // collection, such as MatchCollection, can evaluate every item, and so can TryGetNonEnumeratedCount. The type must
    // match exactly, because a derived class can implement the interface again.
    private static int? StoredCount<T>(IEnumerable<T> collection)
    {
        if (collection is Array array)
        {
            return array.Length;
        }

        var type = collection.GetType();
        return !type.IsGenericType || !s_countedTypes.Contains(type.GetGenericTypeDefinition()) ? null
            : collection is IReadOnlyCollection<T> readOnly ? readOnly.Count
            : collection is ICollection<T> mutable ? mutable.Count
            : null;
    }

    private static void AppendEscaped(ref DefaultInterpolatedStringHandler output, string text)
    {
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsSurrogatePair(text, index))
            {
                index++;
                continue;
            }

            if (!NeedsEscape(character))
            {
                continue;
            }

            output.AppendFormatted(text.AsSpan(start, index - start));
            output.AppendLiteral(character switch
            {
                '"' => "\\\"",
                '\\' => @"\\",
                '\n' => @"\n",
                '\r' => @"\r",
                '\t' => @"\t",
                _ => string.Create(CultureInfo.InvariantCulture, $@"\u{(int)character:X4}"),
            });
            start = index + 1;
        }

        output.AppendFormatted(text.AsSpan(start));
    }

    // The direction characters can show text in another order than it has. The caller has skipped surrogate pairs.
    private static bool NeedsEscape(char character)
    {
        return character is '"' or '\\' or '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F'
            or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')
            || char.IsControl(character) || char.IsSurrogate(character);
    }

    private interface IItemWriter<T>
    {
        void Write(ref DefaultInterpolatedStringHandler output, T item);
    }

    private readonly struct ValueWriter<T> : IItemWriter<T>
    {
        private readonly bool _quote;
        private readonly bool _escape;

        // Null unless an option changes more than the quotes, so that the default output pays for only one check.
        private readonly CollectionOutputOptions? _options;

        public ValueWriter(CollectionOutputOptions options)
        {
            var isNumeric = IsNumericType(typeof(T), options.RecognizeAllNumericTypes);
            _quote = options.QuoteNonNumericValues && !isNumeric;
            _escape = options.EscapeText && !isNumeric;
            _options = _escape || options.NullText is not null ? options : null;
        }

        public void Write(ref DefaultInterpolatedStringHandler output, T item)
        {
            if (_options is not null)
            {
                WriteWithOptions(ref output, item, _options, _quote, _escape);
                return;
            }

            if (_quote)
            {
                output.AppendLiteral("\"");
            }

            output.AppendFormatted(item);

            if (_quote)
            {
                output.AppendLiteral("\"");
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteWithOptions<T>(
        ref DefaultInterpolatedStringHandler output,
        T item,
        CollectionOutputOptions options,
        bool quote,
        bool escape)
    {
        if (item is null && options.NullText is { } nullText)
        {
            output.AppendLiteral(nullText);
            return;
        }

        if (quote)
        {
            output.AppendLiteral("\"");
        }

        if (escape)
        {
            AppendEscaped(ref output, string.Create(options.FormatProvider, $"{item}"));
        }
        else
        {
            output.AppendFormatted(item);
        }

        if (quote)
        {
            output.AppendLiteral("\"");
        }
    }

    private readonly struct EntryWriter<TKey, TValue>(CollectionOutputOptions options) : IItemWriter<KeyValuePair<TKey, TValue>>
    {
        private readonly ValueWriter<TKey> _key = new(options);
        private readonly ValueWriter<TValue> _value = new(options);

        public void Write(ref DefaultInterpolatedStringHandler output, KeyValuePair<TKey, TValue> item)
        {
            _key.Write(ref output, item.Key);
            output.AppendLiteral(":");
            _value.Write(ref output, item.Value);
        }
    }

    // The numeric primitives and decimal, or every number type in .NET and its nullable form.
    private static bool IsNumericType(Type type, bool recognizeAll)
    {
        if (recognizeAll)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
        }

        if (type.IsEnum)
        {
            return false;
        }

        return Type.GetTypeCode(type) switch
        {
            TypeCode.Byte or TypeCode.SByte
                or TypeCode.UInt16 or TypeCode.Int16
                or TypeCode.UInt32 or TypeCode.Int32
                or TypeCode.UInt64 or TypeCode.Int64
                or TypeCode.Single or TypeCode.Double or TypeCode.Decimal => true,
            _ => recognizeAll && IsOtherNumericType(type),
        };
    }

    // A list, because char also implements INumber<T> and a search for the interface would need reflection.
    private static bool IsOtherNumericType(Type type)
    {
        return type == typeof(nint) || type == typeof(nuint)
            || type == typeof(Int128) || type == typeof(UInt128) || type == typeof(BigInteger)
            || type == typeof(Half) || type == typeof(BFloat16) || type == typeof(NFloat)
            || type == typeof(Decimal32) || type == typeof(Decimal64) || type == typeof(Decimal128)
            || type == typeof(Complex) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Complex<>));
    }
}
