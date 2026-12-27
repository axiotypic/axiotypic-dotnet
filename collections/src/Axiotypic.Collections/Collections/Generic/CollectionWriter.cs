// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Formats items or key/value pairs for display using the current culture. Nulls produce empty text.
/// Quotes and control characters pass through unchanged. Escape untrusted text before logging it.
/// </summary>
/// <remarks>
/// Formatting throws <see cref="InsufficientExecutionStackException"/> if nested calls exhaust the available
/// stack space. This can happen when a collection includes itself.
/// </remarks>
public static class CollectionWriter
{
    private const int StackBufferLength = 1024;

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
        return Write(collection, options.MaximumCount, options.InitialOutputCapacity, new ValueWriter<T>(options));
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
        return Write(collection, options.MaximumCount, options.InitialOutputCapacity, new EntryWriter<TKey, TValue>(options));
    }

    // The item writers are structs so that the JIT compiles a separate copy of this method for each and can inline them.
    private static string Write<T, TItemWriter>(IEnumerable<T> collection, int maximumCount, int initialCapacity, TItemWriter itemWriter)
        where TItemWriter : struct, IItemWriter<T>
    {
        if (maximumCount == 0)
        {
            return "[]";
        }

        // Each nested collection takes another buffer from the stack, and an overflow would end the process.
        RuntimeHelpers.EnsureSufficientExecutionStack();

        var output = initialCapacity > StackBufferLength
            ? new DefaultInterpolatedStringHandler(initialCapacity, 0)
            : new DefaultInterpolatedStringHandler(0, 0, null, stackalloc char[StackBufferLength]);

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

    private interface IItemWriter<T>
    {
        void Write(ref DefaultInterpolatedStringHandler output, T item);
    }

    private readonly struct ValueWriter<T>(CollectionOutputOptions options) : IItemWriter<T>
    {
        private readonly bool _quote = options.QuoteNonNumericValues && !IsNumericType(typeof(T));

        public void Write(ref DefaultInterpolatedStringHandler output, T item)
        {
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

    // The numeric primitives and decimal.
    private static bool IsNumericType(Type type)
    {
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
            _ => false,
        };
    }
}
