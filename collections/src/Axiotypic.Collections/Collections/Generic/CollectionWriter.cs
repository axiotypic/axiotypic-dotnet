// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Formats collections and key/value sequences for display. Values use the current culture,
/// and quotes and control characters are not escaped. Use a JSON serializer for interchange.
/// </summary>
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

        var max = options.MaximumCount;

        if (max == 0)
        {
            return "[]";
        }

        var quote = options.QuoteNonNumericValues && !IsNumericType(typeof(T));

        var sb = options.InitialOutputCapacity > StackBufferLength
            ? new DefaultInterpolatedStringHandler(options.InitialOutputCapacity, 0)
            : new DefaultInterpolatedStringHandler(0, 0, null, stackalloc char[StackBufferLength]);

        try
        {
            sb.AppendLiteral("[");

            var count = 0;

            foreach (var item in collection)
            {
                if (count > 0)
                {
                    sb.AppendLiteral(",");
                }

                if (quote)
                {
                    sb.AppendLiteral("\"");
                }

                sb.AppendFormatted(item);

                if (quote)
                {
                    sb.AppendLiteral("\"");
                }

                count++;

                if (count >= max)
                {
                    break;
                }
            }

            sb.AppendLiteral("]");

            return sb.ToStringAndClear();
        }
        finally
        {
            // Returns a rented buffer if enumeration or formatting threw; a no-op after ToStringAndClear.
            sb.Clear();
        }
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

        var max = options.MaximumCount;

        if (max == 0)
        {
            return "[]";
        }

        var quoteKeys = options.QuoteNonNumericValues && !IsNumericType(typeof(TKey));
        var quoteValues = options.QuoteNonNumericValues && !IsNumericType(typeof(TValue));

        var sb = options.InitialOutputCapacity > StackBufferLength
            ? new DefaultInterpolatedStringHandler(options.InitialOutputCapacity, 0)
            : new DefaultInterpolatedStringHandler(0, 0, null, stackalloc char[StackBufferLength]);

        try
        {
            sb.AppendLiteral("[");

            var count = 0;

            foreach (var kvp in collection)
            {
                if (count > 0)
                {
                    sb.AppendLiteral(",");
                }

                if (quoteKeys)
                {
                    sb.AppendLiteral("\"");
                }

                sb.AppendFormatted(kvp.Key);

                if (quoteKeys)
                {
                    sb.AppendLiteral("\"");
                }

                sb.AppendLiteral(":");

                if (quoteValues)
                {
                    sb.AppendLiteral("\"");
                }

                sb.AppendFormatted(kvp.Value);

                if (quoteValues)
                {
                    sb.AppendLiteral("\"");
                }

                count++;

                if (count >= max)
                {
                    break;
                }
            }

            sb.AppendLiteral("]");

            return sb.ToStringAndClear();
        }
        finally
        {
            // Returns a rented buffer if enumeration or formatting threw; a no-op after ToStringAndClear.
            sb.Clear();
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
